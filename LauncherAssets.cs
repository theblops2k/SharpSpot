using Raylib_cs;
namespace CoolSpotPort;

// Herramienta de desarrollo (--gen-launcher-assets): extrae del juego original el cielo del menu (li_nsky) y la fuente cset.xun con la paleta li_rgb
// a Assets\launcher_sky.png (288x192) y Assets\launcher_font.png (58 glifos 8x8 en fila). El Launcher los usa cuando aun no hay juego en Files.
public static class LauncherAssets
{
    public static int Generate(string originalDir, string outDir)
    {
        Directory.CreateDirectory(outDir);
        Color[] pal = Palette.FromBytes(File.ReadAllBytes(Path.Combine(originalDir, "li_rgb.rgb")));
        byte[] map = PlayerLogic.PacDecode(File.ReadAllBytes(Path.Combine(originalDir, "li_nsky.pam")));
        byte[] tiles = PlayerLogic.PacDecode(File.ReadAllBytes(Path.Combine(originalDir, "li_nsky.pac")));
        int w = map[0] | (map[1] << 8), h = map[2] | (map[3] << 8);
        Image sky = Raylib.GenImageColor(288, 192, Color.Black);
        for (int ty = 0; ty < 12; ty++)
            for (int tx = 0; tx < 18; tx++)
            {
                int c = tx % w, r = ty % h;
                int idx = (map[4 + 2 * (r * w + c)] | (map[5 + 2 * (r * w + c)] << 8)) & 0x7FF;
                int p = (idx << 8) & 0xFFFF;
                for (int y = 0; y < 16; y++)
                    for (int x = 0; x < 16; x++)
                        Raylib.ImageDrawPixel(ref sky, tx * 16 + x, ty * 16 + y, pal[tiles[p + y * 16 + x]]);
            }
        Raylib.ExportImage(sky, Path.Combine(outDir, "launcher_sky.png"));
        var glyphs = XunSprite.Load(Path.Combine(originalDir, "cset.xun"));
        Image font = Raylib.GenImageColor(glyphs.Count * 8, 8, new Color(0, 0, 0, 0));
        var used = new SortedSet<byte>();
        for (int k = 0; k < glyphs.Count; k++)
            for (int j = 0; j < 8; j++)
                for (int i = 0; i < 8; i++)
                {
                    byte v = glyphs[k].Pixels[j * glyphs[k].Width + i];
                    if (v != 0) { Raylib.ImageDrawPixel(ref font, k * 8 + i, j, pal[v]); used.Add(v); }
                }
        Raylib.ExportImage(font, Path.Combine(outDir, "launcher_font.png"));
        Console.WriteLine($"glifos={glyphs.Count} indices usados={string.Join(",", used)}");
        foreach (byte v in used) Console.WriteLine($"  pal[{v}]=({pal[v].R},{pal[v].G},{pal[v].B})");
        return 0;
    }
}
