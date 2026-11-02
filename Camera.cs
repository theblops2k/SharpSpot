namespace CoolSpotPort;
// Camara del original: FUNC_CameraUpdate_1D13 (cs:1D13-1DD1) y arranque 14E1-1528. Decompilado en decompiladofinal.c (2026-10-22).
// Los handlers de parallax (1DE8/1E31/1E60/1E79 -> [750..756]) no afectan a la posicion de camara; no portados.
public sealed class CameraLogic
{
    readonly EntityUpdater U;
    public CameraLogic(EntityUpdater u) { U = u; }

    ushort G(int a) => U.RdCs((ushort)a);
    void S(int a, int v) => U.WrCs((ushort)a, (ushort)v);

    // F4DD: ax += cx recortado a [184..186]; bx += dx recortado a [182..188] (comparaciones con signo).
    void Clamp_F4DD(ref short ax, ref short bx, short cx, short dx)
    {
        ax = (short)(ax + cx);
        if (ax < (short)G(0x184)) ax = (short)G(0x184); else if (ax > (short)G(0x186)) ax = (short)G(0x186);
        bx = (short)(bx + dx);
        if (bx < (short)G(0x182)) bx = (short)G(0x182); else if (bx > (short)G(0x188)) bx = (short)G(0x188);
    }

    // 1482-14D0 (limites F4AF/F4D2) + 14E1-1528 (camara inicial). Requiere [748],[74A],[41E3],[41E5] cargados.
    public void Init_14E1()
    {
        short cx = (short)(G(0x748) * 8 - 4 - 0x120);
        short dx = (short)(G(0x74A) * 16 - 0xA1);
        S(0x182, 0); S(0x184, 0); S(0x186, cx); S(0x188, dx);       // F4AF
        S(0x184, 0x20); S(0x182, 0x10);                             // 14CA-14D0: F4D2 (cx=0x20, dx=0x10)
        S(0x2E6, 0x120); S(0x2DF, 0xA0);                            // 14D3-14DD
        S(0xDA4, G(0x41E3)); S(0xDA6, G(0x41E5));                   // 14F1-14FE
        short ax = (short)G(0x41E3), bx = (short)G(0x41E5);
        Clamp_F4DD(ref ax, ref bx, 0, unchecked((short)0xFFA8));    // 1505-1508
        S(0x744, ax); S(0x746, bx);
        S(0xDA8, 0x90);
        S(0xDAA, G(0x41E5) - bx);                                   // 151B-1524
        U.WrCs(0x4203, 2);                                          // 1528: [4203]=2
    }

    // 1D13 (jugador = entidad en heap offset 0, di=0).
    public void Update_1D13()
    {
        var h = U.Heap;
        short newX = (short)(h.Rd16(0x0E) - 0x90);
        short dx = (short)(G(0x4217) * 2);
        if (dx == 0 && (h.RdB(0x50) != 0 || h.RdB(0x5E) != 0))
        {
            int t = G(0xDAA) & 0x7F8;
            if (t != 0x48) dx = (short)(t > 0x48 ? 2 : -2);
        }
        S(0x4217, 0);
        short y = (short)h.Rd16(0x10);
        short d = (short)(y - (short)G(0xDA6)); S(0xDA6, y);
        d = (short)(d - dx);
        short ax = (short)(d + (short)G(0xDAA));
        if (ax < 0x20 && d < 0) { dx = (short)(dx + ax - 0x20); ax = 0x20; }
        else if (ax >= 0x60 && d > 0) { dx = (short)(dx + ax - 0x60); ax = 0x60; }
        S(0xDAA, ax);
        short bx = (short)G(0x746);
        short sum = (short)(bx + dx);                               // [24C]
        S(0x24C, sum);
        short cax = newX;
        Clamp_F4DD(ref cax, ref bx, 0, dx);
        S(0x744, cax); S(0x746, bx);
        S(0xDAA, (short)G(0xDAA) + (short)(sum - bx));
    }
}
