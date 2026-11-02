namespace CoolSpotPort;

// Lógica del jugador del original: FUNC_PlayerUpdate_BF4D (cs:BF4D-C198) y las rutinas que llama (decompiladofinal.c).
// Estado: variables cs: vía EntityUpdater.RdCs/WrCs (imagen de zx.bum + campos), entidad en el heap (EntityHeap), bp = offset del jugador.
//
// STUBS DOCUMENTADOS (no inventados):
//  - Tablas de nivel (Tbl716, Tbl72E, Seg712, Seg710, Seg732, Seg73A, Seg714) y parámetros de nivel ([748],[74A],[4243..4249],[41ED]) se cargan en LevelLoader.cs (LoadLevel).
//    Siguen sin cargar los datos solo gráficos (blk, pmap/pblk, rgb, fram, att, clstab).
//  - Sonido (FUNC_PlaySound 249F): sin audio; devuelve ax (config distribuida, D8E=0 -> ax=0x26 en C45D). Rama Sound Blaster: pendiente.
//  - Handlers de impacto de CBD8 no portados: ver HitDispatch (92E8 depende de FUNC_AddScore_9418/SpawnEntityList; destinos no catalogados).
//  - Handler 0x8FBE (disparo creado por C45D) sin portar (EntityUpdater.Unported).
public sealed partial class PlayerLogic
{
    readonly EntityUpdater U;
    readonly EntityHeap H;
    public readonly byte[] Tbl716 = new byte[0x10000], Tbl72E = new byte[0x10000], Seg712 = new byte[0x10000],
                           Seg710 = new byte[0x10000], Seg732 = new byte[0x10000], Seg73A = new byte[0x10000],
                           Seg714 = new byte[0x10000];
    public readonly LevelGfx Gfx = new();               // datos graficos del nivel (blk, rgb, pmap/pblk, celdas); LevelGraphics.cs
    public ushort Di;                                   // registro di residual (contexto de sonido; sin efecto en el port)
    public readonly HashSet<string> Stubs = new();      // rutinas/ramas alcanzadas que son stub

    public PlayerLogic(EntityUpdater updater)
    {
        U = updater; H = updater.Heap;
        U.PlayerHandler = Update;
        U.TileWall8A70 = bp => TileWallCollisionSync(bp);
        U.Ground8BF8 = bp => { Load(); short r = PlayerGroundCollision(bp); Store(); return r; };   // 8BF8 de entidades (AB3C)
    }

    // ---- accesores ----
    ushort G(int a) => U.RdCs((ushort)a);
    void S(int a, int v) => U.WrCs((ushort)a, (ushort)v);
    static ushort R16(byte[] s, int o) => (ushort)(s[o & 0xFFFF] | (s[(o + 1) & 0xFFFF] << 8));
    static void W16(byte[] s, int o, int v) { s[o & 0xFFFF] = (byte)v; s[(o + 1) & 0xFFFF] = (byte)(v >> 8); }
    ushort W(ushort bp, int off) => H.Rd16((ushort)(bp + off));
    void SW(ushort bp, int off, int v) => H.Wr16((ushort)(bp + off), (ushort)v);
    byte B(ushort bp, int off) => H.RdB((ushort)(bp + off));
    void SB(ushort bp, int off, int v) => H.WrB((ushort)(bp + off), (byte)v);

    // Teclado (bytes cs:[214] izq., [216] der., [218] arriba, [21A] abajo, [21C] disparo, [21E] salto; leídos por 1C90).
    public void SetKeys(bool left, bool right, bool up, bool down, bool fire, bool jump)
    {
        U.WrCsB(0x214, (byte)(left ? 1 : 0)); U.WrCsB(0x216, (byte)(right ? 1 : 0));
        U.WrCsB(0x218, (byte)(up ? 1 : 0)); U.WrCsB(0x21A, (byte)(down ? 1 : 0));
        U.WrCsB(0x21C, (byte)(fire ? 1 : 0)); U.WrCsB(0x21E, (byte)(jump ? 1 : 0));
    }

    // Mapeo original (F3B1/F044/F476): vuelca flags cs:214..223 y el flanco [226] de ControlMap. Alternativa a SetKeys.
    public void SetControls(ControlMap m)
    {
        for (int i = 0; i < 0x10; i++) U.WrCsB((ushort)(0x214 + i), m.Flags[i]);
        U.WrCsB(0x224, m.prevButton1); U.WrCsB(0x226, m.Edge);
    }

    // Fin de paso del bucle principal (05BF-05C8): cs:[2BA]++ y cs:[41E7] = cs:[2BA].
    public void EndOfStep()
    {
        ushort ax = (ushort)(G(0x2BA) + 1);
        S(0x2BA, ax); S(0x41E7, ax);
    }

    // ---- animación (7651 / 7659 / CE4D) ----
    void SetEntityAnim(ushort bp, ushort bx)
    {
        SW(bp, 0x28, 0);
        SetEntityAnim7659(bp, bx);
    }

    void SetEntityAnim7659(ushort bp, ushort bx)
    {
        SW(bp, 0x2A, 0); SW(bp, 0x2C, 0);
        SB(bp, 0x2F, 0); SB(bp, 0x30, 0); SB(bp, 0x31, 0); SB(bp, 0x32, 0);
        SW(bp, 0x24, bx); SW(bp, 0x26, bx);
    }

    void EntityCE4D_Reset(ushort bp)
    {
        SW(bp, 0x3E, 0); SB(bp, 0x5A, 0); SB(bp, 0x51, 0); SW(bp, 0x53, 1); SB(bp, 0x62, 0);
    }

    // ---- FUNC_PlaySound (249F): sin audio. Distribuida (D92==0 o D8E<1): devuelve ax. Otras ramas: pendiente (ax sin cambio). ----
    ushort PlaySound(ushort ax)
    {
        SoundBank.Play(ax);                                // docs/17: sonido activo (emula D8E=3, D9C=1); ax devuelto sin cambio (decision del usuario)
        return ax;
    }

    // ---- FUNC_StartJump (cs:C3A6-C406) ----
    short StartJump(ushort bp, ushort g41CD)
    {
        PlaySound(8);
        SB(bp, 0x5E, 0); SB(bp, 0x59, 0); SB(bp, 0x58, 0); SB(bp, 0x5A, 0); SB(bp, 0x51, 0);
        SB(bp, 0x5F, 0); SB(bp, 0x60, 0); SB(bp, 0x62, 0); SB(bp, 0x64, 0); SB(bp, 0x53, 0);
        SB(bp, 0x56, 0xFF); SB(bp, 0x52, 0xFF);
        SW(bp, 0x3E, 1);
        if ((g41CD & 0xC) != 0xC) { SW(bp, 0x3E, 0x2A); SB(bp, 0x52, 0); }
        SetEntityAnim(bp, 0);
        return 0;
    }

    short StartJumpCur(ushort bp) => StartJump(bp, G(0x41CD));

    // ---- FUNC_WalkSpeed8 (C9E7-CA23) y FUNC_WalkSpeed8Exit (CA24-CA42) ----
    void WalkSpeed8(ushort bp, ushort g41CD, ref ushort g422B)
    {
        SW(bp, 0x3C, 0);
        if ((g41CD & 4) == 0) { g422B = 0xFFFF; SB(bp, 0x2E, 0xFF); SW(bp, 0x3C, 8); }
        else if ((g41CD & 8) == 0) { g422B = 0; SB(bp, 0x2E, 0); SW(bp, 0x3C, 8); }
    }

    short WalkSpeed8Exit(ushort bp, ushort g41CD)
    {
        if ((g41CD & 0x40) == 0)
        {
            if (B(bp, 0x56) == 0) return StartJump(bp, g41CD);
        }
        else SB(bp, 0x56, 0);
        return -1;
    }

    // ---- FUNC_PlayerTakeDamage (9649-96CD) y entrada intermedia 9658 ----
    ushort PlayerTakeDamage(ushort bp)
    {
        ushort sound;
        if (G(0x420B) != 0) return 0;
        if (W(bp, 0x3E) != 0) sound = 0x0E;
        else
        {
            if (W(bp, 0x46) != 0) return 0;
            SetEntityAnim(bp, 0x4F58);
            SB(bp, 0x59, 0xFF); SB(bp, 0x5F, 0); SB(bp, 0x60, 0); SB(bp, 0x5E, 0);
            SW(bp, 0x3C, 0);
            sound = 0x10;
        }
        return TakeDamageCommon(bp, sound);
    }

    ushort PlayerTakeDamageNoHit(ushort bp)
    {
        if (G(0x420B) != 0) return 0;
        if (W(bp, 0x46) != 0) return 0;
        SetEntityAnim(bp, 0x4F58);
        SB(bp, 0x59, 0xFF); SB(bp, 0x5F, 0); SB(bp, 0x60, 0); SB(bp, 0x5E, 0);
        SW(bp, 0x3C, 0);
        return TakeDamageCommon(bp, 0x10);
    }

    ushort TakeDamageCommon(ushort bp, ushort sound)
    {
        if (W(bp, 0x46) != 0) return 0;                                 // 9693-9697
        SB(bp, 0x50, 0); SB(bp, 0x5D, 0); SB(bp, 0x51, 0);
        SW(bp, 0x46, 0x28);
        PlaySound(sound);
        if (GameConfig.Current.Invincible) return 0xFFFF;               // Config.cfg: sin perdida de energia
        ushort lives = (ushort)(G(0x41FB) - 1);
        S(0x41FB, lives);
        if (lives == 0) S(0x41FF, 0xFFFF);
        else if ((lives & 0x8000) != 0) { S(0x41FB, 0); S(0x41FF, 0xFFFF); }
        return 0xFFFF;
    }

    // ---- FUNC_ClimbCheck (cs:C407-C45C) ----
    void ClimbCheck(ushort bp, ushort g41CD)
    {
        ushort ax;
        if ((g41CD & 4) == 0)
        {
            S(0x422B, 0xFFFF); SB(bp, 0x2E, 0xFF);
            ax = W(bp, 0x3C); if (ax == 0) ax = 4;
            S(0x41C5, (ushort)(0 - ax));
        }
        else if ((g41CD & 8) == 0)
        {
            S(0x422B, 0); SB(bp, 0x2E, 0);
            ax = W(bp, 0x3C); if (ax == 0) ax = 4;
            S(0x41C5, ax);
        }
        else { S(0x41C5, 0); SW(bp, 0x3C, 0); }
    }

    // ---- FUNC_EntityResetState (cs:C80B-C852) ----
    void EntityResetState(ushort bp, ushort ax)
    {
        SetEntityAnim(bp, 0);
        SW(bp, 0x28, 0);
        SB(bp, 0x59, 0xFF);
        S(0x423D, 0xFFFF);
        if (ax == 1)
        {
            H.Spawn9608(ax, 0x636A, 0x7A24, G(0x2EA), G(0x2EC));
            H.SpawnCC5A(0x19, G(0x2EA), G(0x2EC));
            S(0x41FB, 0);
            return;
        }
        if (ax == 6) return;
        S(0x41FB, 0);
        S(0x41FF, 0xFFFF);
    }

    // ---- FUNC_PlayerJumpFallByTable (cs:CE67-D063). Tabla cs:D064 de la imagen zx. ----
    ushort JumpFallByTable(ushort bp, ushort g41CD)
    {
        ushort cx, ax, bx;
        short dy;
        SB(bp, 0x50, 0);
        cx = W(bp, 0x3E);
        SW(bp, 0x3E, cx + 1);
        cx = (ushort)(cx << 3);
        if (B(bp, 0x52) == 0)
        {
            if ((short)W(bp, 0x3C) < 6) SW(bp, 0x3C, 6);
        }
        else SW(bp, 0x3C, 5);
        S(0x41CB, cx);
        ClimbCheck(bp, g41CD);
        bx = (ushort)(0xD064 + G(0x41CB));
        S(0x24A, bx);
        ax = G((ushort)(bx + 4));
        S(0x41C7, ax);
        SW(bp, 0x48, ax);
        dy = (short)ax;

        if (dy > 0)
        {
            if ((g41CD & 0x40) != 0) SB(bp, 0x56, 0);
            ax = G(0x4237);
            if (ax == 0x80)
            {
                if (PlayerTakeDamageNoHit(bp) != 0) return 0;
            }
            else if (ax == 4)
            {
                if (ProbeSideTile(bp) == 4)
                {
                    SW(bp, 0x3E, 0); SB(bp, 0x5E, 1);
                    SetEntityAnim(bp, 0x4CF4);
                    return 0;
                }
            }
            else if (G(0x4235) == 0x81)
            {
                EntityResetState(bp, 1);
                SW(bp, 0x0E, G(0x2EA)); SW(bp, 0x10, G(0x2EC));
                return 0;
            }
            S(0x41D3, 0x1000);
            S(0x41C5, (ushort)(G(0x41C5) + W(bp, 0x4A)));
            ax = (ushort)CheckCeilingOrLedge(bp);
            SW(bp, 0x44, ax);
            if (ax != 0)
            {
                FallOnTile(bp);
                return 0;
            }
        }
        else
        {
            if (dy == 0) S(0x41C5, 0);
            if (G(0x41C7) == 0xFF85)
            {
                bx = (ushort)(G(0x24A) - 8);
                SW(bp, 0x42, G((ushort)(bx + 4)));
                return 0xFFFF;
            }
            if ((ProbeSideTile(bp) & 0x40) != 0)
            {
                do
                {
                    S(0x41C7, 0);
                    S(0x24A, (ushort)(G(0x24A) + 8));
                    SW(bp, 0x3E, W(bp, 0x3E) + 1);
                } while ((short)G((ushort)(G(0x24A) + 0xC)) < 0);
            }
            S(0x41D3, 0x1000);
            S(0x41C5, (ushort)(G(0x41C5) + W(bp, 0x4A)));
            ax = (ushort)CheckCeilingOrLedge(bp);
            SW(bp, 0x44, ax);
            if (ax != 0) SB(bp, 0x52, 0);
        }

        for (;;)                                                        // CF78
        {
            bx = G(0x24A);
            if ((short)G((ushort)(bx + 6)) >= 0) break;
            if ((g41CD & 0x40) == 0) break;
            S(0x24A, (ushort)(bx + 8));
            SW(bp, 0x3E, W(bp, 0x3E) + 1);
        }
        bx = G(G(0x24A));
        if (bx != 0) SetEntityAnim(bp, bx);
        return 0;
    }

    // ======================= rutinas hijas de BF4D =======================

    // FUNC_ReadPlayerInput_1C90 (cs:1C90-1D12)
    void ReadPlayerInput()
    {
        ushort ax;
        if (G(0x424F) != 0)
        {
            if (G(0x424F) == 5) return;
            ax = Seg73A[G(0x2BA)];
            ax = (ushort)(ax | (ax << 8));
            S(0x0D82, ax); S(0x41CD, ax); S(0x423B, ax);
            return;
        }
        ax = 0;
        if (U.RdCsB(0x21C) != 0) ax |= 0x80;
        if (U.RdCsB(0x21E) != 0) ax |= 0x40;
        if (U.RdCsB(0x216) != 0) ax |= 0x08;
        else if (U.RdCsB(0x214) != 0) ax |= 0x04;
        if (U.RdCsB(0x218) != 0)
        {
            ax |= 0x01;
            if (G(0x4239) == 0) ax |= 0x40;
        }
        else if (U.RdCsB(0x21A) != 0) ax |= 0x02;
        ax ^= 0xFFFF;
        S(0x41CD, ax); S(0x423B, ax);
    }

    // Prueba sintetica de la mascara de 1C90: (flags 214,216,218,21A,21C,21E, [4239], [424F]) -> [41CD]/[423B] esperado.
    public bool SelfTestInputMask()
    {
        int fails = 0;
        void T(string n, int l, int r, int u, int d, int fire, int jump, int g4239, int g424F, int expect)
        {
            S(0x41CD, 0x1234); S(0x423B, 0x1234);
            U.WrCsB(0x214, (byte)l); U.WrCsB(0x216, (byte)r); U.WrCsB(0x218, (byte)u); U.WrCsB(0x21A, (byte)d);
            U.WrCsB(0x21C, (byte)fire); U.WrCsB(0x21E, (byte)jump);
            S(0x4239, g4239); S(0x424F, g424F);
            ReadPlayerInput();
            bool ok = G(0x41CD) == expect && G(0x423B) == expect;
            if (!ok) fails++;
            Console.WriteLine($"  {(ok ? "OK  " : "FAIL")} {n}: 41CD={G(0x41CD):X4} 423B={G(0x423B):X4} esperado={expect:X4}");
        }
        T("sin teclas",         0, 0, 0, 0, 0, 0, 0, 0, 0xFFFF);
        T("fire",               0, 0, 0, 0, 1, 0, 0, 0, 0xFF7F);
        T("jump",               0, 0, 0, 0, 0, 1, 0, 0, 0xFFBF);
        T("der",                0, 1, 0, 0, 0, 0, 0, 0, 0xFFF7);
        T("izq",                1, 0, 0, 0, 0, 0, 0, 0, 0xFFFB);
        T("izq+der -> der",     1, 1, 0, 0, 0, 0, 0, 0, 0xFFF7);
        T("arriba [4239]=0",    0, 0, 1, 0, 0, 0, 0, 0, 0xFFBE);   // 0x01|0x40
        T("arriba [4239]!=0",   0, 0, 1, 0, 0, 0, 1, 0, 0xFFFE);
        T("abajo",              0, 0, 0, 1, 0, 0, 0, 0, 0xFFFD);
        T("arriba+abajo -> arriba", 0, 0, 1, 1, 0, 0, 1, 0, 0xFFFE);
        T("todo",               1, 1, 1, 1, 1, 1, 0, 0, 0xFF36);   // 80|40|08|01 = C9 -> ~ = FF36
        T("demo [424F]=5: sin cambio", 0, 1, 0, 0, 1, 0, 0, 5, 0x1234);
        S(0x424F, 0);
        Console.WriteLine(fails == 0 ? "inputmask: OK" : $"inputmask: {fails} FALLOS");
        return fails == 0;
    }

    // FUNC_PlayerFaceByInput_C6D0
    void FaceByInput(ushort bp)
    {
        ushort g = G(0x41CD);
        if ((g & 0x04) == 0) { S(0x422B, 0xFFFF); SB(bp, 0x2E, 0xFF); }
        else if ((g & 0x08) == 0) { S(0x422B, 0); SB(bp, 0x2E, 0); }
    }

    // FUNC_PlayerTryJump_C9C6
    short TryJump(ushort bp)
    {
        if ((G(0x41CD) & 0x40) == 0)
        {
            if (B(bp, 0x56) == 0) { StartJumpCur(bp); return 0; }
        }
        else SB(bp, 0x56, 0);
        return -1;
    }

    // FUNC_PlayerUpdraft_CD4B
    ushort Updraft(ushort bp)
    {
        ushort cx, ax;
        byte al;
        if (G(0x4235) != 2)
        {
            if (B(bp, 0x61) == 0) return 0xFFFF;
            if ((short)G(0x2EC) >= 0x40)
            {
                cx = G(0x4235);
                S(0x41C5, cx);
                if ((cx & 0x20) == 0)
                {
                    cx = G(0x4237);
                    S(0x41C5, cx);
                    if ((cx & 0x20) == 0) goto L_CDB6;
                }
                ax = B(bp, 0x61);
                if ((cx & 1) != 0) ax = (ushort)(0 - ax);
                SW(bp, 0x4E, ax);
            }
            SB(bp, 0x61, 0);
            S(0x4241, 0x20);
            StartJumpCur(bp);
            SW(bp, 0x3E, 0x9A);
            SB(bp, 0x52, 0);
            return 0xFFFF;
        }
    L_CDB6:
        if (B(bp, 0x61) == 0)
        {
            SetEntityAnim(bp, 0x5002);
            S(0x4241, 0);
            SB(bp, 0x61, 0x10);
        }
        SB(bp, 0x59, 0);
        al = (byte)(B(bp, 0x61) + 1);
        if (al >= 0x40) al = 0x40;
        SB(bp, 0x61, al);
        ax = (ushort)(al >> 2);
        S(0x2EC, (ushort)(G(0x2EC) - ax));
        if ((G(0x2EA) & 0x0F) != 0) S(0x2EA, (ushort)(G(0x2EA) - 1));
        return 0;
    }

    // FUNC_PlayerFreeMove_C576
    void FreeMove(ushort bp)
    {
        ushort cx, dx;
        dx = G(0x424D);
        S(0x41CD, dx);
        cx = G(0x423B);
        S(0x41C5, cx);
        if ((cx & 1) == 0 && G(0x2EC) >= G(0x4245)) S(0x2EC, (ushort)(G(0x2EC) - dx));
        if ((cx & 2) == 0 && !(G(0x2EC) > G(0x4249))) S(0x2EC, (ushort)(G(0x2EC) + dx));
        if ((cx & 4) == 0)
        {
            S(0x422B, 0xFFFF); SB(bp, 0x2E, 0xFF);
            if (G(0x2EA) >= G(0x4243)) S(0x2EA, (ushort)(G(0x2EA) - dx));
        }
        if ((cx & 8) == 0)
        {
            S(0x422B, 0); SB(bp, 0x2E, 0);
            if (!(G(0x2EA) > G(0x4247))) S(0x2EA, (ushort)(G(0x2EA) + dx));
        }
    }

    // FUNC_PlayerRiseStep_C35E
    ushort RiseStep(ushort bp)
    {
        if (B(bp, 0x30) == 0)
        {
            if (TryJump(bp) != 0)
            {
                SB(bp, 0x57, 0);
                SW(bp, 0x3C, 2);
                ClimbCheck(bp, G(0x41CD));
                SW(bp, 0x4C, W(bp, 0x4C) - 1);
                S(0x41C7, (ushort)((short)W(bp, 0x4C) >> 4));
                CheckCeilingOrLedge(bp);
                U.EntityAdvanceAnim_72DD(new Entity(H, bp));
                return W(bp, 0x28);
            }
        }
        else StartJumpCur(bp);
        SW(bp, 0x4C, 0);
        return 0;
    }

    // FUNC_PlayerFireShot_C45D (ax de PlaySound(0x26) = 0x26 en configuración distribuida; decisión del usuario)
    short FireShot(ushort bp)
    {
        ushort ax, bx, di;
        if ((G(0x41CD) & 0x80) != 0) { SB(bp, 0x57, 0); return -1; }
        if (B(bp, 0x57) != 0) return -1;
        if ((ushort)(G(0x41E7) - W(bp, 0x40)) < 2) return -1;
        FaceByInput(bp);
        SB(bp, 0x57, 0xFF);
        if (G(0x41EF) >= 6) return -1;
        S(0x41EF, (ushort)(G(0x41EF) + 1));
        SW(bp, 0x40, G(0x41E7));
        ax = PlaySound(0x26);
        di = H.AllocBlock(0x40);
        Di = di;
        H.InitDefaults(di, ax, G(0x2EA), G(0x2EC));
        SW(di, 0x3E, 0);
        SW(di, 0x06, 0x8FBE);
        ax = (ushort)((G(0x41CD) & 0x0F) * 2);
        SW(di, 0x3C, ax);
        bx = G((ushort)(0x7BC0 + ax));
        H.SetField34(di, bx);
        H.SetAnimClear(di, 0x5888);
        SB(di, 0x2E, B(bp, 0x2E));
        S(0x41C5, G(0x2EA));
        S(0x41C7, G(0x2EC));
        bx = (ushort)((W(bp, 0x28) & 0x1FFF) * 2);
        ax = (ushort)(short)(sbyte)(byte)(Seg732[bx] - 0x80);
        if (B(di, 0x2E) != 0) ax = (ushort)(0 - ax);
        S(0x41C5, (ushort)(G(0x41C5) + ax));
        ax = (ushort)(short)(sbyte)(byte)(Seg732[(ushort)(bx + 1)] - 0x80);
        S(0x41C7, (ushort)(G(0x41C7) + ax));
        uint sum = (uint)G(0x41C7) + 0x0C;
        S(0x41C7, (ushort)sum);
        S(0x22C, 0x10);
        ax = U.Random_F56D_CF(sum > 0xFFFFu);
        ax = (ushort)(ax - 8);
        S(0x41C7, (ushort)(G(0x41C7) + ax));
        SW(di, 0x0E, G(0x41C5));
        SW(di, 0x10, G(0x41C7));
        SW(di, 0x3A, W(bp, 0x3C));
        if (B(bp, 0x2E) != 0) SW(di, 0x3A, 0 - W(di, 0x3A));
        return 0;
    }

    // FUNC_PlayerClimbStep_C5FB
    ushort ClimbStep(ushort bp)
    {
        ushort g, ax;
        byte al;
        S(0x41C5, 0);
        S(0x41C7, 0);
        S(0x2EA, (ushort)((G(0x2EA) & 0xFFF0) | 0x0007));
        FaceByInput(bp);
        g = G(0x41CD);
        if ((g & 0x40) == 0)
        {
            if (((g & 0x0C) != 0x0C || G(0x4239) != 0) && B(bp, 0x56) == 0)
            {
                StartJumpCur(bp);
                SB(bp, 0x52, 0xFF);
                SW(bp, 0x3E, 0x53);
                return 0xFFFF;
            }
        }
        else SB(bp, 0x56, 0);
        if ((G(0x41CD) & 1) == 0 && (byte)ProbeSideTile(bp) == 4)
        {
            al = B(bp, 0x5E);
            SB(bp, 0x5E, (al & 7) + 1);
            S(0x41C7, 0xFFFB);
        }
        else if ((G(0x41CD) & 2) == 0)
        {
            al = (byte)(B(bp, 0x5E) - 1);
            if (al == 0) al = 8;
            SB(bp, 0x5E, al);
            S(0x41C7, 5);
            if (G(0x4235) != 4)
            {
                SB(bp, 0x5E, 0);
                SW(bp, 0x42, 0);
                return 0;
            }
        }
        SW(bp, 0x3C, 0);
        S(0x2EC, (ushort)(G(0x2EC) + G(0x41C7)));
        ax = (ushort)((ushort)(short)(sbyte)B(bp, 0x5E) + 0x8014);
        SW(bp, 0x28, ax);
        return ax;
    }

    // FUNC_PlayerFall_C6FD
    void Fall(ushort bp)
    {
        ushort cx, dx, g;
        short ax;
        SB(bp, 0x50, 0);
        dx = W(bp, 0x42);
        if ((short)dx < 0x0E) { dx = (ushort)(dx + 1); SW(bp, 0x42, dx); }
        S(0x41C7, dx);
        S(0x41C5, 0);
        g = G(0x41CD);
        if ((g & 0x04) == 0) { S(0x422B, 0xFFFF); SB(bp, 0x2E, 0xFF); S(0x41C5, 0xFFFA); }
        else if ((g & 0x08) == 0) { S(0x422B, 0); SB(bp, 0x2E, 0); S(0x41C5, 6); }
        else SW(bp, 0x3C, 0);
        cx = G(0x4235);
        dx = G(0x4237);
        if (cx == 0x81 || dx == 0x81) { EntityResetState(bp, 1); return; }
        if (cx == 0x80 || dx == 0x80)
        {
            if (PlayerTakeDamage(bp) != 0) return;
        }
        else
        {
            if (cx == 4 && (byte)ProbeSideTile(bp) == 4)
            {
                SB(bp, 0x53, 0); SB(bp, 0x5E, 1);
                SetEntityAnim(bp, 0x4CF4);
                return;
            }
            if ((short)G(0x2EC) >= (short)G(0x4249)) { EntityResetState(bp, 5); return; }
        }
        S(0x41D3, 0x4000);
        S(0x41C5, (ushort)(G(0x41C5) + W(bp, 0x4A)));
        ax = CheckCeilingOrLedge(bp);
        SW(bp, 0x44, (ushort)ax);
        if (ax == 0) return;
        SB(bp, 0x5A, 0xFF);
        if (CheckSliding(bp)) { SB(bp, 0x53, 0); return; }
        if ((sbyte)B(bp, 0x53) < 0) { SB(bp, 0x53, 0); SetEntityAnim(bp, 0x4E86); }
        else { SB(bp, 0x53, 0); SetEntityAnim(bp, 0x4C0C); }
    }

    // FUNC_PlayerWalkOnGround_C853
    short WalkOnGround(ushort bp)
    {
        ushort g;
        short ax;
        S(0x41C5, 0);
        S(0x41C7, 0);
        if (G(0x4235) == 0x80 || G(0x4237) == 0x80)
        {
            if (PlayerTakeDamage(bp) != 0) return 0;
        }
        if (B(bp, 0x62) == 0)
        {
            g = G(0x41CD);
            if ((g & 0x04) == 0)
            {
                SB(bp, 0x5D, 0); SB(bp, 0x55, 0); SB(bp, 0x50, 0);
                if (B(bp, 0x51) == 0)
                {
                    SB(bp, 0x51, 0xFF); SB(bp, 0x54, 0xFF);
                    SetEntityAnim(bp, 0x51F8);
                    SW(bp, 0x3C, 4);
                }
                S(0x422B, 0xFFFF);
                SB(bp, 0x2E, 0xFF);
                S(0x41C5, (ushort)(0 - W(bp, 0x3C)));
            }
            else if ((g & 0x08) == 0)
            {
                SB(bp, 0x5D, 0); SB(bp, 0x55, 0); SB(bp, 0x50, 0);
                if (B(bp, 0x51) == 0)
                {
                    SB(bp, 0x51, 0xFF); SB(bp, 0x54, 0xFF);
                    SetEntityAnim(bp, 0x51F8);
                    SW(bp, 0x3C, 4);
                }
                S(0x422B, 0);
                SB(bp, 0x2E, 0);
                S(0x41C5, W(bp, 0x3C));
            }
        }
        if (G(0x41C5) != 0 && B(bp, 0x5B) != 0 && B(bp, 0x5C) != 0)
        {
            SetEntityAnim(bp, 0x522E);
            SB(bp, 0x51, 0xFF);
        }
        S(0x41D3, 0x2000);
        S(0x424B, 0);
        S(0x41C5, (ushort)(G(0x41C5) + W(bp, 0x4A)));
        ax = CheckCeilingOrLedge(bp);
        SW(bp, 0x44, (ushort)ax);
        if (ax == 0)
        {
            SB(bp, 0x51, 0);
            SW(bp, 0x42, 2);
            return -1;
        }
        if (G(0x424B) == 0)
        {
            if (B(bp, 0x64) != 0)
            {
                SB(bp, 0x64, 0); SB(bp, 0x51, 0);
                SetEntityAnim(bp, 0x4C0C);
            }
        }
        else if (W(bp, 0x26) != 0x509A && B(bp, 0x51) != 0 && W(bp, 0x4E) == 0)
        {
            SetEntityAnim(bp, 0x509A);
            SB(bp, 0x64, 0xFF);
        }
        return 0;
    }

    // FUNC_PlayerLookDown_CA43 / FUNC_PlayerLookUp_CA87
    ushort LookDownUp(ushort bp, ushort anim, ushort g4217)
    {
        ushort ax;
        SW(bp, 0x3C, 0);
        if (B(bp, 0x51) != 0 || B(bp, 0x50) != 0) SetEntityAnim(bp, anim);
        SB(bp, 0x51, 0);
        S(0x4217, g4217);
        SB(bp, 0x54, 0xFF);
        SB(bp, 0x50, 0);
        ax = 0xFFFF;
        if (B(bp, 0x5A) != 0)
        {
            S(0x41D3, 0x8000);
            ax = (ushort)TileWallCollisionSync(bp);
        }
        return ax;
    }

    // FUNC_PlayerLandOrSlide_CAC6 (devuelve -1 o 0)
    short LandOrSlide(ushort bp)
    {
        ushort ax, bx, dx;
        if (B(bp, 0x2F) != 0) return 0;
        if (B(bp, 0x63) != 0)
        {
            SB(bp, 0x63, 0);
            if (B(bp, 0x62) != 0) { SB(bp, 0x62, 0); SB(bp, 0x54, 0xFF); }
        }
        if (B(bp, 0x62) == 0)
        {
            if (B(bp, 0x54) != 0) goto L_CB2A;
            if (B(bp, 0x50) == 0) goto L_CB2A;
            SB(bp, 0x50, 0xFF);
            if (W(bp, 0x26) == 0x4C0C) goto L_CB31;
        }
        S(0x41D3, 0x8000);
        ax = (ushort)TileWallCollisionSync(bp);
        SW(bp, 0x44, ax);
        if (ax == 0) goto L_CB73;
        return 0;
    L_CB2A:
        S(0x423F, 0xFFFF);
    L_CB31:
        SB(bp, 0x50, 0xFF);
        SB(bp, 0x54, 0);
        SB(bp, 0x51, 0);
        if (W(bp, 0x3C) != 0)
        {
            dx = G(0x4237);
            ax = 0xFFFF;
            bx = 0x4C0C;
            if ((dx & 0x08) != 0)
            {
                if ((dx & 1) == 0) ax = 0;
                if ((byte)ax == B(bp, 0x2E)) bx = 0x51A8;
            }
            SetEntityAnim(bp, bx);
            SW(bp, 0x3C, 0);
            return 0;
        }
        S(0x41D3, 0x8000);
        ax = (ushort)TileWallCollisionSync(bp);
        if (ax == 0) goto L_CB73;
        if (ax == 2) bx = 0x4C0C;
        else
        {
            if (W(bp, 0x4E) != 0 && CheckSliding(bp)) return 0;
            ax = 0;
            if (G(0x423F) == 0)
            {
                S(0x22C, 7);
                ax = U.Random_F56D_CF(false);
            }
            ax = (ushort)(ax + ax);
            Di = (ushort)(0xD66C + ax);
            bx = G(Di);
            S(0x423F, 0);
        }
        SetEntityAnim(bp, bx);
        return 0;
    L_CB73:
        SB(bp, 0x51, 0);
        SW(bp, 0x42, 2);
        return -1;
    }

    // ======================= FUNC_PlayerUpdate_BF4D (cs:BF4D-C198) =======================
    public void Update(ushort bp)
    {
        ushort ax = 0, bx, dx;

        S(0x2EA, W(bp, 0x0E));                                          // BF4D-BF51
        S(0x2EC, W(bp, 0x10));                                          // BF55-BF59
        SB(bp, 0x5D, 0xFF);                                             // BF5D-BF60
        if (W(bp, 0x46) != 0) SW(bp, 0x46, W(bp, 0x46) - 1);            // BF64-BF6E
        LookupTileFlags(bp, out ushort tcx, out ushort tdx);            // BF72 call 18FA
        S(0x4235, tcx);                                                 // BF75
        S(0x4237, tdx);                                                 // BF7A
        ReadPlayerInput();                                              // BF7F call 1C90
        HitScan(bp);                                                    // BF82 call CBD8
        S(0x41CD, G(0x423B));                                           // BF85-BF89
        S(0x2EA, W(bp, 0x0E));                                          // BF8D-BF91
        S(0x2EC, W(bp, 0x10));                                          // BF95-BF99
        ConveyorAccel(bp, G(0x4235), G(0x4237));                        // BF9D call CCC8
        if (Updraft(bp) == 0) goto L_C176;                              // BFA0-BFA3

        if (B(bp, 0x59) != 0)                                           // BFA7-BFAD
        {
            S(0x41C5, W(bp, 0x4A));                                     // BFAF-BFB5
            S(0x41C7, 0);                                               // BFB3, BFBA
            CheckCeilingOrLedge(bp);                                    // BFBF call C199
            goto L_C176;                                                // BFC2
        }
        S(0x422D, 0);                                                   // BFC5
        if (G(0x420B) != 0)                                             // BFE8-BFEE
        {
            FreeMove(bp);                                               // BFF0
            goto L_C176;                                                // BFF3
        }
        if (B(bp, 0x60) != 0)                                           // BFF6-BFFC
        {
            ax = RiseStep(bp);                                          // BFFE
            if (ax == 0) goto L_C096;                                   // C001
            goto L_C184;                                                // C005
        }
        if (FireShot(bp) == 0)                                          // C008-C00B
        {
            SB(bp, 0x50, 0);                                            // C00F-C011
            SB(bp, 0x58, 0xFF);                                         // C015-C016
            if (B(bp, 0x51) == 0 && B(bp, 0x53) == 0 && B(bp, 0x5F) == 0 && B(bp, 0x62) == 0 && W(bp, 0x3E) == 0)   // C01B-C037
            {
                bx = 0x51DC;                                            // C039
                if (B(bp, 0x5E) != 0) bx = 0x50D6;                      // C03C-C042
                SetEntityAnim(bp, bx);                                  // C045 call 7651
                SB(bp, 0x2F, 0xFF);                                     // C048-C04B
                if (W(bp, 0x3E) != 0)                                   // C04F-C054 (siempre falso)
                {
                    ax = JumpFallByTable(bp, G(0x41CD));                // C056
                    if (ax == 0) goto L_C176;
                    if ((short)ax < 0) goto L_C140;
                    goto L_C176;
                }
                if (B(bp, 0x5E) != 0) goto L_C176;                      // C066-C06C
                S(0x41C5, W(bp, 0x4A));                                 // C070-C076
                S(0x41C7, 0);                                           // C074, C07B
                ax = (ushort)CheckCeilingOrLedge(bp);                   // C080 call C199
                SW(bp, 0x44, ax);                                       // C083
                if (ax == 0) goto L_C140;                               // C087
                goto L_C176;                                            // C08B
            }
        }
        // C08E
        if (W(bp, 0x3E) != 0) goto L_C096;                              // C08E-C094
        goto L_C0A6;
    L_C096:
        ax = JumpFallByTable(bp, G(0x41CD));                            // C096 call CE67
        if (ax == 0) goto L_C176;                                       // C099-C09B
        if ((short)ax < 0) goto L_C140;                                 // C09F
        goto L_C179;                                                    // C0A3
    L_C0A6:
        if (B(bp, 0x5F) != 0)                                           // C0A6-C0AA
        {
            ushort g422B = G(0x422B);
            WalkSpeed8(bp, G(0x41CD), ref g422B);                       // C0AC call C9E7
            S(0x422B, g422B);
            if (WalkSpeed8Exit(bp, G(0x41CD)) == 0) goto L_C096;        // C0AF jz C096
            goto L_C176;                                                // C0B1
        }
        if (B(bp, 0x53) == 0) goto L_C0C0;                              // C0B4-C0B8
    L_C0BA:
        Fall(bp);                                                       // C0BA
        goto L_C176;                                                    // C0BD
    L_C0C0:
        if (B(bp, 0x5E) != 0)                                           // C0C0-C0C6
        {
            if (B(bp, 0x2F) != 0) goto L_C176;                          // C0C8-C0CC
            ax = ClimbStep(bp);                                         // C0D0
            if (ax == 0xFFFF) goto L_C096;                              // C0D3-C0D6
            if (ax == 0) goto L_C13B;                                   // C0D8-C0DA
            goto L_C179;                                                // C0DC
        }
        ax = (ushort)(G(0x41CD) | 0xC0);                                // C0DF-C0E3
        if ((byte)ax == 0xFD && W(bp, 0x4A) == 0)                       // C0E6-C0F0
        {
            ax = LookDownUp(bp, 0x5054, 1);                             // C0F2 call CA43
            if (ax != 0) goto L_C176;                                   // C0F5-C0F7
            goto L_C136;                                                // C0FB
        }
        if (G(0x4239) != 0)                                             // C0FD-C103
        {
            ax = (ushort)(G(0x41CD) | 0xC0);                            // C105-C109
            if ((byte)ax == 0xFE)                                       // C10C-C10E
            {
                if (TryJump(bp) == 0) goto L_C096;                      // C110-C113
                ax = LookDownUp(bp, 0x5070, 0xFFFF);                    // C115 call CA87
                if (ax != 0) goto L_C176;                               // C118-C11A
                goto L_C136;                                            // C11C
            }
        }
        if (TryJump(bp) == 0) goto L_C096;                              // C11E-C121
        if (WalkOnGround(bp) == 0)                                      // C125-C128 jns C167
        {
            if (B(bp, 0x5D) != 0 && LandOrSlide(bp) != 0)               // C167-C172
                goto L_C136;                                            // C174
            goto L_C176;
        }
        SW(bp, 0x4A, 0);                                                // C12A-C12C
        S(0x41CD, (ushort)(G(0x41CD) | 0x0C));                          // C130
    L_C136:
        bx = 0x4E3A;                                                    // C136
        goto L_C143;
    L_C13B:
        bx = 0x4E5A;                                                    // C13B
        goto L_C143;
    L_C140:
        bx = 0x4E5E;                                                    // C140
    L_C143:
        if (B(bp, 0x62) != 0)                                           // C143-C149
        {
            short v;
            bx = 0x4E22;                                                // C14B
            v = (short)W(bp, 0x4E);                                     // C14E
            v = (short)(v >> 1);                                        // C152
            v = (short)(v >> 1);                                        // C154
            if (v < 0) v = (short)-v;                                   // C156-C158
            SW(bp, 0x42, (ushort)v);                                    // C15A
        }
        SetEntityAnim7659(bp, bx);                                      // C15E call 7659
        EntityCE4D_Reset(bp);                                           // C161 call CE4D
        goto L_C0BA;                                                    // C164
    L_C176:
        U.EntityAdvanceAnim_72DD(new Entity(H, bp));                    // C176 call 72DD
        ax = W(bp, 0x28);                                               // residual de 72DD (72FC)
    L_C179:
        dx = 0;                                                         // C179
        if (B(bp, 0x2E) != (byte)dx) ax ^= 0x8000;                      // C17B-C181
    L_C184:
        S(0x4233, ax);                                                  // C184
        SW(bp, 0x0E, G(0x2EA));                                         // C188-C18C
        SW(bp, 0x10, G(0x2EC));                                         // C190-C194
    }
}
