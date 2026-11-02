namespace CoolSpotPort;

public sealed class SpriteFrame
{
    public int Width;
    public int Height;
    public byte[] Pixels = Array.Empty<byte>();
}

public static class XunSprite
{
    public static List<SpriteFrame> Load(string path)
    {
        byte[] data = File.ReadAllBytes(path);
        if (BitConverter.ToUInt16(data, 4) == 5) return LoadXis(data);   // .xis: RLE por columnas, 8bpp (DC0D tipo 9, DD59)
        int dataOffset = BitConverter.ToUInt16(data, 0) & 0x7FFF;
        int frameCount = BitConverter.ToUInt16(data, 2);
        byte[] expanded = ExpandRle(data, dataOffset);

        var frames = new List<SpriteFrame>();
        int offset = 0;
        for (int k = 0; k < frameCount; k++)
        {
            int width = BitConverter.ToUInt16(data, 6 + 6 * k);
            int height = BitConverter.ToUInt16(data, 8 + 6 * k);
            int size = BitConverter.ToUInt16(data, 10 + 6 * k);
            frames.Add(DecodeFrame(expanded, offset, width, height));
            offset += size;
        }
        return frames;
    }

    // Formato .xis (verificado en bytes del blitter DD59-E080 y con 331 frames de 10 ficheros, docs/16 sec. 16):
    // por frame: mascara = byte; control c: c&0x80 -> (c&0x7F)+1 literales; si no, n = (mask&c ? ((c<<8|sig)&0x3FFF) : c)+1 y un byte repetido n veces.
    // Los pixeles se emiten por COLUMNAS (w columnas de h pixeles). Indice 0 = transparente.
    static List<SpriteFrame> LoadXis(byte[] data)
    {
        int pos = BitConverter.ToUInt16(data, 0);
        int count = BitConverter.ToUInt16(data, 2);
        var frames = new List<SpriteFrame>();
        for (int k = 0; k < count; k++)
        {
            int w = BitConverter.ToUInt16(data, 6 + 6 * k), h = BitConverter.ToUInt16(data, 8 + 6 * k), size = BitConverter.ToUInt16(data, 10 + 6 * k);
            var f = new SpriteFrame { Width = w, Height = h, Pixels = new byte[w * h] };
            int p = pos, n = w * h, o = 0;
            byte mask = data[p++];
            while (o < n)
            {
                int c = data[p++];
                if ((c & 0x80) != 0)
                {
                    int len = (c & 0x7F) + 1;
                    for (int i = 0; i < len && o < n; i++) { Put(f, o++, data[p++]); }
                    continue;
                }
                int run = (mask & c) != 0 ? (((c << 8) | data[p++]) & 0x3FFF) + 1 : c + 1;
                byte v = data[p++];
                for (int i = 0; i < run && o < n; i++) Put(f, o++, v);
            }
            frames.Add(f);
            pos += size;
        }
        return frames;
    }

    static void Put(SpriteFrame f, int i, byte v) => f.Pixels[(i % f.Height) * f.Width + i / f.Height] = v;   // columna i/h, fila i%h

    static SpriteFrame DecodeFrame(byte[] src, int offset, int width, int height)
    {
        int stride = 2 * ((width + 3) / 4);
        var frame = new SpriteFrame { Width = width, Height = height, Pixels = new byte[width * height] };
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                byte b = src[offset + y * stride + x / 2];
                frame.Pixels[y * width + x] = (byte)((x & 1) == 0 ? b >> 4 : b & 0x0F);
            }
        }
        return frame;
    }

    static byte[] ExpandRle(byte[] src, int index)
    {
        var output = new List<byte>();
        while (true)
        {
            int c = src[index++];
            if (c == 0) break;
            if ((c & 0x80) != 0)
            {
                int n = (c & 0x7F) + 1;
                for (int i = 0; i < n; i++) output.Add(src[index++]);
            }
            else
            {
                byte value = src[index++];
                for (int i = 0; i < c + 1; i++) output.Add(value);
            }
        }
        return output.ToArray();
    }
}
