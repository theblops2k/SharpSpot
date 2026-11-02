using Raylib_cs;

namespace CoolSpotPort;

// HUD del nivel (zx.bum cs:1A38-1C28 y 1538-1597; observed). Pagina de 320x200: viewport 288x160 en (16,32) ([780]=0x10, [782]=0x20; copia 1F0C: 160 filas x 288 B).
// El original dibuja el HUD una vez sobre la pagina y solo repinta lo que cambia ([762] = bits sucios); aqui se repinta todo cada fotograma (resultado identico).
//   panel   : sprite relativo 8 (panel.xis), opaco ([2D3]=0), en (0x10,0)                         (1563-1579)
//   energia : sprite relativo 7-[41FB] (energy.xun), opaco, en (0x28,4)                            (1B12-1B28)
//   vidas   : 1 caracter bbc.chr de [41F9] (max 9) en (0x50,0x10), caja 8x8 de color 5 debajo      (1AC9-1ADF)
//   puntos  : 5 digitos BCD [764..768] como sprites 0x170+d en (0x70+0x10*i, 8), caja 16x16 color 5 (1B3B-1B6B) + sprite 0x170 fijo en (0xC0,8) (1591)
//   spots   : [41F1] sin ceros a la izquierda, 1-3 caracteres bbc.chr alineados a la derecha en (0xE0..0xF0, 0x10) (1B88-1BB2)
//   tiempo  : [41DB] s -> min en (0x108,0x10), decenas en (0x118,0x10), unidades en (0x120,0x10) (1BBD-1C0D)
// Glifos de vidas/spots/tiempo (observed en bytes): 1AC2 y 1B78 ponen [2C9]=1 y F36C -> DA8E (cmp [2C9],0; jne DB42) -> DB42/DC12: glifo de cset.xun (indice = posicion en la tabla cs:04A9),
// con [30A]=0 (1AA8), [2D3]=1 (transparente, 1ABB): indices de color del propio glifo (3-7; 0 transparente) sobre la caja de color 5 (1C57). Se dibuja con MenuFont y la paleta del nivel.
// El color [240]/[241] (degradado de bbc.chr, DAF0/DB38) solo afecta a DA8E con [2C9]==0: pausa (cs:0884) y Esc (cs:089A), DrawMessage.
public sealed class Hud
{
    public const int ViewX = 0x10, ViewY = 0x20, ViewW = 288, ViewH = 160;

    readonly EntityUpdater _u;
    readonly SpriteBank _bank;
    readonly byte[] _font;
    readonly string _dir;
    MenuFont? _mf; Color[]? _mfPal;            // cset.xun con la paleta del nivel (se recrea si cambia la paleta)
    readonly Color[] _mfSeen = new Color[8];   // colores 0-7 con los que se generaron las texturas de _mf
    readonly Dictionary<int, Texture2D> _opaque = new();
    int _subTick, _seconds, _lastSeconds;      // [2B4], [2B2], [772]

    public Hud(EntityUpdater u, SpriteBank bank, string originalDir, int lives = 3)   // lives: Config.cfg LivesAtStart (Program.StartGame lo pasa en partida normal; demos = 3 del original)
    {
        _u = u; _bank = bank; _dir = originalDir;
        _font = File.ReadAllBytes(Path.Combine(originalDir, "bbc.chr"));
        u.WrCs(0x41F9, (ushort)lives); u.WrCs(0x41DD, 0);      // 13A4-13C0: vidas = 3 (port: LivesAtStart), puntos pendientes = 0, digitos [764..768] = 0
        for (ushort a = 0x764; a < 0x76A; a++) u.WrCsB(a, 0);
        u.WrCs(0x41FB, 7);                                     // 1462: energia = 7 (llena)
        u.WrCs(0xDA0, 0);                                      // 143A: aviso de poco tiempo aun no dado
    }

    // 140A: [2B2]=[2B4]=[772]=0 (reloj de segundos) en cada reaparicion.
    public void ResetClock_140A() { _subTick = 0; _seconds = 0; _lastSeconds = 0; }

    // 13A4-13C0: partida nueva (vidas = 3, puntos pendientes y digitos = 0).
    public void ResetGame_13A4()
    {
        _u.WrCs(0x41F9, (ushort)GameConfig.Current.LivesAtStart); _u.WrCs(0x41DD, 0);   // port: LivesAtStart (3 por defecto = original)
        for (ushort a = 0x764; a < 0x76A; a++) _u.WrCsB(a, 0);
    }

    // Un paso logico, despues de 2172 (1A93 -> 1A38). Ritmo del reloj: el ISR suma 1 a [2B4] por tic y a [2B2] cada [156]=70 tics (EF3E-EF4D, observed);
    // un paso logico = 3 tics (WaitTicks(3)); [14C]=1 desde 145B.
    public void Step(bool lowTimeWarning = true)   // lowTimeWarning=false: bucle 9F12 (llama 1A93 pero no 3031)
    {
        if (_u.RdCs(0x14C) != 0)                                // EF36-EF3C: el ISR solo avanza [2B4]/[2B2] con [14C]!=0 (069D, 42DB y 2312 lo ponen a 0)
        {
            _subTick += 3;
            while (_subTick >= 70) { _subTick -= 70; _seconds++; }
        }
        PaintDirty();
        // 1A38-1A6F: puntos pendientes [41DD] se pasan a los digitos por trozos (10000/1000/100/10)
        short ax = (short)_u.RdCs(0x41DD);
        if (ax != 0)
        {
            int dx, cx;
            if (ax < 0 || ax > 0x2710) { dx = 0x1000; cx = 0x2710; }
            else if (ax > 0x7D0) { dx = 0x100; cx = 0x3E8; }
            else if (ax > 0x12C) { dx = 0x10; cx = 0x64; }
            else { dx = 1; cx = 0x0A; }
            _u.WrCs(0x41DD, (ushort)(ax - cx));
            AddDigits(dx);
        }
        // 1A72-1A91: [41DB] -= segundos transcurridos
        ushort t = _u.RdCs(0x41DB);
        if (t != 0 && _seconds != _lastSeconds) { _u.WrCs(0x41DB, (ushort)(t - (_seconds - _lastSeconds))); _lastSeconds = _seconds; }
        // 3031-304C (llamado en 056C tras el paso): con [41DB]==0x14 (20 s) y [DA0]==0 -> 2477(ax=0x84) y [DA0]++ (aviso de poco tiempo, observed).
        // 2477 solo actua con [D8E]>=2 (musica OPL); SoundBank.PlayMusic aplica su propia puerta (MusicEnabled), igual que la entrada de nivel.
        if (lowTimeWarning && _u.RdCs(0xDA0) == 0 && _u.RdCs(0x41DB) == 0x14) { SoundBank.PlayMusic(0x84); _u.WrCs(0xDA0, (ushort)(_u.RdCs(0xDA0) + 1)); }
    }

    // 1AB2-1AEF, 1B7F-1BB7, 1BBD-1C13: marcas de repintado del original (bits de [762] y cache del tiempo [76C]/[76E]/[770]).
    void PaintDirty()
    {
        ushort f = _u.RdCs(0x762);
        f &= 0xFF9F;                                           // 1AE9 / 1BB7: xor 0x40 / 0x20 (solo si estaban puestos)
        _u.WrCs(0x762, f);
        int tm = _u.RdCs(0x41DB), min = tm / 60, rem = tm % 60;
        int[] v = { min, rem / 10, rem % 10 };
        for (int i = 0; i < 3; i++)
        {
            ushort a = (ushort)(0x76C + 2 * i);
            if (_u.RdCs(a) != (ushort)v[i]) _u.WrCs(a, (ushort)v[i]);
        }
    }

    // 1A05-1A37: suma BCD de dx (nibbles) a [764..768]; [768] es la cifra baja.
    void AddDigits(int dx)
    {
        for (int i = 0, a = 0x768; i < 5; i++, a--)
        {
            int al = dx & 0xF; dx >>= 4;
            int d = _u.RdCsB((ushort)a);
            al += d;
            if (al == d) continue;
            if (al >= 0x0A) { al -= 0x0A; dx++; }
            _u.WrCsB((ushort)a, (byte)al);
        }
    }

    Texture2D Opaque(int idx, Color[] pal)
    {
        if (_opaque.TryGetValue(idx, out var t)) return t;
        var f = _bank.Frames[idx];
        Image img = Raylib.GenImageColor(f.Width, f.Height, Color.Black);
        for (int y = 0; y < f.Height; y++) for (int x = 0; x < f.Width; x++) Raylib.ImageDrawPixel(ref img, x, y, pal[f.Pixels[y * f.Width + x]]);
        t = Raylib.LoadTextureFromImage(img); Raylib.UnloadImage(img);
        return _opaque[idx] = t;
    }

    static void Box(int x, int y, int w, int h, Color[] pal) => Raylib.DrawRectangle(x, y, w, h, pal[5]);   // 1C29/1C57: relleno con el byte 5

    // F388 + DA8E con [240]=8, [241]=1 (pausa 2312 y Esc 0642-0659): texto bbc.chr a (col*8, y) directo a VRAM; cada fila usa el color (8 + fila) de la paleta.
    public void DrawMessage(string text, int col, int y, Color[] pal)
    {
        for (int i = 0; i < text.Length; i++)
        {
            int o = (text[i] - 0x20) * 8;
            if (text[i] == 0x20 || o < 0 || o + 8 > _font.Length) continue;
            for (int r = 0; r < 8; r++)
                for (int b = 0; b < 8; b++)
                    if ((_font[o + r] & (0x80 >> b)) != 0) Raylib.DrawRectangle((col + i) * 8 + b, y + r, 1, 1, pal[(8 + r) & 0xFF]);
        }
    }

    // F36C -> DB42 con [2C9]=1: nibble -> '0'-'9' (glifo de cset.xun sobre la caja 5); 'A'-'F' (0x41+) no esta en la tabla cs:04A9 (ni mayusculas: DB4E compara AL=[240]) -> no se dibuja.
    void Nibble(int n, int x, int y)
    {
        Box(x, y, 8, 8, _pal!);
        n &= 0xF;
        if (n < 10) _mf!.Print(x / 8, y, ((char)('0' + n)).ToString());
    }

    Color[]? _pal;

    // wide (WIDESCREEN): el viewport se extiende por todo el ancho; no se tapan las franjas laterales (Program.Render las cubre con el mundo).
    public void Draw(Color[] pal, Func<int, Texture2D> transparent, bool wide = false)
    {
        _pal = pal;
        if (_mf == null || !ReferenceEquals(_mfPal, pal)) { _mf = new MenuFont(_dir, pal); _mfPal = pal; Array.Copy(pal, _mfSeen, 8); }
        else for (int i = 0; i < 8; i++) if (!pal[i].Equals(_mfSeen[i])) { _mf.ClearCache(); Array.Copy(pal, _mfSeen, 8); break; }   // paleta cambiada en sitio
        // fuera del viewport: negro (hypothesis; la pagina 2A4 se borra a 0)
        Raylib.DrawRectangle(0, 0, 320, ViewY, Color.Black);
        if (!wide) Raylib.DrawRectangle(0, ViewY, ViewX, ViewH, Color.Black);
        if (!wide) Raylib.DrawRectangle(ViewX + ViewW, ViewY, 320 - ViewX - ViewW, ViewH, Color.Black);
        Raylib.DrawRectangle(0, ViewY + ViewH, 320, 200 - ViewY - ViewH, Color.Black);
        Raylib.DrawTexture(Opaque(8, pal), 0x10, 0, Color.White);                      // panel
        short en = (short)_u.RdCs(0x41FB); if (en < 0) en = 0;                       // energia
        if (7 - en >= 0 && 7 - en < _bank.Frames.Count) Raylib.DrawTexture(Opaque(7 - en, pal), 0x28, 4, Color.White);
        int lives = (short)_u.RdCs(0x41F9); if (lives > 9) lives = 9;                  // vidas
        Nibble(lives, 0x50, 0x10);
        for (int i = 0; i < 5; i++)                                                    // puntos
        {
            int x = 0x70 + 0x10 * i;
            Box(x, 8, 16, 16, pal);
            Raylib.DrawTexture(transparent(0x170 + _u.RdCsB((ushort)(0x764 + i))), x, 8, Color.White);
        }
        Raylib.DrawTexture(transparent(0x170), 0xC0, 8, Color.White);
        int sp = (short)_u.RdCs(0x41F1);                                               // spots
        Box(0xE0, 0x10, 8, 8, pal); Box(0xE8, 0x10, 8, 8, pal); Box(0xF0, 0x10, 8, 8, pal);
        if (sp < 10) Nibble(sp, 0xF0, 0x10);
        else if (sp < 100) { Nibble(sp / 10, 0xE8, 0x10); Nibble(sp % 10, 0xF0, 0x10); }
        else { Nibble(sp / 100, 0xE0, 0x10); Nibble(sp / 10 % 10, 0xE8, 0x10); Nibble(sp % 10, 0xF0, 0x10); }
        int tm = _u.RdCs(0x41DB), min = tm / 60, sec = tm % 60;                        // tiempo
        Nibble(min, 0x108, 0x10); Nibble(sec / 10, 0x118, 0x10); Nibble(sec % 10, 0x120, 0x10);
    }
}
