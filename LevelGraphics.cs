namespace CoolSpotPort;

// Datos graficos del nivel y decodificacion de tiles. Verificado en bytes de zx.bum (2026-10-22), ver docs/11 sec. 9 y docs/16 sec. 13.
// Renderizador de mapa: cs:32B1-33DF (sin volteo) y 34C1-35xx (volteo horizontal 0x2000); volteo vertical 0x1000 invierte el orden de filas.
public sealed class LevelGfx
{
    public byte[] Blk = Array.Empty<byte>();     // [70A] l?_blk.pac descomprimido
    public byte[] Rgb = Array.Empty<byte>();     // [126] l?_rgb.rgb (768 bytes, 6 bits)
    public byte[] PMap = Array.Empty<byte>();    // [70C] STUB: parallax sin dibujar (scroll sin verificar)
    public byte[] PBlk = Array.Empty<byte>();    // [70E] STUB
    public ushort[] Cells = Array.Empty<ushort>();   // [708] celdas fila a fila (ancho Cols)
    public int Cols, Rows;

    // 15EA: tras la cabecera (4 bytes) palabras w*h; bit15 := NOT bit14 (bx&=4000; bx^=4000; bx+=bx; ax|=bx).
    public void SetMap(byte[] map, int cols, int rows)
    {
        Cols = cols; Rows = rows; Cells = new ushort[cols * rows];
        for (int i = 0; i < Cells.Length; i++)
        {
            int ax = map[4 + 2 * i] | (map[5 + 2 * i] << 8);
            int bx = ((ax & 0x4000) ^ 0x4000) << 1;
            Cells[i] = (ushort)(ax | bx);
        }
    }

    public int TileCount
    {
        get
        {
            if (Blk.Length < 8) return 0;
            // La tabla de registros (8 B) termina donde empiezan los datos del primer registro (seg*16+off) menos 4 B; vale para l?_blk y lb_blk.
            int firstData = (Blk[4] | (Blk[5] << 8)) * 16 + (Blk[2] | (Blk[3] << 8));
            return (firstData - 4) / 8;
        }
    }

    // Decodifica un tile 16x16 (registro de 8 bytes en Blk[tile*8]: w0, offset, delta de segmento, mascara de filas).
    // Devuelve indices de paleta (256) y la mascara de opacidad. 'end' = posicion final consumida en Blk (para verificar).
    public bool DecodeTile(int tile, bool hflip, bool vflip, byte[] px, bool[] opaque, out int start, out int end)
    {
        int r = tile * 8;
        short w0 = (short)(Blk[r] | (Blk[r + 1] << 8));
        int off = Blk[r + 2] | (Blk[r + 3] << 8), seg = Blk[r + 4] | (Blk[r + 5] << 8), mask = Blk[r + 6] | (Blk[r + 7] << 8);
        int p = seg * 16 + off; start = p;
        Array.Clear(opaque);
        for (int row = 0; row < 16; row++)
        {
            bool rowBit = (mask & (0x8000 >> row)) != 0;
            int dy = vflip ? 15 - row : row;
            for (int x = 0; x < 16; x++)
            {
                int dx = hflip ? 15 - x : x;
                int d = dy * 16 + dx;
                if (w0 <= 0)
                {   // opaco: bit de fila => 1 palabra repetida 8 veces; si no, 16 bytes
                    px[d] = rowBit ? Blk[p + (x & 1)] : Blk[p + x]; opaque[d] = true;
                }
                else if (rowBit) { px[d] = Blk[p + x]; opaque[d] = true; }
            }
            if (w0 <= 0) p += rowBit ? 2 : 16;
            else if (rowBit) p += 16;
            else
            {   // transparente: palabra de mascara de 16 bits (bit15 = pixel 0), bytes solo de los bits a 1
                int m = Blk[p] | (Blk[p + 1] << 8); p += 2;
                for (int x = 0; x < 16; x++)
                    if ((m & (0x8000 >> x)) != 0)
                    {
                        int dx = hflip ? 15 - x : x;
                        int d = dy * 16 + dx; px[d] = Blk[p++]; opaque[d] = true;
                    }
            }
        }
        end = p;
        return end <= Blk.Length;
    }
}
