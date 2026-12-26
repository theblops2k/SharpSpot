namespace CoolSpotPort;

// Tabla de objetos del nivel (cs:[714]). Decodificador FUNC_ExpandObt_1715 (cs:1715-173A, COMPLETA en bytes por el engineer).
// Entrada en disco: palabras de 16 bits por columnas: x, {w}*, FFFF; el final es FFFF FFFF.
// Expansión: x -> 2 bytes tal cual; cada w -> 4 bytes [lo(w), 0, LE16(hi(w)*2)]; FFFF de columna -> 2 bytes; fin -> 4 bytes FFFF.
public static class ObjectTable
{
    public static byte[] Expand(byte[] src)
    {
        var o = new List<byte>(src.Length * 2);
        int si = 0;
        ushort Read() { ushort v = (ushort)(src[si] | (src[si + 1] << 8)); si += 2; return v; }
        void Put(ushort v) { o.Add((byte)v); o.Add((byte)(v >> 8)); }
        while (true)
        {
            ushort x = Read();                                          // 1724-1727
            Put(x);
            if (x == 0xFFFF) { Put(0xFFFF); break; }                    // 173A: fin, FFFF FFFF
            while (true)
            {
                ushort w = Read();                                      // 1729-172C
                Put(w);
                if (w == 0xFFFF) break;                                 // columna terminada -> 1724
                o.RemoveAt(o.Count - 1); o.RemoveAt(o.Count - 1);       // 172E-1738: restaura w
                o.Add((byte)w); o.Add(0);                               // +0 = lo(w), +1 = 0
                Put((ushort)((w >> 8) * 2));                            // +2..+3 = hi(w)*2
            }
        }
        return o.ToArray();
    }

    // FUNC_ScanObjectsWindow_1823 (cs:1823-18D4; COMPLETA en bytes). Recorre columnas y entradas de 4 bytes
    // (row, flag, type). Ventana: columnas [(cam744-0x20)>>4, +0x16), filas [(cam746-0x20)>>4, +0x0E].
    // Marca flag +1 = 0xFF y devuelve las entradas a generar. Tipo >= 0x132 -> error (F523), se detiene.
    // Supuesto (hypothesis): comparaciones de x y fila con signo; el manejador de cada tipo lo ejecuta el llamador.
    // wideRight (WIDESCREEN, no esta en el original): px extra a la derecha de la ventana de activacion (= 2*WideExtra: el dibujo ancho agrega todo el ancho a la derecha); se redondea
    // hacia arriba a columnas de 16 px. 0 = comportamiento original (colMax = colMin + 0x16).
    public static List<(int Entry, int Type, int X, int Y)> Sweep(byte[] t, ushort cam744, ushort cam746, out bool error, int wideRight = 0)
    {
        var res = new List<(int, int, int, int)>();
        error = false;
        int colMin = ((short)cam744 - 0x20) >> 4, colMax = colMin + 0x16 + (wideRight > 0 ? (wideRight + 15) >> 4 : 0);
        int rowMin = ((short)cam746 - 0x20) >> 4, rowMax = rowMin + 0x0E;
        int si = 0;
        int Rd(int o) => o + 1 < t.Length ? t[o] | (t[o + 1] << 8) : 0xFFFF;
        void SkipColumn()                                                // 18C6-18CA
        {
            while (true) { int v = Rd(si); si += 2; if (v == 0xFFFF) break; si += 2; }
        }
        while (true)
        {
            int x = Rd(si); si += 2;                                     // 185F
            if (x == 0xFFFF) break;
            if (x < colMin) { SkipColumn(); continue; }                  // 1863 -> 18C6
            if (x >= colMax) break;                                      // 1871 -> 18C5 (ret)
            int px = x * 16;                                             // 1873-187B
            while (true)
            {
                int w = Rd(si); si += 2;                                 // 187F
                if (w == 0xFFFF) break;                                  // -> 185F
                int type = Rd(si); si += 2;                              // 1887
                if (type >= 0x132) { error = true; return res; }         // 1888 -> 18D1 (F523)
                if ((w & 0xFF00) != 0) continue;                         // 188D: ya generada
                int row = w;
                if (row < rowMin) continue;                              // 1893
                if (row > rowMax) { SkipColumn(); break; }               // 1898/189F -> 18C6
                int entry = si - 4;                                      // 18AE
                t[entry + 1] = 0xFF;                                     // 18B1-18B4: flag +1 = FF
                res.Add((entry, type, px, row * 16));                    // 18B6-18BE (callback del llamador)
            }
        }
        return res;
    }

    // Prueba: expande l1a_obt.obt y comprueba la longitud (esperada 1460, [43A] observed por modelo del engineer).
    // FUNC_ClearSpawnFlags_18D5 (18D5-18F9, observed): para cada entrada de cada columna, [si] &= 0x00FF (borra el flag +1 de "ya generada").
    public static void ClearSpawnFlags(byte[] t)
    {
        int si = 0;
        while (si + 1 < t.Length)
        {
            int x = t[si] | (t[si + 1] << 8); si += 2;                // 18E0
            if (x == 0xFFFF) return;                                  // 18E4
            while (si + 1 < t.Length && !(t[si] == 0xFF && t[si + 1] == 0xFF)) { t[si + 1] = 0; si += 4; }   // 18E9-18F2
            si += 2;                                                  // 18F4
        }
    }

    public static void RunTest(string zxRootDir)
    {
        byte[] src = File.ReadAllBytes(Path.Combine(zxRootDir, "Original", "l1a_obt.obt"));
        byte[] exp = Expand(src);
        Console.WriteLine($"fuente={src.Length} B  expandida={exp.Length} B (esperada 1460)");
        Console.WriteLine("primeros 16 B: " + BitConverter.ToString(exp, 0, Math.Min(16, exp.Length)));
        // Cámara (0, 0x160): columnas [-2,20), filas [20,34). Barrido de prueba.
        var hits = Sweep(exp, 0, 0x160, out bool err);
        Console.WriteLine($"barrido: {hits.Count} entradas a generar, error={err}");
        foreach (var h in hits.Take(8)) Console.WriteLine($"  entrada@{h.Entry} tipo={h.Type} px=({h.X},{h.Y})");
        foreach (int dif in new[] { 1, 2 })
        {
            byte[] t = Expand(src);                                 // copia limpia (el barrido anterior marcó flags en exp)
            var heap = new EntityHeap();
            var upd = new EntityUpdater(GameVersion.LoadZx(Path.Combine(zxRootDir, "Original", "zx.bum")), heap) { Difficulty41D7 = dif };
            var hs = Sweep(t, 0, 0x160, out _);
            foreach (var h in hs) upd.SpawnObjectEntry(t, h.Entry, h.Type, h.X, h.Y);
            Console.WriteLine($"dificultad {dif}: entradas={hs.Count} bloques_heap={heap.NUsed} sin_portar={string.Join(",", upd.UnportedTypes)}");
        }
    }
}
