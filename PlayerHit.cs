namespace CoolSpotPort;

// FUNC_PlayerObjectHitScan_CBD8 (cs:CBD8-CC54) y destinos del "call bx" (FUNC_PlayerHitHandlerDispatch, decompiladofinal.c).
// Portados: 2268, 9620, 9649/B229, 93AB, 932F, A764, A933, B1FA, B66E, BCB0, BD2B (+ auxiliares 9372, 91F8, 98E1).
// 92E8 (PickupScore100 + AddScore_9418 + SpawnEntityList) portado. STUB: cualquier es:[di+8] no catalogado; sonido sin audio.
public sealed partial class PlayerLogic
{
    static short BoxOverlap(short objX, short objY, short offX, short offY, short w, short h,
                            short refX0, short refY0, short refX1, short refY1)
    {
        short ax = (short)(objX + offX);
        if (ax >= refX1) return -1;
        ax = (short)(ax + w);
        if (ax < refX0) return -1;
        ax = (short)(objY + offY);
        if (ax >= refY1) return -1;
        ax = (short)(ax + h);
        if (ax < refY0) return -1;
        return 0;
    }

    void HitScan(ushort bp)
    {
        ushort di, cx, ax;
        S(0x2EA, W(bp, 0x0E));
        S(0x2EC, W(bp, 0x10));
        S(0x2EA, (ushort)(G(0x2EA) + W(bp, 0x16)));
        S(0x2EC, (ushort)(G(0x2EC) + W(bp, 0x18)));
        S(0x41C5, (ushort)(G(0x2EA) + W(bp, 0x1A)));
        S(0x41C7, (ushort)(G(0x2EC) + W(bp, 0x1C)));
        di = 0;
        cx = (ushort)(G(0x758) - 1);
        int guard = 0;
        for (;;)
        {
            ax = (ushort)(H.Rd16(di) & 0x7FF);
            for (;;)
            {
                di = (ushort)(di + ax);
                if (cx == 0) return;
                ax = H.Rd16(di);
                if ((short)ax < 0) break;
                if (++guard > 1000000) { Stubs.Add("heap-scan-loop"); return; }
            }
            cx = (ushort)(cx - 1);
            if ((H.Rd16(di + 0x0C) & 0x4000) == 0) continue;
            if (H.Rd16(di + 0x1E) == 0) continue;
            if (BoxOverlap((short)H.Rd16(di + 0x0E), (short)H.Rd16(di + 0x10), (short)H.Rd16(di + 0x16), (short)H.Rd16(di + 0x18),
                           (short)H.Rd16(di + 0x1A), (short)H.Rd16(di + 0x1C),
                           (short)G(0x2EA), (short)G(0x2EC), (short)G(0x41C5), (short)G(0x41C7)) != 0) continue;
            HitDispatch(bp, di, H.Rd16(di + 0x08));
        }
    }

    public void HitHookForTest(ushort bp, ushort di, ushort addr) => HitDispatch(bp, di, addr);

    void HitDispatch(ushort bp, ushort di, ushort addr)
    {
        switch (addr)
        {
            case 0x2268: break;
            case 0x9620: HazardContact(bp, di); break;
            case 0x9649: case 0xB229: PlayerTakeDamage(bp); break;
            case 0x93AB: PickupLifeUp(di); break;
            case 0x93BB: PickupLifeUp(di, true); break;        // 93BB (entra a mitad de 93AB: [41FB] = 7 sin el add 2; tipos 160..164)
            case 0x932F:
                S(0x41F9, (ushort)(G(0x41F9) + 1));
                S(0x762, (ushort)(G(0x762) | 0x40));
                PlaySound(0x1C);
                HitFinish(di, 0x5CA2, 0x77C8);
                break;
            case 0xA764: PickupCollectible(di); break;
            case 0xA933: PickupMarker(di); break;
            case 0xB1FA: LaunchTrigger(bp, di); break;
            case 0xB66E: ContactDamageBurst(bp, di, true); break;
            case 0xBCB0: ContactDamageBurst(bp, di, false); break;
            case 0xBD2B: PickupBurst(di); break;
            case 0x92E8: PickupScore100(di); break;
            case 0x92C7: PickupScore100(di, 0x5BF2, 0x77EA, 0x7F); break;   // 92C7 (observed 92C7-92D0): bx=5BF2, dx=77EA, cx=7F
            case 0x92D2: PickupScore100(di, 0x5BF8, 0x7804, 0x8E); break;   // 92D2: bx=5BF8, dx=7804, cx=8E
            case 0x92DD: PickupScore100(di, 0x5BFE, 0x77D0, 0x8A); break;   // 92DD: bx=5BFE, dx=77D0, cx=8A
            case 0x935B: PickupScore7(di); break;
            case 0x934E: PickupScore100B(di); break;
            default: Stubs.Add($"hit:{addr:X4} no catalogado"); break;
        }
    }

    void HitFinish(ushort di, ushort bx, ushort dx)                      // 9372
    {
        H.SetAnimClear(di, bx);
        SB(di, 0x2E, 0);
        H.SetField34(di, dx);
        ushort slot = W(di, 4);
        if (slot != 0)
        {
            W16(Seg714, slot + 2, 0);
            Seg714[(ushort)(slot + 1)] = 0;
            SW(di, 4, 0);
        }
        SW(di, 6, 0x950C);
        SW(di, 0x0C, 0);
    }

    void HazardContact(ushort bp, ushort di)                              // 9620
    {
        if ((W(di, 0x0C) & 0x800) != 0)
        {
            SW(di, 0x0C, 0);
            PlaySound(6);
            SW(di, 6, 0x950C);
            H.SetAnimClear(di, 0x5D42);
            H.SetField34(di, 0);
        }
        PlayerTakeDamage(bp);
    }

    // Prueba sintetica 9620 (bytes cs:9620 = file 9820: 26 8b 45 0c 25 00 08 74 1e ...; observed): --test-hit9620 zx.bum.
    // Con +0C&0800: +0C=0, sonido 6, +6=950C, anim 5D42, +34=0, y cae a 9649. Sin el bit: solo 9649 (+0C intacto).
    public void SelfTestHit9620(ushort bp)
    {
        void Run(string n, ushort c)
        {
            ushort t = H.AllocBlock(0x3A); H.InitDefaults(t, 0, 100, 100);
            SW(t, 0x08, 0x9620); SW(t, 0x0C, c);
            SW(bp, 0x46, 0); S(0x420B, 0); S(0x41FB, 3);
            ushort l0 = G(0x41FB);
            HitDispatch(bp, t, 0x9620);
            Console.WriteLine($"{n}: +0C={W(t, 0x0C):X4} +6={W(t, 6):X4} +46={W(bp, 0x46):X2} dVidas={(short)(G(0x41FB) - l0)}");
        }
        Run("con 0800", 0x4800);   // esperado: +0C=0000 +6=950C +46=28 dVidas=-1
        Run("sin 0800", 0x4000);   // esperado: +0C=4000 +6 sin cambio +46=28 dVidas=-1
    }

    // 92E8 (file 94E8; observed): bb 04 5c ba 1e 78 b9 8b 00 56 1e 2e a1 14 07 8e d8 26 8b 75 04 03 c9 89 4c 02 1f 5e
    //   b9 64 00 b8 01 00 e8 0b 01 (call 9418) e8 0c e3 (call 761C) 33 c0 26 88 45 2e 8b da e8 .. (767E) b8 0c 95 26 89 45 06 33 c0 26 89 45 0c b8 1b 00 e8 .. (sonido 1B) c3.
    // seg714[es:[di+4]+2] = 0x116 SIN comprobar slot!=0 (igual que el original).
    void PickupScore100(ushort di, ushort bx = 0x5C04, ushort dx = 0x781E, ushort cx = 0x8B)   // 92E8 (defecto) / 92C7 / 92D2 / 92DD -> 92F1
    {
        ushort slot = W(di, 4);
        W16(Seg714, slot + 2, (ushort)(cx * 2));
        AddScore(1, 100);
        H.SetAnimClear(di, bx);
        SB(di, 0x2E, 0);
        H.SetField34(di, dx);
        SW(di, 6, 0x950C);
        SW(di, 0x0C, 0);
        PlaySound(0x1B);
    }

    // FUNC_AddScore_9418 (cs:9418-94FA; observed). ax = incremento de [41F1], cx = puntos a [41DD]. Tablas cs:940C {4B,55,63 | 1E,3C,5A}, cs:94FB (16 bytes).
    // Dificultad [41D7] se toma de U.Difficulty41D7 (fuente de verdad del port). Listas de SpawnEntityList: punteros cs:[7C56]/[7C5A]/[7C58].
    void AddScore(ushort ax, ushort cx)
    {
        S(0x762, (ushort)(G(0x762) | 0x20));
        S(0x41DD, (ushort)(G(0x41DD) + cx));
        ushort dx = G(0x41F1);
        S(0x41F1, (ushort)(dx + ax));
        if (G(0x41F1) == 0x64)
        {
            U.SpawnList(0x7C56);
            S(0x41DD, (ushort)(G(0x41DD) + 0x2710));
            PlaySound(0x27);
        }
        if (G(0x41D9) < 0x0B)
        {
            ushort bx = (ushort)(U.Difficulty41D7 * 2);
            ushort t = G((ushort)(0x940C + bx));
            if (!(G(0x41F1) < t) && !(dx >= t) && G(0x41EB) < 6)
            {
                S(0x420D, 0xFFFF);
                U.MarkSign(U.SpawnList(0x7C5A), 1);   // WIDESCREEN (solo render): centra el mensaje en la ventana
                PlaySound(0x28);
            }
            // El original usa la tabla cs:9412 (30/60/90 por dificultad); el umbral de la jaula viene de Config.cfg (SpotPorcent, defecto 70).
            t = (ushort)GameConfig.Current.SpotPorcent;
            if (!(G(0x41F1) < t) && !(dx >= t))
            {
                S(0x41E1, 0xFFFF);
                U.MarkSign(U.SpawnList(0x7C58), 2);   // WIDESCREEN (solo render): centra el mensaje en la ventana
                PlaySound(0x29);
            }
        }
        ushort c = G(0x41F3);
        if ((ushort)(G(0x41E7) - G(0x41F5)) >= 0x53) c = 0xFFFF;
        S(0x41F5, G(0x41E7));
        c = (ushort)(c + 1);
        S(0x41F3, c);
        if (c >= 0x0F) { S(0x41F3, 0); PlaySound(0x0F); }
        else PlaySound((ushort)(U.RdCsB((ushort)(0x94FB + c)) + 1));
    }

    // 935B (file 955B; observed): bb a2 5c ba c8 77 b9 fa 00 b8 07 00 50 b8 1a 00 e8 .. (snd 1A) 58 e8 a6 00 (9418) -> cae a 9372.
    // AddScore(ax=7, cx=0xFA) y HitFinish(5CA2, 77C8). Tipo 280 (alta A31A -> A337, bx=5A3C).
    void PickupScore7(ushort di)
    {
        PlaySound(0x1A);
        AddScore(7, 0xFA);
        HitFinish(di, 0x5CA2, 0x77C8);
    }

    // 934E (file 954E; observed): bb 6c 5c 33 d2 b9 64 00 b8 01 00 eb 14 (jmp 936F). AddScore(1,100) y HitFinish(5C6C, 0). Tipos 6 (A312).
    void PickupScore100B(ushort di)
    {
        AddScore(1, 100);
        HitFinish(di, 0x5C6C, 0);
    }

    // Prueba sintetica 935B/934E (--test-pending-types tambien la ejecuta).
    public int SelfTestHit935B_934E(ushort bp)
    {
        int fails = 0;
        void Chk(bool ok, string w) { if (!ok) fails++; Console.WriteLine((ok ? "OK    " : "FALLO ") + w); }
        foreach (var (addr, dsc, inc, anim, f34) in new[] { ((ushort)0x935B, 0xFA, 7, 0x5CA2, 0x77C8), ((ushort)0x934E, 0x64, 1, 0x5C6C, 0) })
        {
            ushort t = H.AllocBlock(0x3A); H.InitDefaults(t, 0, 100, 100);
            SW(t, 0x08, addr); SW(t, 0x0C, 0x4000);
            S(0x41DD, 0); S(0x41F1, 0x10); U.Difficulty41D7 = 1;
            HitDispatch(bp, t, addr);
            Chk(G(0x41DD) == dsc && G(0x41F1) == 0x10 + inc, $"{addr:X4}: puntos +{dsc:X} y [41F1]+{inc}");
            Chk(W(t, 6) == 0x950C && W(t, 0x0C) == 0 && W(t, 0x34) == f34, $"{addr:X4}: +6=950C +0C=0 +34={f34:X4}");
            Chk(!Stubs.Contains($"hit:{addr:X4} no catalogado"), $"{addr:X4}: catalogado");
        }
        return fails;
    }

    // Prueba sintetica 92E8: --test-score92e8 zx.bum. Esperado (a mano desde los bytes): dos golpes con [41F1]=0x62:
    // 1o: [41F1]=0x63 puntos +100, +6=950C +0C=0 anim 5C04 +34=781E, seg714[slot+2]=0x116; 2o: [41F1]=0x64 -> SpawnEntityList(7C56) y puntos +100+0x2710.
    public void SelfTestScore92E8(ushort bp)
    {
        ushort t = H.AllocBlock(0x3A); H.InitDefaults(t, 0, 100, 100);
        SW(t, 0x08, 0x92E8); SW(t, 0x0C, 0x4000); SW(t, 4, 0x40);
        S(0x41DD, 0); S(0x41F1, 0x62); S(0x41F3, 0); S(0x41D9, 0x20); U.Difficulty41D7 = 1;
        ushort n0 = H.NUsed;
        HitDispatch(bp, t, 0x92E8);
        Console.WriteLine($"1: 41DD={G(0x41DD):X4} 41F1={G(0x41F1):X2} 41F3={G(0x41F3)} +6={W(t, 6):X4} +0C={W(t, 0x0C):X4} +34={W(t, 0x34):X4} s714[42]={R16(Seg714, 0x42):X4} nUsed+={H.NUsed - n0}");
        S(0x41F1, 0x63); n0 = H.NUsed;
        HitDispatch(bp, t, 0x92E8);
        Console.WriteLine($"2: 41DD={G(0x41DD):X4} 41F1={G(0x41F1):X2} nUsed+={H.NUsed - n0}");
        Console.WriteLine($"stubs: {string.Join(",", Stubs)}");
    }

    void PickupLifeUp(ushort di, bool full = false)                       // 93AB / 93BB (full: [41FB] = 7)
    {
        if (full) S(0x41FB, 7);                                           // 93BB-93BE
        else { S(0x41FB, (ushort)(G(0x41FB) + 2)); if (G(0x41FB) >= 7) S(0x41FB, 7); }   // 93AB-93BE
        S(0x41DD, (ushort)(G(0x41DD) + 0xFA));
        H.SetAnimClear(di, 0x5CA2);
        SB(di, 0x2E, 0);
        H.SetField34(di, 0x77C8);
        PlaySound(0x20);
        ushort slot = W(di, 4);
        if (slot != 0)
        {
            W16(Seg714, slot + 2, 0);
            Seg714[(ushort)(slot + 1)] = 0;
            SW(di, 4, 0);
        }
        SW(di, 6, 0x950C);
        SW(di, 0x0C, 0);
    }

    void PickupCollectible(ushort di)                                     // A764 (int 0x88 de 246F: sin audio)
    {
        ushort idx = (ushort)(G(0x41D9) * 2);
        ushort ax = (ushort)(G(0x41DB) + G((ushort)(0x4275 + idx)));
        if (ax >= 0x258) ax = 0x257;
        S(0x41DB, ax);
        S(0x0DA0, 0);
        if (G(0xD90) != 0 && (short)G(0xD8E) >= 2) { SoundBank.PlayMusic((byte)G((ushort)(0xA02C + idx))); S(0x152, 1); }   // 246F: INT 88h BX=1, AL=cs:[A02C+2*[41D9]] (A01C)
        PlaySound(9);
        S(0x41DD, (ushort)(G(0x41DD) + 0xFA));
        HitFinish(di, 0x5CA2, 0x77C8);
    }

    void PickupMarker(ushort di)                                          // A933
    {
        S(0x41E3, W(di, 0x0E));
        S(0x41E5, (ushort)(W(di, 0x10) - 0x1B));
        H.SetField34(di, 0x7838);
        W16(Seg714, W(di, 4) + 2, 0x11A);
        PlaySound(0x1D);
        SW(di, 0x0C, 0);
    }

    void LaunchTrigger(ushort bp, ushort di)                              // B1FA
    {
        H.SetAnimClear(di, 0x61C0);
        SW(di, 8, 0xB229);
        if (G(0x2EA) < W(di, 0x0E)) return;
        SW(bp, 0x3C, 0);
        SW(bp, 0x4E, 0xFFD0);
        StartJumpCur(bp);
        SW(bp, 0x3E, 0x9A);
    }

    void SpawnShard(ushort di, ushort ax, ushort bx)                      // 91F8
    {
        ushort n = H.AllocBlock(0x3E);
        H.InitDefaults(n, ax, G(0x2EA), G(0x2EC));
        SW(n, 6, 0x9246);
        SW(n, 0x0E, W(di, 0x0E));
        SW(n, 0x10, W(di, 0x10));
        S(0x22C, 0x10);
        ushort r1 = U.Random_F56D_CF(false);
        SW(n, 0x3A, r1 - 8);
        S(0x22C, 0x0C);
        ushort r2 = U.Random_F56D_CF(r1 < 8);
        SW(n, 0x3C, r2 - 0x10);
        H.SetAnimClear(n, bx);
    }

    void FreeSlot(ushort di)                                              // 98E1
    {
        ushort slot = W(di, 4);
        if (slot != 0) W16(Seg714, slot + 2, 0);
        H.Free(di);
    }

    void ContactDamageBurst(ushort bp, ushort di, bool b66E)              // B66E / BCB0
    {
        ushort ax = PlayerTakeDamage(bp);
        for (int i = 0; i < 5; i++) SpawnShard(di, ax, 0x5D28);
        if (b66E)
        {
            PlaySound(0x2A);
            S(0x2EA, W(di, 0x0E));
            S(0x2EC, W(di, 0x10));
            FreeSlot(di);
            H.Spawn9608(0, 0x5D42, 0, G(0x2EA), G(0x2EC));
        }
        else
        {
            FreeSlot(di);
            H.Spawn9608(0, 0x5D42, 0, G(0x2EA), G(0x2EC));
            PlaySound(0x11);
        }
    }

    void PickupBurst(ushort di)                                           // BD2B
    {
        S(0x41E9, 0xFFFF);
        S(0x41DD, (ushort)(G(0x41DD) + 0x4E2));
        S(0x41EB, (ushort)(G(0x41EB) + 1));
        for (int i = 0; i < 6; i++) SpawnShard(di, 0, 0x5CA2);
        FreeSlot(di);
        PlaySound(0x2B);
    }
}
