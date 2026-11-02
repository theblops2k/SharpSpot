namespace CoolSpotPort;

// Port de las rutinas de colisión/terreno llamadas por FUNC_PlayerUpdate_BF4D (decompiladofinal.c).
// Cada método cita la rutina y las direcciones cs. Las tablas de nivel (Tbl716, Tbl72E, Seg712, Seg710) son STUB:
// el port aún no carga .spe/.pac/.con en esos segmentos (docs/11, docs/13), así que valen 0 (sin terreno).
public sealed partial class PlayerLogic
{
    // PhysCtx del C (estado de colisión copiado desde/hacia cs: jf_load / jf_store).
    sealed class Phys
    {
        public short X, Y, Dx, Dy, LastSurface, Save41CF, Save41D1, LimitY, Save24E, NumColBytes;
        public ushort Mask41D3, ObjCount;
        public readonly ushort[] Buf = new ushort[16];
    }
    readonly Phys P = new();

    void Load()
    {
        P.X = (short)G(0x2EA); P.Y = (short)G(0x2EC); P.Dx = (short)G(0x41C5); P.Dy = (short)G(0x41C7);
        P.Mask41D3 = G(0x41D3); P.LimitY = (short)G(0x41ED); P.NumColBytes = (short)G(0x748); P.ObjCount = G(0x758);
        P.LastSurface = (short)G(0x41C9); P.Save41CF = (short)G(0x41CF); P.Save41D1 = (short)G(0x41D1); P.Save24E = (short)G(0x24E);
    }

    void Store()
    {
        S(0x2EA, (ushort)P.X); S(0x2EC, (ushort)P.Y); S(0x41C5, (ushort)P.Dx); S(0x41C7, (ushort)P.Dy);
        S(0x41D3, P.Mask41D3); S(0x41C9, (ushort)P.LastSurface); S(0x41CF, (ushort)P.Save41CF);
        S(0x41D1, (ushort)P.Save41D1); S(0x24E, (ushort)P.Save24E);
    }

    // ---- FUNC_FindFloorShape (cs:17A2). seg = Seg712 ----
    ushort FindFloorShape(short x, short y, short numColBytes)
    {
        ushort dx = 0;
        short row = (short)(y >> 4);
        short si = (short)(x >> 4);
        si = (short)(si + si);
        if (si < 0) return 0;
        if (si >= numColBytes) return 0;
        ushort p = R16(Seg712, si);
        for (;;)
        {
            ushort w = R16(Seg712, p); p = (ushort)(p + 2);
            if (w == 0xFFFF) break;
            short r = (short)(w >> 8);
            if (r < row) continue;
            if (r == row) dx = w;
            break;
        }
        return (ushort)(dx & 0xFF);
    }

    static short ConHeightM1(byte[] con, ushort shape, ushort si, out bool has)
    {
        byte al = (byte)(shape - 1);
        has = false;
        if (shape == 0 || al == 0) return 0;
        ushort bx = (ushort)((short)(sbyte)al * 16);
        byte h = con[(ushort)(bx + si)];
        if (h == 0) return 0;
        has = true;
        return (short)((short)(sbyte)h - 1);
    }

    // ---- FUNC_LandOnFloorSi (cs:8F23-8FBD) ----
    short LandOnFloorSi(ushort si)
    {
        short hm1 = ConHeightM1(Seg710, FindFloorShape(P.X, P.Y, P.NumColBytes), si, out bool has);
        if (has)
        {
            short cx = (short)(((ushort)P.Y & 0xFFF0) + hm1);
            P.LastSurface = cx;
            if (!(P.Y > cx))
            {
                if (cx > P.Dy) { P.Y = P.Dy; return 0; }
                P.Y = cx;
                return -1;
            }
        }
        P.Y = (short)((ushort)P.Y & 0xFFF0);
        for (;;)
        {
            P.Y = (short)(P.Y + 0x10);
            if (P.Y > P.Dy) break;
            if (P.Y >= P.LimitY) break;
            hm1 = ConHeightM1(Seg710, FindFloorShape(P.X, P.Y, P.NumColBytes), si, out has);
            if (!has) continue;
            P.Y = (short)(P.Y + hm1);
            if (P.Y <= P.Dy) return -1;
            break;
        }
        P.Y = P.Dy;
        return 0;
    }

    // ---- FUNC_CollectColumnShapes (cs:8B9B-8BF7) ----
    ushort CollectColumnShapes()
    {
        short cx = (short)((short)(P.Y - 0x10) >> 4);
        ushort bx = 0;
        ushort sx = (ushort)((ushort)P.X >> 4);
        ushort si = (ushort)(sx + sx);
        if ((short)si < P.NumColBytes)
        {
            ushort p = R16(Seg712, si);
            for (;;)
            {
                ushort w = R16(Seg712, p); p = (ushort)(p + 2);
                if (w == 0xFFFF) break;
                short ax = (short)((w >> 8) - cx);
                if (ax < 0) continue;
                if (ax > 2) break;
                if ((bx >> 1) < 16) P.Buf[bx >> 1] = w;
                bx = (ushort)(bx + 2);
                if (ax < 2) continue;
                break;
            }
        }
        return (ushort)(bx >> 1);
    }

    // Recorrido de objetos sólidos del heap (8A84-8A95 / 8C24-8C35). Devuelve true y fija P.Y/ret si hay golpe.
    // Salvaguarda: el original cicla indefinidamente con un word de lista = 0; aquí se corta tras 1e6 pasos (registrado en Stubs).
    bool SolidScan(ushort bp, bool upFirst, out short ret)
    {
        ret = 0;
        ushort di = 0, cx = P.ObjCount;
        int guard = 0;
        for (;;)
        {
            short bx = (short)H.Rd16(di);
            if (bx >= 0)
            {
                di = (ushort)(di + bx);
                if (++guard > 1000000) { Stubs.Add("heap-scan-loop"); return false; }
                continue;
            }
            bool yIn = upFirst
                ? !((ushort)P.Y < H.Rd16(di + 0x44)) && !((ushort)P.Y >= H.Rd16(di + 0x48))     // 8AC0 jb, 8AC6 jae
                : !((ushort)P.Y >= H.Rd16(di + 0x48)) && !((ushort)P.Y < H.Rd16(di + 0x44));    // 8C5F jae, 8C6C jb
            if ((bx & 0x4000) != 0 &&
                (P.Mask41D3 & H.Rd16(di + 0x40)) != 0 &&
                !(P.X < (short)H.Rd16(di + 0x42)) &&
                !(P.X > (short)H.Rd16(di + 0x46)) && yIn)
            {
                P.Y = (short)(H.Rd16(di + 0x4A) - W(bp, 0x1C) - W(bp, 0x18));
                ret = (short)H.Rd16(di + 0x3E);
                return true;
            }
            di = (ushort)(di + (bx & 0x7FF));
            cx = (ushort)(cx - 1);
            if (cx == 0) return false;
        }
    }

    // ---- FUNC_TileWallCollision (cs:8A70-8B9A) ----
    short TileWallCollision(ushort bp)
    {
        short box = (short)(W(bp, 0x18) + W(bp, 0x1C));
        P.Y = (short)(P.Y + box);
        if (SolidScan(bp, true, out short hit)) return hit;
        ushort si = (ushort)((ushort)P.X & 0xF);
        P.Save24E = P.Y;
        ushort n = 0;
        if (!(P.Y >= P.LimitY)) n = CollectColumnShapes();
        if (n != 0)
        {
            short dx = 0x63;
            P.Buf[3] = 0;
            for (ushort i = 0; i < n; i++)
            {
                ushort ax = P.Buf[i];
                ushort bx = (ushort)((ax & 0xFF) - 1);
                if (bx == 0) continue;
                bx = (ushort)(bx << 4);
                byte bl = (byte)(Seg710[(ushort)(bx + si)] - 1);
                if ((bl & 0x80) != 0) continue;
                ax = (ushort)((ax & 0xFF00) >> 4);
                ax = (ushort)((ax & 0xFF00) | (byte)((ax & 0xFF) + bl));
                bx = ax;
                ax = (ushort)(ax - (ushort)P.Y);
                if ((short)ax < 0) ax = (ushort)(-(short)ax - 8);
                if ((short)ax >= dx) continue;
                dx = (short)ax;
                P.Buf[3] = bx;
            }
            if (P.Buf[3] != 0)
            {
                P.Y = (short)((short)P.Buf[3] - box);
                return -1;
            }
        }
        P.Y = (short)(P.Save24E - box);
        return 0;
    }

    // ---- FUNC_StepAlongDx (cs:8DC5-8DF5) ----
    bool StepAlongDx(ref ushort si)
    {
        if (P.Dx < 0)
        {
            P.X = (short)(P.X - 1);
            si = (ushort)((ushort)P.X & 0xF);
            P.Dx = (short)(P.Dx + 1);
        }
        else
        {
            P.X = (short)(P.X + 1);
            si = (ushort)((ushort)P.X & 0xF);
            P.Dx = (short)(P.Dx - 1);
        }
        return P.Dx != 0;
    }

    // ---- FUNC_ResolveLanding (cs:8CB8-8D02) ----
    short ResolveLanding(ushort bp, ushort si)
    {
        short box = (short)(W(bp, 0x1C) + W(bp, 0x18));
        short landed = 0;
        P.Dy = (short)(P.Dy + P.Y);
        if (P.Y >= P.LimitY) P.Y = P.Dy;
        else landed = (short)(LandOnFloorSi(si) != 0 ? -1 : 0);
        P.Y = (short)(P.Y - box);
        return landed;
    }

    // ---- FUNC_ProbeUpwardMove (cs:8DF6-8F22) ----
    short ProbeUpwardMove(ushort bp)
    {
        short sx = P.X, sy = P.Y, sdx = P.Dx, sdy = P.Dy;
        ushort si;
        P.X = (short)(P.X + P.Dx);
        P.Dy = (short)(sy + 3);
        P.Y = (short)(P.Y + sdy);
        si = (ushort)((ushort)P.X & 0xF);
        if (!(P.Y >= P.LimitY) && LandOnFloorSi(si) == 0)
        {
            P.Dy = sdy; P.Dx = sdx; P.Y = sy; P.X = sx;
            si = (ushort)(si + ((ushort)P.X & 0xF));
            P.Save41CF = P.Y;
            P.Save41D1 = P.Dy;
            P.Dy = (short)(P.Dy + P.Save41CF + 3);
            if (!(P.Y >= P.LimitY))
            {
                for (;;)
                {
                    if (LandOnFloorSi(si) != 0)
                    {
                        P.Y = P.Save41CF;
                        P.Dy = P.Save41CF;
                        P.Save41CF = (short)(P.Save41CF - 3);
                        P.Y = P.Save41CF;
                        for (;;)
                        {
                            if (!StepAlongDx(ref si)) goto restore;
                            if (LandOnFloorSi(si) != 0)
                            {
                                P.Dx = (short)(-P.Dx);
                                StepAlongDx(ref si);
                                P.Y = P.Dy;
                                return TileWallCollision(bp);
                            }
                            P.Y = P.Save41CF;
                        }
                    }
                    P.Y = P.Save41CF;
                    if (!StepAlongDx(ref si)) break;
                }
            }
        }
    restore:
        P.Dy = sdy;
        P.Dx = sdx;
        P.Y = (short)(sy + sdy);
        P.X = (short)(sx + sdx);
        return 0;
    }

    // ---- FUNC_PlayerGroundCollision (cs:8BF8-8DC4) ----
    short PlayerGroundCollision(ushort bp)
    {
        short box = (short)(W(bp, 0x1C) + W(bp, 0x18));
        ushort si;
        P.Y = (short)(P.Y + box);
        if (P.Dy > 0)
        {
            P.X = (short)(P.X + P.Dx);
            if (SolidScan(bp, false, out short hit)) return hit;           // 8C83-8C89 (x queda x+dx)
            P.X = (short)(P.X - P.Dx);
        }
        if (P.Dx == 0)
        {
            if (P.Dy <= 0)
            {
                P.Y = (short)(P.Y + P.Dy);
                P.Y = (short)(P.Y - box);
                return 0;
            }
            si = (ushort)((ushort)P.X & 0xF);
            return ResolveLanding(bp, si);
        }
        if (P.Dy <= 0)
        {
            short r = ProbeUpwardMove(bp);
            P.Y = (short)(P.Y - box);
            return r;
        }
        si = (ushort)((ushort)P.X & 0xF);
        P.Y = (short)(P.Y - 3);
        P.Dy = (short)(P.Dy + 3);
        P.Save41D1 = P.Dy;
        P.Dy = (short)(P.Dy + P.Y);
        P.Save41CF = P.Y;
        if (!(P.Y >= P.LimitY))
        {
            for (;;)
            {
                if (LandOnFloorSi(si) != 0)
                {
                    P.Y = P.Save41CF;
                    P.Dy = P.Save41D1;
                    if (ResolveLanding(bp, si) == 0) return TileWallCollision(bp);
                    return -1;
                }
                P.Y = P.Save41CF;
                if (!StepAlongDx(ref si)) break;
            }
        }
        P.Dy = P.Save41D1;
        return ResolveLanding(bp, si);
    }

    // ---- FUNC_BlockHorizontalOnTile (cs:C2ED-C35D) ----
    void BlockHorizontalOnTile(ushort bp, short x, short y)
    {
        ushort bx = (ushort)((((ushort)x) >> 4) * 2);
        ushort di = R16(Tbl716, bx);
        if (di == 0) return;
        ushort dx = (ushort)(y + (short)W(bp, 0x18) + (short)W(bp, 0x1C));
        if (W(bp, 0x3E) == 0) dx = (ushort)(dx - 0xC);
        byte dl = (byte)(dx >> 4);
        for (;;)
        {
            byte b = Tbl716[di];
            if (dl == b) break;
            if (dl < b) return;
            di = (ushort)(di + 2);
        }
        byte id = Tbl716[(ushort)(di + 1)];
        if ((R16(Tbl72E, id) & 0x40) != 0)
        {
            P.Dx = 0;
            S(0x424B, 0xFFFF);
        }
    }

    // ---- FUNC_CheckCeilingOrLedge (cs:C199-C289) con sincronización cs <-> Phys (jf_CheckCeilingOrLedge) ----
    short CheckCeilingOrLedge(ushort bp)
    {
        Load();
        short r = CheckCeilingOrLedgeCore(bp, (short)G(0x4243), (short)G(0x4247));
        Store();
        return r;
    }

    short CheckCeilingOrLedgeCore(ushort bp, short limL, short limR)
    {
        if (B(bp, 0x5A) != 0)
        {
            if (P.Dx != 0)
            {
                if (P.Dx < 0)
                {
                    P.X = (short)(P.X - 0x10);
                    BlockHorizontalOnTile(bp, P.X, P.Y);
                    P.X = (short)(P.X + 0x10);
                    P.X = (short)(P.X + P.Dx);
                    if (!(P.X >= limL)) { P.X = limL; S(0x424B, 0xFFFF); }
                }
                else
                {
                    P.X = (short)(P.X + 0x10);
                    BlockHorizontalOnTile(bp, P.X, P.Y);
                    P.X = (short)(P.X - 0x10);
                    P.X = (short)(P.X + P.Dx);
                    if (!(P.X <= limR)) { P.X = limR; S(0x424B, 0xFFFF); }
                }
            }
            return TileWallCollision(bp);
        }
        if (P.Dx != 0)
        {
            if (P.Dx < 0)
            {
                P.X = (short)(P.X - 0x10);
                BlockHorizontalOnTile(bp, P.X, P.Y);
                P.X = (short)(P.X + 0x10);
                if (!((short)(P.X + P.Dx) >= limL)) P.Dx = (short)(limL - P.X);
            }
            else
            {
                P.X = (short)(P.X + 0x10);
                BlockHorizontalOnTile(bp, P.X, P.Y);
                P.X = (short)(P.X - 0x10);
                if (!((short)(P.X + P.Dx) <= limR)) P.Dx = (short)(limR - P.X);
            }
        }
        return PlayerGroundCollision(bp);
    }

    // pu_TileWallCollision: call 8A70 con sincronización
    short TileWallCollisionSync(ushort bp)
    {
        Load();
        short r = TileWallCollision(bp);
        Store();
        return r;
    }

    // ---- FUNC_LookupTileFlags (cs:18FA-1981) ----
    void LookupTileFlags(ushort bp, out ushort cx, out ushort dx)
    {
        ushort c = 0, d = 0;
        short ax = (short)((short)G(0x2EA) >> 4);
        ax = (short)(ax + ax);
        if (ax >= 0 && ax < (short)G(0x748))
        {
            ushort si = R16(Tbl716, ax);
            if (si != 0)
            {
                ax = (short)((short)G(0x2EC) + (short)W(bp, 0x18));
                ax = (short)(ax + (short)W(bp, 0x1C));
                ax = (short)(ax - 0xC);
                ax = (short)(ax >> 4);
                S(0x256, (ushort)ax);
                short g256 = ax;
                for (;;)
                {
                    ushort w = R16(Tbl716, si); si = (ushort)(si + 2);
                    if (w == 0xFFFF) break;
                    short lo = (short)(w & 0xFF);
                    if (lo < g256) continue;
                    if (lo == g256)
                    {
                        c = (ushort)(w >> 8);
                        w = R16(Tbl716, si); si = (ushort)(si + 2);
                        if (w == 0xFFFF) break;
                        if ((short)((w & 0xFF) - 1) != g256) break;
                        d = (ushort)(w >> 8);
                        break;
                    }
                    if ((short)(lo - 1) == g256) { d = (ushort)(w >> 8); break; }
                    cx = 0; dx = 0;                                         // 195C ret: valores crudos
                    return;
                }
            }
        }
        cx = Tbl72E[c];
        dx = Tbl72E[d];
    }

    // ---- FUNC_ProbeSideTile (cs:1982-19EE) ----
    ushort ProbeSideTile(ushort bp)
    {
        short ax = (short)G(0x2EA);
        ax = (short)(ax >> 4);
        ax = (short)(ax + ax);
        if (ax < 0) return 0;
        if (ax >= (short)G(0x748)) return 0;
        ushort si = R16(Tbl716, ax);
        if (si == 0) return 0;
        short row = (short)(ushort)(G(0x2EC) + W(bp, 0x18) + W(bp, 0x1C) - 0x28);
        row = (short)(row >> 4);
        S(0x24C, (ushort)row);
        for (;;)
        {
            ushort w = R16(Tbl716, si); si = (ushort)(si + 2);
            if (w == 0xFFFF) return 0;
            if ((short)(w & 0xFF) < row) continue;
            if ((short)(w & 0xFF) > row) return 0;
            return Tbl72E[(ushort)(w >> 8)];
        }
    }

    // ---- FUNC_CheckSliding (cs:CE05-CE4C). true = desliza (ZF=1) ----
    bool CheckSliding(ushort bp)
    {
        LookupTileFlags(bp, out ushort cx, out ushort dx);
        S(0x4235, cx); S(0x4237, dx); S(0x41C7, cx);
        if ((cx & 0x20) == 0)
        {
            S(0x41C7, dx);
            if ((dx & 0x20) == 0) return false;
        }
        SetEntityAnim(bp, 0x4CBC);
        SB(bp, 0x2E, 0);
        SB(bp, 0x62, 0xFF);
        if ((G(0x41C7) & 1) != 0) SB(bp, 0x2E, (byte)(B(bp, 0x2E) ^ 0xFF));
        return true;
    }

    // ---- FUNC_FallOnTile (cs:CF0C-CF77) ----
    void FallOnTile(ushort bp)
    {
        ushort bx;
        SW(bp, 0x3E, 0);
        SB(bp, 0x5A, 0xFF);
        SB(bp, 0x51, 0xFF);
        if (B(bp, 0x52) == 0)
        {
            SB(bp, 0x51, 0xFF);
            short st = (short)W(bp, 0x3C);
            if (st != 0)
            {
                if (st > 6) { bx = 0x525C; SW(bp, 0x3C, 9); }
                else { bx = 0x522E; SW(bp, 0x3C, 6); }
                SetEntityAnim(bp, bx);
                return;
            }
        }
        SW(bp, 0x3C, 0);
        if (CheckSliding(bp)) return;
        bx = 0x4FC2;
        if (B(bp, 0x52) == 0) bx = 0x501E;
        SetEntityAnim(bp, bx);
    }

    // ---- FUNC_ConveyorAccel (cs:CCC8-CD4A) ----
    void ConveyorAccel(ushort bp, ushort g4235, ushort g4237)
    {
        short v;
        ushort a = g4237;
        bool belt = (a & 0x10) != 0;
        if (!belt) { a = g4235; belt = (a & 0x10) != 0; }
        v = (short)W(bp, 0x4E);
        if (belt)
        {
            if ((a & 1) != 0)
            {
                if (v >= 0) v = 0;
                v = (short)(v - 4);
                if (!(v <= -16)) v = -16;
                if (!(v >= -56)) v = -56;
            }
            else
            {
                if (v < 0) v = 0;
                v = (short)(v + 4);
                if (!(v >= 16)) v = 16;
                if (!(v <= 56)) v = 56;
            }
            SW(bp, 0x4E, (ushort)v);
        }
        else if (v != 0)
        {
            bool stop;
            if (v > 0) { v = (short)(v - 4); stop = v <= 0; }
            else { v = (short)(v + 4); stop = !(v < 0); }
            if (stop) { SB(bp, 0x63, 0xFF); v = 0; }
            SW(bp, 0x4E, (ushort)v);
        }
        SW(bp, 0x4A, (ushort)(v >> 2));
    }
}
