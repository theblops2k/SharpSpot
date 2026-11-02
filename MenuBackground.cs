using Raylib_cs;
namespace CoolSpotPort;

// Fondo del menu (docs/13, "Fondo del menu"). Paleta li_rgb.rgb ([126]).
// Menu principal/opciones (2659 -> 2C5B, observed): [708]=[70A]=0 (sin capa frontal), [70C]=[722] li_nsky.pam, [70E]=[728] li_nsky.pac,
// [750]=[756]=0 (scroll). Dibujo 3057: parallax de 18 columnas x 10 filas de tiles 16x16 (288x160) en un buffer de pitch 0x120,
// copiado por 1F0C a la pantalla con [780]=0x0010 (x=16, y=0; byte de cs:0780 leido en zx.bum).
// Mapa .pam (cargador 1630-169C): tras la cabecera (w,h) = 20x12 palabras (&0x7FF); la entrada se usa como indice de tile crudo (offset = idx*256
// tras xchg ah,al en 3057); el mapa se duplica en horizontal (y vertical con [24A]!=0), es decir, envuelve. Tiles .pac = 16x16 bytes crudos (212 en nsky).
// 2026-10-23 (docs/13): pantalla visible = 288x192 (VRAM desde x=16, filas 0..191): filas 0..31 = primer 1F0C de 2B8A con [782]=0 (cielo filas de mapa 0..31), filas 32..191 = 1F0C con [782]=0x20; sin bandas jamie.jam.
// Pantalla (antes): 1F0C copia solo 288x160 (cx=0xA0 filas, 72 dwords + 0x20) a (16,32) (observed); [744]/[746]/[750]/[756] no se escriben en el bucle 9F59 (cielo estatico, observed por xref).
// li_sign (2B02: [708]=[724],[70A]=[72A] sobre cielo) y li_newa (29BF: [708]=[726],[70A]=[72C] sin cielo) pertenecen a OTRAS escenas (hypothesis: no al menu);
// sus .pac usan el formato de bloques de los niveles (DecodeTile) y se cargan aqui como capa frontal (15EA SetMap), sin uso en el menu.
public sealed class MenuBackground
{
    public const int OffsetX = 16, OffsetY = 0, SkyW = 288, SkyH = 192, ScrollY = 0;   // 2026-10-23: geometria medida en la captura de DOSBox (docs/13): pantalla visible 288x192 (12 filas de tiles), cielo desde la fila de mapa 0; sin bandas jamie.jam
    public Color[] Palette { get; }
    readonly Texture2D sky;
    readonly Dictionary<string, Texture2D> fg = new();
    readonly string dir;

    public MenuBackground(string originalDir)
    {
        dir = originalDir;
        Palette = global::CoolSpotPort.Palette.FromBytes(File.ReadAllBytes(Path.Combine(dir, "li_rgb.rgb")));
        sky = BuildSky(0, ScrollY);
    }

    // jamie.jam (2EAE/D67E, observed): imagen 320x200 XCOM (cabecera 0x10 + paleta 0x300; RLE D7F8: 0 fin, bit7 = literales (n&7F)+1, bit6 = cuenta de 14 bits, resto = repeticion n+1)
    // volcada a VRAM (A000:0) antes del menu; el menu solo reescribe 288x160 en (16,32) (1F0C), asi que el resto de VRAM conserva esta imagen con la paleta li_rgb (9FCA fundido a [126]).
    Texture2D BuildTitle() => LoadJamie(dir);

    // Escena de logo (2EAE): imagen con SU paleta (cabecera 0x10, 0x300 bytes de 6 bits en 0x10; RLE D7F8). Textura 320x200 propiedad del llamante.
    public static Texture2D LoadJamie(string dir)
    {
        byte[] d = File.ReadAllBytes(Path.Combine(dir, "jamie.jam"));
        Color[] Palette = global::CoolSpotPort.Palette.FromBytes(d[0x10..0x310]);
        byte[] vram = new byte[320 * 200];
        int si = 0x10 + (d[14] | (d[15] << 8)), di = 0;
        while (si < d.Length && di < vram.Length)
        {
            int al = d[si++];
            if (al == 0) break;
            int n;
            if ((al & 0x80) != 0)
            {
                n = (al & 0x7F) + 1;
                for (int i = 0; i < n && di < vram.Length; i++) vram[di++] = d[si++];
                continue;
            }
            n = (al & 0x40) != 0 ? (((al << 8) | d[si++]) & 0x3FFF) + 1 : al + 1;
            byte v = d[si++];
            for (int i = 0; i < n && di < vram.Length; i++) vram[di++] = v;
        }
        Image img = Raylib.GenImageColor(320, 200, Color.Black);
        for (int i = 0; i < vram.Length; i++) Raylib.ImageDrawPixel(ref img, i % 320, i / 320, Palette[vram[i]]);
        Texture2D t = Raylib.LoadTextureFromImage(img);
        Raylib.UnloadImage(img);
        return t;
    }

    Texture2D BuildSky(int scrollX, int scrollY)
    {
        byte[] map = PlayerLogic.PacDecode(File.ReadAllBytes(Path.Combine(dir, "li_nsky.pam")));
        byte[] tiles = PlayerLogic.PacDecode(File.ReadAllBytes(Path.Combine(dir, "li_nsky.pac")));
        int w = map[0] | (map[1] << 8), h = map[2] | (map[3] << 8);
        Image img = Raylib.GenImageColor(SkyW, SkyH, Color.Black);
        for (int ty = 0; ty < SkyH / 16; ty++)
            for (int tx = 0; tx < SkyW / 16; tx++)
            {
                int c = ((scrollX >> 4) + tx) % w, r = ((scrollY >> 4) + ty) % h;
                int idx = (map[4 + 2 * (r * w + c)] | (map[5 + 2 * (r * w + c)] << 8)) & 0x7FF;
                int p = (idx << 8) & 0xFFFF;
                for (int y = 0; y < 16; y++)
                    for (int x = 0; x < 16; x++)
                        Raylib.ImageDrawPixel(ref img, tx * 16 + x, ty * 16 + y, Palette[tiles[p + y * 16 + x]]);
            }
        Texture2D t = Raylib.LoadTextureFromImage(img);
        Raylib.UnloadImage(img);
        return t;
    }

    // Capa frontal por bloques (li_sign / li_newa): formato de niveles (LevelGfx). Celdas con tile 0 no se dibujan (como 32B1).
    Texture2D BuildFg(string name)
    {
        var g = new LevelGfx();
        byte[] map = PlayerLogic.PacDecode(File.ReadAllBytes(Path.Combine(dir, $"li_{name}.pam")));
        g.Blk = PlayerLogic.PacDecode(File.ReadAllBytes(Path.Combine(dir, $"li_{name}.pac")));
        int cols = map[0] | (map[1] << 8), rows = map[2] | (map[3] << 8);
        g.SetMap(map, cols, rows);
        Image img = Raylib.GenImageColor(cols * 16, rows * 16, new Color(0, 0, 0, 0));
        var px = new byte[256]; var op = new bool[256];
        for (int r = 0; r < rows; r++)
            for (int c = 0; c < cols; c++)
            {
                int cell = g.Cells[r * cols + c];
                if ((cell & 0x3FF) == 0) continue;
                g.DecodeTile(cell & 0x3FF, (cell & 0x2000) != 0, (cell & 0x1000) != 0, px, op, out _, out _);
                for (int i = 0; i < 256; i++) if (op[i]) Raylib.ImageDrawPixel(ref img, c * 16 + (i & 15), r * 16 + (i >> 4), Palette[px[i]]);
            }
        Texture2D t = Raylib.LoadTextureFromImage(img);
        Raylib.UnloadImage(img);
        return t;
    }

    // layers: "" = solo cielo (menu, observed); "sign" = cielo + letrero (2B02, hypothesis de uso); "newa" = solo newa (29BF).
    // dy: desplazamiento vertical extra. 1F0C copia el buffer a y=32 (decompiladofinal.c:4682/4708): HERO WANTED y carpeta usan dy=32 (misma capa que los sprites).
    // 2FAC (cs:2FAC-3030, observed): [D98] (unico acceso en todo zx.bum = 2FAE; valor inicial 0x0070 en la imagen) = fila inicial en el buffer 288x160; ondula las ultimas 160-0x70 = 48 filas del cielo
    // (buffer 112..159 = VRAM 144..191, el mar) tras 3057 y antes de los sprites. [D9A] = (D9A+1) mod 0x240 por paso (2FC4-2FD0, un 2FAC por paso de 9F75). Fila i (0..47): desplazamiento
    // [24A] = (m*D9A) mod 0x240 con m = 1 + ((i+1)>>3) (se suma D9A cuando (bx-1)&7==0, 2FD8-2FF0); la fila rota a la izquierda (24A>>1) px, con envoltura a 288 (2FF5-3027).
    // D9A persiste entre escenas (solo lo escribe 2FD0); aqui es estatico, se avanza por paso logico del bucle 9F59 (menu/opciones/mapa).
    public static ushort D9A;
    public static void AdvanceRipple() { D9A = (ushort)(D9A + 1); if (D9A >= 0x240) D9A = 0; }
    const int RippleY0 = 0x70 + 32, RippleRows = 0xA0 - 0x70;

    public void Draw(string layers = "", int dy = 0)
    {
        if (layers != "newa")
        {
            // cielo del menu y de la carpeta (2ADB, "sign"): 3057 dibuja el cielo ([70C]=[722]) y 2FAC ondula el mar antes de 32B1; en 29A8 ([70C]=0) 3057 borra el buffer (304D) y no hay nada que ondular
            // filas 0..RippleY0-1 sin cambio; mar ondulado fila a fila (2FAC)
            Raylib.DrawTextureRec(sky, new Rectangle(0, 0, SkyW, RippleY0), new System.Numerics.Vector2(OffsetX, OffsetY + dy), Color.White);
            for (int i = 0; i < RippleRows; i++)
            {
                int s = ((1 + ((i + 1) >> 3)) * D9A % 0x240) >> 1, y = RippleY0 + i;
                Raylib.DrawTextureRec(sky, new Rectangle(s, y, SkyW - s, 1), new System.Numerics.Vector2(OffsetX, OffsetY + dy + y), Color.White);
                if (s > 0) Raylib.DrawTextureRec(sky, new Rectangle(0, y, s, 1), new System.Numerics.Vector2(OffsetX + SkyW - s, OffsetY + dy + y), Color.White);
            }
        }
        DrawFg(layers, dy, OffsetX);
    }

    void DrawFg(string layers, int dy, int x0)
    {
        if (layers == "sign" || layers == "newa")
        {
            if (!fg.TryGetValue(layers, out Texture2D t)) fg[layers] = t = BuildFg(layers);
            // 32B1 dibuja 18x10 tiles (dx=0x12, bx=0xA) en el buffer 288x160: recorte; origen [746]=0x20 (2BAE, hypothesis para 2B02/29BF)
            Raylib.DrawTextureRec(t, new Rectangle(0, ScrollY, SkyW, SkyH), new System.Numerics.Vector2(x0, OffsetY + dy), Color.White);
        }
    }

    // WIDESCREEN (no esta en el original): mismo fondo que Draw, ensanchado hasta cubrir una textura de texW columnas. 'shift' = columna de la textura donde queda la x original 0
    // (el area 4:3 queda centrada en la ventana: Program.WideHudShift). La ventana de cielo original 288x192 (x original 16..304) no cambia; a ambos lados el cielo se extiende
    // por reflejo (periodo 576: el mapa 20x12 no es continuo al envolver, asi que repetirlo dejaria una costura en los bordes de la ventana).
    // Mar ondulado (2FAC): la fila rotada envuelve a 288 px; la extension repite esa misma fila periodica (periodo 288), de modo que dentro de los 288 originales el dibujo es identico.
    Texture2D? skyWide; int skyWideL = -1, skyWideR = -1;
    Texture2D BuildSkyMirrored(int left, int right)
    {
        Image src = Raylib.LoadImageFromTexture(sky);
        Image img = Raylib.GenImageColor(left + SkyW + right, SkyH, Color.Black);
        for (int X = -left; X < SkyW + right; X++)
        {
            int m = ((X % (2 * SkyW)) + 2 * SkyW) % (2 * SkyW), sx = m < SkyW ? m : 2 * SkyW - 1 - m;
            for (int y = 0; y < SkyH; y++) Raylib.ImageDrawPixel(ref img, left + X, y, Raylib.GetImageColor(src, sx, y));
        }
        Texture2D t = Raylib.LoadTextureFromImage(img);
        Raylib.UnloadImage(img); Raylib.UnloadImage(src);
        return t;
    }
    public void DrawWide(string layers, int dy, int shift, int texW)
    {
        int x0 = OffsetX + shift, left = Math.Max(0, x0), right = Math.Max(0, texW - (x0 + SkyW));
        if (layers != "newa")
        {
            if (skyWide == null || left != skyWideL || right != skyWideR)
            {
                if (skyWide != null) Raylib.UnloadTexture(skyWide.Value);
                skyWide = BuildSkyMirrored(left, right); skyWideL = left; skyWideR = right;
            }
            Raylib.DrawTextureRec(skyWide.Value, new Rectangle(0, 0, left + SkyW + right, RippleY0), new System.Numerics.Vector2(x0 - left, OffsetY + dy), Color.White);
            for (int i = 0; i < RippleRows; i++)
            {
                int s = ((1 + ((i + 1) >> 3)) * D9A % 0x240) >> 1, y = RippleY0 + i;
                for (int X = -left; X < SkyW + right;)
                {
                    int sx = (((X + s) % SkyW) + SkyW) % SkyW, seg = Math.Min(SkyW - sx, SkyW + right - X);
                    Raylib.DrawTextureRec(sky, new Rectangle(sx, y, seg, 1), new System.Numerics.Vector2(x0 + X, OffsetY + dy + y), Color.White);
                    X += seg;
                }
            }
        }
        DrawFg(layers, dy, x0);
        if (layers == "sign") DrawGrassWide(dy, x0, left, right);
    }

    // WIDESCREEN: cesped de la carpeta (2ADB). El cesped es parte de la capa frontal li_sign (288x192), que 32B1 solo dibuja dentro de la ventana original; a los lados se extiende
    // por reflejo (sin costuras) usando solo las filas de cesped (desde GrassTop, por debajo del cartel) y tiras sin poste: izquierda = columnas 0..GrassLeftW-1 reflejadas en x=0;
    // derecha = columnas GrassRightX..287 reflejadas en x=288. El cartel y el poste no se repiten; dentro de los 288 originales el dibujo no cambia.
    const int GrassTop = 104, GrassLeftW = 150, GrassRightX = 190;
    Texture2D? grassWide; int grassWideL = -1, grassWideR = -1;
    void DrawGrassWide(int dy, int x0, int left, int right)
    {
        if (left + right <= 0) return;
        if (!fg.TryGetValue("sign", out Texture2D ft)) fg["sign"] = ft = BuildFg("sign");
        int h = SkyH - GrassTop;
        if (grassWide == null || left != grassWideL || right != grassWideR)
        {
            if (grassWide != null) Raylib.UnloadTexture(grassWide.Value);
            Image src = Raylib.LoadImageFromTexture(ft);
            Image img = Raylib.GenImageColor(left + right, h, new Color(0, 0, 0, 0));
            int wr = SkyW - GrassRightX;
            for (int i = 0; i < left; i++)
            {
                int m = (left - 1 - i) % (2 * GrassLeftW), sx = m < GrassLeftW ? m : 2 * GrassLeftW - 1 - m;
                for (int y = 0; y < h; y++) Raylib.ImageDrawPixel(ref img, i, y, Raylib.GetImageColor(src, sx, ScrollY + GrassTop + y));
            }
            for (int j = 0; j < right; j++)
            {
                int m = j % (2 * wr), sx = SkyW - 1 - (m < wr ? m : 2 * wr - 1 - m);
                for (int y = 0; y < h; y++) Raylib.ImageDrawPixel(ref img, left + j, y, Raylib.GetImageColor(src, sx, ScrollY + GrassTop + y));
            }
            grassWide = Raylib.LoadTextureFromImage(img); grassWideL = left; grassWideR = right;
            Raylib.UnloadImage(img); Raylib.UnloadImage(src);
        }
        int py = OffsetY + dy + GrassTop;
        if (left > 0) Raylib.DrawTextureRec(grassWide.Value, new Rectangle(0, 0, left, h), new System.Numerics.Vector2(x0 - left, py), Color.White);
        if (right > 0) Raylib.DrawTextureRec(grassWide.Value, new Rectangle(left, 0, right, h), new System.Numerics.Vector2(x0 + SkyW, py), Color.White);
    }
}
