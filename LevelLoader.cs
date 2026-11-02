namespace CoolSpotPort;

// Carga de datos de nivel (FUNC_LoadLevelFiles_0FBF -> 11A4 y 117C; 13C8; parte de 140A). Verificado en bytes de zx.bum (2026-10-22), ver docs/16 sec. 13.
// Nombres de fichero: plantillas "gfx\l1_*.pac" en cs:0A6D.., sustitucion de nivel 133D con la tabla cs:0D15 (word por nivel: lo = 1er caracter, hi = 2o).
// Graficos (2026-10-22): l?_rgb [126], l?_blk [70A], l?_pmap/pblk [70C]/[70E] y celdas de l?a_map [708] se guardan en LevelGfx (ver LevelGraphics.cs).
// STUB (no cargado): fram.dat [706] (solo se lee en LevelGraphics.LoadFram), att.dat [71A], clstab.dat [730], xun/xis de 117C.
public sealed partial class PlayerLogic
{
    // D86C/D870: descompresion .pac. ctl<0x80: ctl+1 literales; ctl>=0x80: dist=256-ctl, len=siguiente byte (0 = fin).
    public static byte[] PacDecode(byte[] src)
    {
        var o = new List<byte>(src.Length * 4);
        int i = 0;
        while (true)
        {
            byte c = src[i++];
            if (c < 0x80) { for (int k = 0; k <= c; k++) o.Add(src[i++]); }
            else
            {
                int n = src[i++];
                if (n == 0) break;
                int d = 256 - c;
                for (int k = 0; k < n; k++) o.Add(o[o.Count - d]);
            }
        }
        return o.ToArray();
    }

    // Cadena ASCIIZ de cs:a.
    string CsString(int a)
    {
        var sb = new System.Text.StringBuilder();
        for (int p = a; U.RdCsB((ushort)p) != 0; p++) sb.Append((char)U.RdCsB((ushort)p));
        return sb.ToString();
    }

    // 133D: sustituye en la plantilla (desde el offset 5: tras "gfx\l") el id de nivel de cs:[0D15+2*L]. Si el caracter siguiente es '_', solo cambia 1.
    string LevelFileName(int csTemplate, int level)
    {
        string t = CsString(csTemplate);
        ushort id = G(0x0D15 + 2 * level);
        var ch = t.ToCharArray();
        if (ch[6] != '_') { ch[5] = (char)(id & 0xFF); ch[6] = (char)(id >> 8); }
        else ch[5] = (char)(id & 0xFF);
        return new string(ch).Substring(4);                               // F0FD descarta el directorio
    }

    // FUNC_LoadLevelParams_13C8 (13C8-1409, ret 1409): variables de arranque del nivel L = cs:[41D9].
    public void LoadLevelParams_13C8()
    {
        int L = G(0x41D9);
        S(0x760, U.RdCsB((ushort)(0xD37 + L)));
        S(0x41E3, G(0x4297 + 4 * L)); S(0x41E5, G(0x4299 + 4 * L));
        S(0x41E1, 0); S(0x41E9, 0); S(0x41F1, 0); S(0x420B, 0); S(0x41FD, 0); S(0x4229, 0);
    }

    // Parte de 140A (1482-14C3 y 14E1-14ED): limites de scroll y contador desde [748]/[74A].
    void ApplyLevelScrollParams_140A()
    {
        ushort cx = (ushort)(G(0x748) * 8 - 4);
        S(0x4247, cx - 8);
        S(0x4249, G(0x74A) * 16); S(0x41ED, G(0x74A) * 16);
        S(0x4243, 0x28); S(0x4245, 0);
        S(0x41DB, G(0x4253 + 2 * G(0x41D9)));
    }

    // 140A-1481 + 1482-14ED (observed): reinicio de estado por vida/reaparicion (se llama en 051E antes de BE5E). Incluye [41FB]=7 (energia) y [41DB] = tiempo del nivel.
    public void Reset_140A()
    {
        S(0x2C7, 1); S(0x2CB, 1);                                   // 140A-1417
        foreach (ushort a in new ushort[] { 0x73C, 0x41F3, 0x41F5, 0x2C9, 0x2AC, 0x2AE, 0x2BA, 0x75E, 0xDA0, 0x2B2, 0x2B4, 0x772 }) S(a, 0);   // 1418-1446
        foreach (ushort a in new ushort[] { 0x762, 0x76C, 0x76E, 0x770 }) S(a, 0xFFFF);   // 144A-1457 (ax = FFFF)
        S(0x14C, 1); S(0x41FB, 7);                                  // 145B, 1462
        foreach (ushort a in new ushort[] { 0x41FD, 0x41EF, 0x77E, 0x76A, 0x750, 0x756 }) S(a, 0);   // 1469-147E (ax = 0)
        ApplyLevelScrollParams_140A();                              // 1482-14ED (incluye [41DB] = tiempo del nivel)
    }

    // FUNC_LoadLevelFiles (0FBF -> 11A4/117C): carga de los ficheros con efecto en la logica del jugador. Devuelve la lista de ficheros leidos.
    public List<string> LoadLevel(string originalDir, int level)
    {
        var read = new List<string>();
        byte[] Raw(string name) { read.Add(name); return File.ReadAllBytes(Path.Combine(originalDir, name)); }
        void Fill(byte[] dst, byte[] src) { Array.Clear(dst); Array.Copy(src, dst, src.Length); }

        S(0x41D9, level);
        LoadLevelParams_13C8();

        // 11A4: datos comunes (cadenas cs:08F2.. sin sustitucion de nivel).
        Fill(Seg732, Raw(CsString(0x928).Substring(4)));                  // froffy.dat -> [732]
        Fill(Tbl72E, Raw(CsString(0x91A).Substring(4)));                  // speez.dat  -> [72E]
        Fill(Seg73A, Raw(CsString(0x8B6)));                               // rec.dat    -> [73A] (0FB6-0FEB)

        // 15EA: l?a_map.pac, solo la cabecera: [748] = 2*ancho, [74A] = alto (en tiles de 16x16).
        byte[] map = PacDecode(Raw(LevelFileName(0xABA, level)));
        S(0x748, (map[0] | (map[1] << 8)) * 2); S(0x74A, map[2] | (map[3] << 8));
        int ncols = G(0x748) / 2, nrows = G(0x74A);
        Gfx.SetMap(map, ncols, nrows);                                    // 15EA: celdas, bit15 := NOT bit14

        // 1271/126B: l?_blk.pac -> [70A]; 1234: l?_rgb.rgb -> [126]; 12A3/12B8: pmap -> [70C], pblk -> [70E] (solo si [760] < 7)
        Gfx.Blk = PacDecode(Raw(LevelFileName(0xA6D, level)));
        Gfx.Rgb = Raw(LevelFileName(0xA7C, level));
        if (G(0x760) < 7)
        {
            Gfx.PMap = PacDecode(Raw(LevelFileName(0xAAA, level)));
            Gfx.PBlk = PacDecode(Raw(LevelFileName(0xA9A, level)));
        }

        Fill(Seg710, Raw(LevelFileName(0xA8B, level)));                   // .con -> [710] (copia tal cual)

        // 1746: fmap. Tabla de punteros por columna + listas (valor | fila<<8) terminadas en FFFF.
        byte[] fm = PacDecode(Raw(LevelFileName(0xACA, level)));
        Array.Clear(Seg712);
        int di = G(0x748);
        for (int c = 0; c < ncols; c++)
        {
            W16(Seg712, c * 2, di);
            for (int r = 0; r < nrows; r++)
            {
                byte b = fm[r * ncols + c];
                if (b != 0) { W16(Seg712, di, b | (r << 8)); di += 2; }
            }
            W16(Seg712, di, 0xFFFF); di += 2;
        }

        // 16DB: .spe. Entrada: indice de columna, palabras..., FFFF; ... FFFF. Tabla [col*2] -> offset de la lista.
        byte[] spe = Raw(LevelFileName(0xAEB, level));
        Array.Clear(Tbl716);
        di = G(0x748); int si = 0;
        while (true)
        {
            ushort ax = R16(spe, si); si += 2;
            if (ax == 0xFFFF) break;
            W16(Tbl716, ax * 2, di);
            while (true) { ushort w = R16(spe, si); si += 2; W16(Tbl716, di, w); di += 2; if (w == 0xFFFF) break; }
        }

        // 1715: .obt
        Fill(Seg714, ObjectTable.Expand(Raw(LevelFileName(0xADB, level))));

        ApplyLevelScrollParams_140A();
        return read;
    }
}
