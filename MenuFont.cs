using Raylib_cs;
namespace CoolSpotPort;

// Texto del menu (docs/13, "Fuente y fondo del menu"): F388 (PrintString) + DB42 con cset.xun ([2C9]=1).
// Indice de glifo = posicion del caracter en la tabla cs:04A9; mayusculas -> minusculas (or 20h). x = col*8, y en pixeles.
public sealed class MenuFont
{
    const string Table = "!\"#$%&'()*+,-./0123456789:;<=>?@abcdefghijklmnopqrstuvwxyz";   // cs:04A9, 58 bytes
    readonly List<SpriteFrame> glyphs;
    readonly Color[] palette;
    readonly Dictionary<(int, int), Texture2D> cache = new();

    public MenuFont(string originalDir, Color[] palette)
    {
        glyphs = XunSprite.Load(Path.Combine(originalDir, "cset.xun"));   // 58 glifos 8x8 4bpp
        this.palette = palette;
    }

    // Descarta las texturas en cache (la paleta del nivel puede cambiar en sitio, p. ej. fundidos D8C7).
    public void ClearCache()
    {
        foreach (var t in cache.Values) Raylib.UnloadTexture(t);
        cache.Clear();
    }

    // pal = [30A] (0 normal; 8 fila activa con [41E7]&4, hypothesis: se suma al indice de color como en el blitter)
    public void Print(int col, int y, string text, int pal = 0) => PrintPx(col * 8, y, text, pal, Color.White, 1);

    // Ancho en pixeles virtuales de un texto (glifos 8x8).
    public static int Width(string text, int scale = 1) => text.Length * 8 * scale;

    // Textura del glifo de 'ch' (cache por glifo/paleta); false si el caracter no esta en la tabla cs:04A9.
    bool TryGlyph(char ch, int pal, out Texture2D tex)
    {
        tex = default;
        int k = Table.IndexOf(char.ToLowerInvariant(ch));
        if (k < 0 || k >= glyphs.Count) return false;
        if (!cache.TryGetValue((k, pal), out tex))
        {
            SpriteFrame f = glyphs[k];
            Image img = Raylib.GenImageColor(f.Width, f.Height, new Color(0, 0, 0, 0));
            for (int j = 0; j < f.Height; j++)
                for (int i = 0; i < f.Width; i++)
                {
                    byte v = f.Pixels[j * f.Width + i];
                    if (v != 0) Raylib.ImageDrawPixel(ref img, i, j, palette[(byte)(v + pal)]);
                }
            cache[(k, pal)] = tex = Raylib.LoadTextureFromImage(img); Raylib.SetTextureFilter(tex, TextureFilter.Point);
            Raylib.UnloadImage(img);
        }
        return true;
    }

    // Variante del port (overlay Tab, contador de fps): x en pixeles, color de tinte y escala entera. Mismos glifos cset.xun.
    public void PrintPx(int x, int y, string text, int pal, Color tint, int scale)
    {
        foreach (char ch in text)
        {
            if (TryGlyph(ch, pal, out Texture2D tex))
            {
                if (scale == 1) Raylib.DrawTexture(tex, x, y, tint); else Raylib.DrawTextureEx(tex, new System.Numerics.Vector2(x, y), 0f, scale, tint);
            }
            x += 8 * scale;   // inc dh de F388
        }
    }

    // Variante en espacio de ventana (overlay Tab): cada pixel del glifo mide sx x sy pixeles de ventana (permite escala no entera y pixel no cuadrado). Avanza 8 glifo-pixeles por caracter.
    public void PrintWin(float x, float y, string text, Color tint, float sx, float sy)
    {
        foreach (char ch in text)
        {
            if (TryGlyph(ch, 0, out Texture2D tex))
                Raylib.DrawTexturePro(tex, new Rectangle(0, 0, tex.Width, tex.Height), new Rectangle(x, y, tex.Width * sx, tex.Height * sy), System.Numerics.Vector2.Zero, 0f, tint);
            x += 8 * sx;
        }
    }
}
