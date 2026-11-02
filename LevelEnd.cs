namespace CoolSpotPort;

// Fin de nivel: 0685 -> 42DB (cs:42DB-4540) y auxiliares. Observed en bytes de zx.bum. Cada `call 4A67` del original (9EF9 + jmp 9F12) es un bucle bloqueante hasta
// [41D5]!=0; aqui es un estado (EndKind=3, Dying) con la fase en _endPhase; al terminar cada bucle StepDying llama a LevelEndLoopDone.
//   fase 0: 4694 (escena de salida de Spot) o 46C1 ("STORING CONTINUE", nivel de bonus ganado); sin escena si [41D9]>=0xB y [41E9]==0.
//   fase 1: 432D-43B8: Spot (handler 47C6, anim 7027) cuenta [41DB] ("UNUSED TIME BONUS"); solo si [41DB]!=0.
//   fase 2: 43EE-4407: cuenta [41F1] ("COOLNESS BONUS"). Si [4213]==0 termina (4A6D).
//   fase 3: 4415-449C: ultimo nivel: "CONGRATULATIONS" + fuegos artificiales, espera el boton de fuego (9757/9772).
//   fase 4: 449F-452F: las letras salen disparadas y desfilan los creditos (45AD). Termina con [4213]=0, [4215]=-1 (0688 -> 0674).
public sealed partial class GameState
{
    int _endPhase;
    public int EndPhase => _endPhase;
    bool _endBonusStored;          // fase 0 fue 46C1: tras el bucle, 4323 inc [4211]
    public bool PaletteDirty;      // D8C7 modifico la paleta [126]: Program regenera el Color[] (E7C3)

    ushort R(ushort a) => Updater.RdCs(a);

    // 2460: musica 0xD si [D8E]>=2 (2477). 246F: ademas [D90]!=0.
    void Music2460() { if ((short)R(0xD8E) >= 2) { SoundBank.PlayMusic(0x0D); Updater.WrCs(0x152, 1); } }
    void Music246F(byte al) { if (R(0xD90) != 0 && (short)R(0xD8E) >= 2) { SoundBank.PlayMusic(al); Updater.WrCs(0x152, 1); } }

    // 0685: call 42DB (42DB-4330).
    void LevelEnd_42DB()
    {
        EndKind = 3;
        Updater.WrCs(0x14C, 0);                                                 // 42DB (detiene el reloj de segundos)
        PaletteGradient.Apply_D8C7(Updater, Logic.Gfx.Rgb); PaletteDirty = true;   // 42E7 D8C7 + 42EF E7C3 (dx=[126])
        Trans.Arm_1FD2();                                                       // 42F2
        Music2460();                                                            // 42F5
        if (R(0x41D9) < 0xC) { Music2460(); SoundBank.Play(0x18); SoundBank.Play(0x11); }   // 42F8-430C
        _endBonusStored = false;
        if (R(0x41D9) < 0xB) { Scene_4694(); return; }                          // 4315 jb 432A
        if (R(0x41E9) != 0) { Scene_46C1(); return; }                           // 4319-4320
        Phase_432D();                                                           // 431E je 432D
    }

    // 20A1 + BE5E con handler propio (es:[di+6]); deja PlayerOff = [41DF].
    void NewPlayerEntity(ushort handler)
    {
        Heap.NUsed = 0; Heap.Wr16(0, 0x1000);                                   // 20A1
        PlayerOff = Updater.SpawnPlayer(R(0x41E3), R(0x41E5));                  // BE5E
        Heap.Wr16(PlayerOff + 6, handler);
    }

    // 4A67 = 9EF9 (cam 0, [DA8]=0x90, [DAA]=0x58) + jmp 9F12 (bucle bloqueante).
    void Enter4A67()
    {
        Updater.Cam744 = 0; Updater.Cam746 = 0;
        Updater.WrCs(0xDA8, 0x90); Updater.WrCs(0xDAA, 0x58);
        EnterDying();
    }

    // 4694-46C0.
    void Scene_4694()
    {
        _endPhase = 0;
        NewPlayerEntity(0x9FE2);                                                // 4694-469D
        Heap.SetAnimClear(PlayerOff, 0x6C92);                                   // 46A1-46A4
        Updater.G2EA = 0xC0; Updater.G2EC = 0x50;                               // 46A7-46AE
        Heap.Spawn9608(0x9FE2, 0x6F02, 0, Updater.G2EA, Updater.G2EC);          // 46B5-46BA (ax = 9FE2 de 469A, 761C lo conserva)
        Enter4A67();                                                            // 46BD
    }

    // 46C1-46F5.
    void Scene_46C1()
    {
        _endPhase = 0; _endBonusStored = true;
        NewPlayerEntity(0x46F6);                                                // 46C1-46CA
        Heap.SetAnimClear(PlayerOff, 0x7093);                                   // 46CE-46D1
        Updater.WrCs(0x41CD, 0x2F); Updater.Sparkles_4944(0x5B76);              // 46D4-46DE
        Updater.SpawnList(R(0x4211) == 5 ? (ushort)0x7C8E : (ushort)0x7C8C);    // 46E1-46EF (9972)
        Enter4A67();                                                            // 46F2
    }

    // 432D-43B8.
    void Phase_432D()
    {
        Trans.Arm_1FD2();                                                       // 432D
        NewPlayerEntity(0x47C6);                                                // 4330-4339
        Heap.SetAnimClear(PlayerOff, 0x7027);                                   // 433D-4340
        Updater.WrCs(0x41CD, 0xF); Updater.Sparkles_4944(0x5A82);               // 4343-434D
        Updater.WrCs(0x41CD, 0xF); ushort ax = Updater.Sparkles_4944(0x5AF0);   // 4350-435A
        Updater.G2EA = 0x40; Updater.G2EC = 0x30;                               // 4363-436A
        ushort di = Heap.AllocBlock(0x3A);                                      // 435D (20CE)
        Heap.InitDefaults(di, ax, Updater.G2EA, Updater.G2EC);                  // 4371 (220A)
        Heap.Wr16(di + 6, 0x48F4); Heap.SetAnimClear(di, 0x5B4C);               // 4374-437E (item de vida extra)
        di = Heap.AllocBlock(0x3A);                                             // 4381 (20CE)
        Heap.InitDefaults(di, ax, Updater.G2EA, Updater.G2EC);                  // 4387
        Heap.Wr16(di + 6, 0x48C5); Heap.SetAnimClear(di, 0x5A66);               // 438A-4394 (marcador sobre Spot)
        if (R(0x41DB) != 0)                                                     // 4397-439E
        {
            Updater.MarkSign(Updater.SpawnList(0x7C88), 6);                     // 43A0 ("UNUSED TIME BONUS"); WIDESCREEN (solo render): grupo 6 = cartel centrado en la ventana
            Heap.WrB(PlayerOff + 0x30, 0);                                      // 43A6-43AD
            Heap.WrB(PlayerOff + 0x31, 0x1E);                                   // 43B1-43B4 (es:[bp+31]; bp = [41DF] = 0: hypothesis)
            _endPhase = 1;
            Enter4A67();                                                        // 43B8
            return;
        }
        Phase_43EE();
    }

    // Recorre los bloques usados salvo el primero (jugador), como 43BF-43EC / 44A5-44F7.
    void ForEachBlockExceptFirst(Action<ushort> act)
    {
        ushort off = (ushort)(Heap.Rd16(0) & 0x7FF);
        int cx = Heap.NUsed - 1;
        while (cx > 0 && off < EntityHeap.Size)
        {
            ushort hdr = Heap.Rd16(off);
            if ((hdr & 0x8000) == 0) { if (hdr == 0) break; off = (ushort)(off + hdr); continue; }
            cx--; act(off); off = (ushort)(off + (hdr & 0x7FF));
        }
    }

    // 43EE-440A.
    void Phase_43EE()
    {
        Updater.MarkSign(Updater.SpawnList(0x7C8A), 7);                         // 43EE-43F1 ("COOLNESS BONUS"); WIDESCREEN (solo render): grupo 7 = cartel centrado en la ventana
        Heap.WrB(PlayerOff + 0x30, 0xFF);                                       // 43F4-43FC
        Heap.WrB(PlayerOff + 0x31, 0x1E);                                       // 4400-4403
        _endPhase = 2;
        Enter4A67();                                                            // 4407
    }

    // 4415-449C (solo [4213]!=0).
    void Phase_4415()
    {
        Trans.Arm_1FD2();                                                       // 4415
        ushort perfect = 0;
        if (R(0x4211) == 6 && R(0x41EB) == 6 && R(0x41D7) == 2) { perfect = 0xFFFF; Updater.WrCs(0x41DD, (ushort)(R(0x41DD) + 0xC350)); }   // 441A-4435
        Updater.WrCs(0x4213, perfect);                                          // 443C
        Music246F(0);                                                           // 4440-4443
        Updater.SpriteQueue.Clear(); Updater.SpriteQueueBack.Clear();           // 4446 (9A4E)
        NewPlayerEntity(0x4541);                                                // 4449-4452
        Heap.SetAnimClear(PlayerOff, 0x715F);                                   // 4456-4459
        Updater.WrCs(0x41CD, 7); Updater.Sparkles_4944(0x5B4C);                 // 445C-4466
        Updater.WrCs(0x41CD, 7); Updater.Sparkles_4944(0x5AF0);                 // 4469-4473
        Updater.WrCs(0x41CD, 7); ushort ax = Updater.Sparkles_4944(0x5A82);     // 4476-4480
        ushort di = Heap.AllocBlock(0x3A);                                      // 4483 (20CE)
        Heap.InitDefaults(di, ax, Updater.G2EA, Updater.G2EC);                  // 4489 (220A)
        Heap.Wr16(di + 6, 0x457B);                                              // 448C-448F (lanzador de fuegos artificiales)
        Updater.MarkSign(Updater.SpawnList(0x7C92), 3);                         // 4493-4496 ("CONGRATULATIONS"); WIDESCREEN (solo render): grupo 3 = cartel centrado en la ventana
        di = Heap.AllocBlock(0x3A);                                             // 9757 (20CE)
        Heap.InitDefaults(di, ax, Updater.G2EA, Updater.G2EC);                  // 975D (220A)
        Heap.Wr16(di + 6, 0x9772);                                              // 9760-9763 (espera el boton de fuego)
        Updater.WrCs(0x41D5, 0); Updater.WrCsB(0x21C, 0);                       // 9767-976D
        _endPhase = 3;
        Enter4A67();                                                            // 449C
    }

    // 449F-452F.
    void Phase_449F()
    {
        ForEachBlockExceptFirst(off =>                                          // 449F-44F7
        {
            if (Heap.Rd16(off + 6) != 0x99E7) return;
            Heap.Wr16(off + 6, 0x4A07);
            ushort vx, vy;
            do { Updater.WrCs(0x22C, 9); vx = (ushort)(Updater.Random_F56D_CF(false) - 4); } while (vx == 0);   // 44D1-44DE
            Heap.Wr16(off + 0x12, vx);
            do { Updater.WrCs(0x22C, 9); vy = (ushort)(Updater.Random_F56D_CF((ushort)(vx + 4) < 4) - 4); } while (vy == 0);   // 44E4-44F1
            Heap.Wr16(off + 0x14, vy);
        });
        Heap.SetAnimClear(PlayerOff, 0x7241);                                   // 44F9-4501
        ushort di = Heap.AllocBlock(0x3E);                                      // 4504 (20CE)
        Updater.WrCs(0x2EA, 0x114); Updater.WrCs(0x2EC, 0x42);                  // 450A-4511
        Heap.InitDefaults(di, 0, Updater.G2EA, Updater.G2EC);                   // 4518 (220A; ax: hypothesis 0)
        Heap.Wr16(di + 6, 0x45AD);                                              // 451B-451E
        Updater.MarkSign(new[] { new Entity(Heap, di) }, 4);                    // WIDESCREEN (solo render): grupo 4 = letras de los creditos, centradas en la ventana (no afecta a la logica)
        Heap.Wr16(di + 0x3A, 0xA092); Heap.Wr16(di + 0x3C, 0);                  // 4522-452B (cadena inicial, indice de la tabla 4630)
        _endPhase = 4;
        Enter4A67();                                                            // 452F
    }

    // Final de un bucle 9F12 de la pantalla de fin de nivel ([41D5]!=0).
    void LevelEndLoopDone()
    {
        Dying = false; HidePlayer = false;
        switch (_endPhase)
        {
            case 0:
                if (_endBonusStored) Updater.WrCs(0x4211, (ushort)(R(0x4211) + 1));   // 4323 (tras 46C1)
                Phase_432D(); break;
            case 1:
                ForEachBlockExceptFirst(off => { if (Heap.Rd16(off + 6) == 0x99E7) Heap.Wr16(off + 0x24, 0); });   // 43BF-43EC: las letras desaparecen
                Phase_43EE(); break;
            case 2:
                if (R(0x4213) == 0) { FinishLevelEnd(); break; }                // 440C-4411 je 4540
                Phase_4415(); break;
            case 3: Phase_449F(); break;
            default:
                Updater.WrCs(0x4213, 0); Updater.WrCs(0x4215, 0xFFFF);          // 4532-4539
                FinishLevelEnd(); break;
        }
    }

    // 4540 ret -> 0688: [4215]!=0 -> 0674 (fundido y menu); si no 4A6D (siguiente nivel) -> 0693.
    void FinishLevelEnd()
    {
        EndKind = 0; Dying = false; HidePlayer = false;
        if (R(0x4215) != 0) { GameOver = true; FadeOut = true; return; }        // 0688-068E
        int next;
        if (R(0x420D) == 0) { next = R(0x4209); Updater.WrCs(0x420F, 0); }     // 4A6D-4A84
        else { next = R(0x41EB) + 0xB; Updater.WrCs(0x420D, 0); Updater.WrCs(0x420F, 0xFFFF); }   // 4A85-4A9B (nivel de bonus)
        Updater.WrCs(0x4229, 0);                                                // 0693
        NextLevel = next;
    }
}
