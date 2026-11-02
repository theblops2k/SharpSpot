using Raylib_cs;
namespace CoolSpotPort;

// Fondo parallax del nivel (FUNC_DrawBackground_1365 -> 3057/3186; zx.bum file = cs+0x200). docs/13 "Fondo parallax del nivel" (2026-10-23).
// 1365: [760] < 7 -> 3057 (si no, rellena con 0x40). [70C]=l?_pmap.pac (mapa: cabecera w,h; palabras &0x7FF; duplicado en horizontal y vertical, 1634),
// [70E]=l?_pblk.pac (tiles crudos 16x16, offset = bswap(word); 207 tiles en nivel 0). 3057 dibuja 288x160 px (18x10 tiles, pitch 0x120) en [12E]
// desde el pixel (px=[750], py=[756]) del mapa con envoltura; despues 32C3/32B1 pintan las celdas del nivel encima (tile 0 = hueco).
// Scroll por [760] (tabla cs:1DD3 = 1DE8,1E79,1E31,1E31,1E31,1DE4,1E60,ret; todos los handlers verificados en bytes, observed). Llamados al final de 1D13 (053F), [2BA] = valor previo a 05BF:
//   modo 0 (1DE8): [750] = ((cam744>>1) + [2BA]) & (w*16-1); [756] = cam746 * (h-10) / (filas_nivel-10)   ([2BA] = contador de pasos; nubes derivan 1 px/paso)
//   modo 5 (1DE4): igual con cx=0 (sin [2BA]).  modos 2-4 (1E31): [750] = (cam744>>1) & (16w-1); [756] = (cam746>>1) & (16h-1).
//   modo 1 (1E79): [750] = cam744*(2w-18)/([748]-18); [756] = cam746*(h-12)/(filas-10) + T[([2BA]>>1)&31] (T = cs:0DBA, ondulacion).
//   modo 6 (1E60): [750] = ([750]-8) & (16w-1) por llamada (estado; 140A lo pone a 0, 1D13 se llama en 0527 y en cada paso => -8*([2BA]+2)); [756] como modo 0.
// Las 7 pmap de Original (l1..l6,l8) miden 32x16 celdas (potencias de 2): la mascara AND equivale al modulo.
public sealed class ParallaxBg
{
    readonly LevelGfx _g;
    readonly Color[] _pal;
    Color[] _buf = new Color[Hud.ViewW * Hud.ViewH];
    int _bufW = Hud.ViewW;
    static readonly int[] Ripple = { 0, 0, 1, 2, 3, 5, 7, 9, 0xB, 0xD, 0xF, 0x11, 0x12, 0x13, 0x14, 0x14, 0x14, 0x14, 0x13, 0x12, 0x11, 0xF, 0xD, 0xB, 9, 7, 5, 3, 2, 1, 0, 0 };   // cs:0DBA (32 words, observed)
    Texture2D _tex;
    bool _init;

    public ParallaxBg(LevelGfx g, Color[] pal) { _g = g; _pal = pal; }

    // Devuelve false si no hay parallax ([760] >= 7 o sin datos). left/right = columnas de pixeles extra a cada lado del viewport (WIDESCREEN: el fondo cubre todo el ancho; 0 = original).
    public bool Draw(int mode, float camX, float camY, float frame, int left = 0, int right = 0)
    {
        if (mode >= 7 || _g.PMap.Length < 4 || _g.PBlk.Length == 0) return false;   // 
        int w = _g.PMap[0] | (_g.PMap[1] << 8), h = _g.PMap[2] | (_g.PMap[3] << 8);
        if (w <= 0 || h <= 0) return false;
        int pw = w * 16, ph = h * 16;
        double cx = camX, cy = camY;
        double px, py;
        if (mode == 1)           // 1E79 (observed)
        {
            px = cx * (w * 2 - 18) / Math.Max(1, _g.Cols * 2 - 18);
            double hh = frame / 2.0; int k = (int)Math.Floor(hh); double t = hh - k;        // ondulacion T[([2BA]>>1)&31], interpolacion continua a media tasa
            double p0 = Ripple[(k - 1) & 31], p1 = Ripple[k & 31], p2 = Ripple[(k + 1) & 31], p3 = Ripple[(k + 2) & 31];   // Catmull-Rom (t=0 -> Ripple[k])
            double rip = 0.5 * ((2 * p1) + (-p0 + p2) * t + (2 * p0 - 5 * p1 + 4 * p2 - p3) * t * t + (-p0 + 3 * p1 - 3 * p2 + p3) * t * t * t);
            py = cy * (h - 2 - 10) / Math.Max(1, _g.Rows - 10) + rip;
        }
        else if (mode >= 2 && mode <= 4)   // 1E31 (observed)
        { px = cx / 2; py = cy / 2; }
        else                     // 1DE8 (modo 0), 1DE4 (modo 5: cx=0) y 1E60 (modo 6: px = -8*([2BA]+2) = -8*(frame+2), observed)
        {
            px = mode == 6 ? -8 * (frame + 2) : cx / 2 + (mode == 5 ? 0 : frame);
            py = cy * (h - 10) / Math.Max(1, _g.Rows - 10);
        }
        int ix = (int)Math.Floor(px), iy = (int)Math.Floor(py);
        ix = ((ix % pw) + pw) % pw; iy = ((iy % ph) + ph) % ph;
        int bw = Hud.ViewW + left + right;
        if (bw != _bufW) { _buf = new Color[bw * Hud.ViewH]; _bufW = bw; if (_init) { Raylib.UnloadTexture(_tex); _init = false; } }
        for (int y = 0; y < Hud.ViewH; y++)
        {
            int sy = (iy + y) % ph, ty = sy >> 4, ry = sy & 15;
            for (int x = 0; x < bw; x++)
            {
                int sx = ((ix + x - left) % pw + pw) % pw, tx = sx >> 4;
                int o = 4 + 2 * (ty * w + tx);
                int idx = (_g.PMap[o] | (_g.PMap[o + 1] << 8)) & 0x7FF;
                int off = ((idx & 0xFF) << 8) | (idx >> 8);          // 3114: xchg ah,al; si = ax
                int p = off + ry * 16 + (sx & 15);
                _buf[y * bw + x] = p < _g.PBlk.Length ? _pal[_g.PBlk[p]] : Color.Black;
            }
        }
        if (!_init)
        {
            Image img = Raylib.GenImageColor(bw, Hud.ViewH, Color.Black);
            _tex = Raylib.LoadTextureFromImage(img); Raylib.UnloadImage(img); _init = true;
        }
        Raylib.UpdateTexture(_tex, _buf);
        Raylib.DrawTexture(_tex, Hud.ViewX - left, Hud.ViewY, Color.White);
        return true;
    }
}
