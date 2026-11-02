namespace CoolSpotPort;

// Transicion por bloques 8x8 (disolucion de pixeles). Observed en bytes de zx.bum (cs):
//  1FD2-2005 (arma): [22C]=cs:[0EAE]=3; r=F56D; [D88]=r*64 (xchg ah,al; shr 2 x2); [D86]=cs:[0EB0+2r] (tabla 0003 0009 0010 0009 -> N=9,16,9);
//            [D8A]=0x40/N (7,4,7). Un tabla de clstab.dat (192 B = 3 tablas de 64) ya esta elegida por [D88].
//  201C-209F (un paso): dh=(alto de [D86])+1; para r=0..7, c=0..7 (bp=[D88]+r*8+c): si clstab[bp]==dh se copian del buffer [12E] (pitch 288) a VRAM
//            los pixeles del viewport 288x160 con x%8==c e y%8==r (36 columnas x 20 filas, saltos de 8). Si dh==N, [D86]=0; si no [D86]=N|dh<<8.
//  2009-201B: 201C; F514 espera [D8A] vblancos (70 Hz); repite hasta [D86]==0 (bloqueante, sin logica).
//  1EF6: con [41FF]==0 y [D86]!=0 salta a 2009 (en 0560, bucle principal, y 9F3E, bucle 9F12). Despues VRAM == [12E].
// El port no tiene VRAM de 8 bits: Program captura el fotograma anterior y el nuevo y mezcla por celda (Revealed).
public sealed class BlockTransition
{
    readonly EntityUpdater _u;
    readonly byte[] _clstab;           // clstab.dat -> gs:[730]

    public BlockTransition(EntityUpdater u, string originalDir)
    {
        _u = u;
        string p = Path.Combine(originalDir, "clstab.dat");
        _clstab = File.Exists(p) ? File.ReadAllBytes(p) : Array.Empty<byte>();
    }

    public bool Active => _u.RdCs(0xD86) != 0;                       // 1EF6: cmp [D86],0
    public int N => _u.RdCs(0xD86) & 0xFF;                           // dl
    public int Ticks70PerStep => _u.RdCs(0xD8A);                     // cx de F514
    public int Level { get; private set; }                           // dh tras el ultimo paso 201C

    // 1FD2-2005. cf: carry de entrada de F56D (indefinido en el original: depende del llamador; se usa 0).
    public void Arm_1FD2()
    {
        _u.WrCs(0x22C, _u.RdCs(0xEAE));                              // 1FD5-1FD9
        ushort r = _u.Random_F56D_CF(false);                         // 1FDD
        _u.WrCs(0xD88, (ushort)((((r & 0xFF) << 8) | (r >> 8)) >> 2));   // 1FE1-1FE7
        ushort dx = _u.RdCs((ushort)(0xEAE + 2 * (r + 1)));          // 1FEC-1FF1
        _u.WrCs(0xD86, dx);                                          // 1FF5
        int dl = dx & 0xFF;
        _u.WrCs(0xD8A, (ushort)(dl == 0 ? 0 : 0x40 / dl));           // 1FFA-2001 (div dl; ah=0)
        Level = 0;
    }

    // 201C-207A: un paso. Tras N pasos [D86]=0.
    public void Step_201C()
    {
        ushort dx = _u.RdCs(0xD86);
        if (dx == 0) return;
        int dh = (dx >> 8) + 1, dl = dx & 0xFF;
        Level = dh;
        _u.WrCs(0xD86, (ushort)(dh == dl ? 0 : (dl | (dh << 8))));   // 206F-2075
    }

    // Pixel (x,y) del viewport (coordenadas relativas 0..287, 0..159) ya copiado al nuevo fotograma tras los pasos hechos.
    public bool Revealed(int x, int y)
    {
        if (_clstab.Length < 192) return true;
        int bp = _u.RdCs(0xD88) + (y & 7) * 8 + (x & 7);
        return bp >= _clstab.Length || _clstab[bp] <= Level;
    }

    // Termina de golpe (snapshot / pruebas): equivale a completar 2009.
    public void Finish() { _u.WrCs(0xD86, 0); Level = 0; }
}
