using Raylib_cs;

namespace CoolSpotPort;

public static class Palette
{
    // 6-bit VGA components expanded to 8 bits with (v << 2) | (v >> 4).
    public static Color[] Load(string path)
    {
        return FromBytes(File.ReadAllBytes(path));
    }

    public static Color[] FromBytes(byte[] data)
    {
        var colors = new Color[256];
        for (int i = 0; i < 256; i++)
        {
            colors[i] = new Color(Expand(data[i * 3]), Expand(data[i * 3 + 1]), Expand(data[i * 3 + 2]), (byte)255);
        }
        return colors;
    }

    static byte Expand(byte v) => (byte)((v << 2) | (v >> 4));
}
