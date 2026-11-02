namespace CoolSpotPort;

// FUNC_PaletteGradient_D8C7 (cs:D8C7-D997; observed, bytes desensamblados). Genera el degradado DAC (6 bits) de la paleta [126]:
// n entradas desde el indice [30E] (imagen 0xC0), n = ([2DF] + [310]+2) / ([310]+2) = (160+3)/3 = 54. Se llama en la carga de nivel (1239) y en 42E7 (fin de nivel).
// Canal R,G,B: bit de "arranque" s (de ax=[314] o rand(6)+1 distinto de bp) y bit de "direccion" d (de bp=[312] o rand&7):
//   s=0: empieza en 0, paso +p si d=1 (si no 0);  s=1: empieza en 0x3FFF, paso 0 si d=1 (si no -p).  p = 0x3FFF/n + 1.
// Escribe (valor>>8) por canal y suma el paso (aritmetica de 16 bits). [312]/[314] valen FFFF en la imagen -> aleatorios (F56D).
public static class PaletteGradient
{
    public static void Apply_D8C7(EntityUpdater u, byte[] rgb)
    {
        if (rgb.Length < 768) return;
        int di = 3 * u.RdCs(0x30E);                                  // D8CB-D8D3
        int cx = (ushort)(u.RdCs(0x310) + 2);                        // D8D5-D8DA
        int n = (ushort)(u.RdCs(0x2DF) + cx) / cx;                   // D8DD-D8E5 (div cx, dx=0)
        if (n == 0) return;
        int p = (ushort)(0x3FFF / n + 1);                            // D8E9-D8F1
        u.WrCs(0x22C, 0);                                            // D8F3
        ushort bp = u.RdCs(0x312);                                   // D8FA
        if ((short)bp < 0) bp = (ushort)(u.Random_F56D_CF(false) & 7);   // D902-D905 (CF=0 por `and ax,ax`)
        ushort ax = u.RdCs(0x314);                                   // D90A
        if ((short)ax < 0)
        {
            u.WrCs(0x22C, 6);                                        // D912
            do ax = (ushort)(u.Random_F56D_CF(false) + 1); while (ax == bp);   // D919-D91F
        }
        u.WrCs(0x22C, 0);                                            // D922
        var val = new ushort[3]; var step = new ushort[3];
        for (int k = 0; k < 3; k++)                                  // D933-D95A
        {
            bool s = (ax & 1) != 0, d = (bp & 1) != 0; ax >>= 1; bp >>= 1;
            if (!s) { val[k] = 0; step[k] = d ? (ushort)p : (ushort)0; }
            else { val[k] = 0x3FFF; step[k] = d ? (ushort)0 : (ushort)(-p); }
        }
        for (int i = 0; i < n; i++)                                  // D95D-D993
            for (int k = 0; k < 3; k++)
            {
                if (di < rgb.Length) rgb[di] = (byte)(val[k] >> 8);
                di++;
                val[k] = (ushort)(val[k] + step[k]);
            }
    }
}
