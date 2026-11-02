namespace CoolSpotPort;

// Handlers y utilidades de la pantalla de fin de nivel 42DB (cs:4541-4A66, 46F6, 9772). Observed en bytes de zx.bum (cs = archivo - 0x200);
// ver docs/13 (seccion fin de nivel) y GameState (LevelEnd.cs).
public sealed partial class EntityUpdater
{
    // 9AC4-9AF9: encola en la lista 71E (se dibuja primero) con ax tal cual (sin volteo); (x,y+1) = ([2EA],[2EC]+1).
    void Queue9AC4(ushort ax) => SpriteQueueBack.Add(new QueuedSprite(ax, Pal720[ax & 0x7FF], G2EA, (ushort)(G2EC + 1), CurEnt));

    // 4944-49A0: [41CD]+1 destellos (entidad 0x3E, handler 49A1): pos aleatoria (rand 0x200, rand 0xA0), velocidades +3A/+3C = rand(9)-4 distintas de 0. bx = anim.
    // Devuelve el ultimo ax (vy) como queda en el original (se pasa luego a 220A, solo +2). CF de F56D: reconstruido (hypothesis).
    public ushort Sparkles_4944(ushort bx)
    {
        ushort ax = 0;
        for (;;)
        {
            ushort di = Heap.AllocBlock(0x3E);                          // 4944-4947 (20CE)
            G22C = 0x200; G2EA = Random_F56D_CF(false);                 // 494A-4954
            G22C = 0xA0; G2EC = Random_F56D_CF(false);                  // 4958-4962
            Heap.InitDefaults(di, G2EC, G2EA, G2EC);                    // 4966 (220A, ax = y)
            Heap.Wr16(di + 6, 0x49A1);                                  // 4969-496C
            bool cf = false;
            do { G22C = 9; ushort r = Random_F56D_CF(cf); ax = (ushort)(r - 4); cf = ax != 0 && r < 4; } while (ax == 0);   // 4970-497D
            Heap.Wr16(di + 0x3A, ax);                                   // 497F
            do { G22C = 9; ushort r = Random_F56D_CF(cf); ax = (ushort)(r - 4); cf = ax != 0 && r < 4; } while (ax == 0);   // 4983-4990
            Heap.Wr16(di + 0x3C, ax);                                   // 4992
            Heap.SetAnimClear(di, bx);                                  // 4996 (761C)
            ushort c = (ushort)(RdCs(0x41CD) - 1); WrCs(0x41CD, c);     // 4999
            if ((short)c < 0) break;                                    // 499E jns 4944
        }
        return ax;
    }

    // 47C6-48C4: handler del jugador (BE5E) durante el recuento de bonus. +30==0: tiempo [41DB] (20 pts por paso, resta 2 s); +30!=0: spots [41F1] (10 pts, resta 1).
    // Spot sube [41CD] pixeles cuando ([di]&mask)&[41C7]==0; al agotarse el contador, cuenta atras de la palabra +31 (0x1E pasos; SFX 1 en 0x19) y [41D5]=-1.
    void TimeBonus_47C6(Entity e)
    {
        G2EA = e.X; G2EC = e.Y;                                         // 47C6-47D2
        EntityAdvanceAnim_72DD(e); EntityPathMove_7512(e);              // 47D6, 47D9
        ushort di = 0x41DB, c9 = 2, cb = 0xFFFE, cd = 1;                // 47DC-47FB
        G41C5 = 0x14; G41C7 = 3;
        if (e.B(0x30) != 0)                                             // 4804-4808
        {
            di = 0x41F1; WrCs(0x762, (ushort)(RdCs(0x762) | 0x20));     // 480A-480D
            G41C5 = 0x0A; G41C7 = 1; c9 = 1; cb = 0xFFFF; cd = 3;      // 4813-482F
        }
        ushort v = RdCs(di);
        ushort ax = (ushort)(v & cb);                                   // 4836-4839
        bool next = false;
        if (ax != 0)                                                    // 483E
        {
            if ((ax & G41C7) == 0) G2EC = (ushort)(G2EC - cd);          // 4840-484C
            WrCs(0x41DD, (ushort)(RdCs(0x41DD) + G41C5));               // 4851-4856 (puntos pendientes)
            if ((RdCs(0x41E7) & 1) != 0) SoundBank.Play(3);             // 485B-4867
            v = (ushort)((v - c9) & cb); WrCs(di, v);                   // 486E-4879
            next = v != 0;                                              // 487C jne 48A1
        }
        if (!next)
        {
            ushort cnt = e.W(0x31);                                     // 487E (palabra +31/+32)
            if (cnt == 0) WrCs(0x41D5, 0xFFFF);                         // 489A
            else
            {
                if (cnt == 0x19) SoundBank.Play(1);                     // 4886-488E
                e.SetW(0x31, (ushort)(cnt - 1));                        // 4891-4896
            }
        }
        e.X = G2EA; e.Y = G2EC;                                         // 48A1-48B0
        ushort f = e.Frame28; if (e.Flip != 0) f |= 0x8000;            // 48B1-48BF
        WrCs(0x4233, f);                                                // 48C0
    }

    // 48C5-48F3: marcador sobre el jugador: x = jugador+0E, y = jugador+10-0x31.
    void FollowPlayerIcon_48C5(Entity e)
    {
        ushort pl = PlayerOff ?? 0;
        G2EA = Heap.Rd16(pl + 0x0E); G2EC = (ushort)(Heap.Rd16(pl + 0x10) - 0x31);   // 48C5-48D9
        EntityAdvanceAnim_72DD(e);                                      // 48DD
        QueueSprite_9A7F(e.Frame28);                                    // 48E0
        e.X = G2EA; e.Y = G2EC;                                         // 48E3-48F2
    }

    // 48F4-493C: item de vida extra (anim 5B4C en (0x40,0x30)). Mientras su y < y del jugador: 72DD + 9A7F. Si no: 5 esquirlas (91F8, bx=5CA2), SFX 0x1C, [41F9]++, [762]|=0x40 y se libera.
    void ExtraLifeItem_48F4(Entity e)
    {
        G2EA = e.X; G2EC = e.Y;                                         // 48F4-4900
        ushort pl = PlayerOff ?? 0;
        ushort py = Heap.Rd16(pl + 0x10);                               // 4904-4909
        if (G2EC < py)                                                  // 490D jb 493D
        {
            EntityAdvanceAnim_72DD(e); QueueSprite_9A7F(e.Frame28);     // 493D-4940
            return;
        }
        for (int i = 0; i < 5; i++) SpawnShard_91F8(e.Off, py, 0x5CA2); // 4914-4925 (ax = y del jugador)
        SoundBank.Play(0x1C);                                           // 4928-492B
        WrCs(0x41F9, (ushort)(RdCs(0x41F9) + 1));                       // 492E (vidas)
        WrCs(0x762, (ushort)(RdCs(0x762) | 0x40));                      // 4933
        EntityFree_213F(e);                                             // 4939 (213F)
    }

    // 49A1-4A06: destello. pos += (+3A,+3C) con &0x1FF/&0xFF; 72DD, 7512; dibujo en la lista 71E con (x+[744]-0x10, y+[746]-0x30).
    void Sparkle_49A1(Entity e)
    {
        G2EA = (ushort)((e.X + e.W(0x3A)) & 0x1FF); G2EC = (ushort)((e.Y + e.W(0x3C)) & 0xFF);   // 49A1-49CA
        EntityAdvanceAnim_72DD(e); EntityPathMove_7512(e);              // 49D1, 49D4
        e.X = G2EA; e.Y = G2EC;                                         // 49D7-49E6
        G2EA = (ushort)(G2EA + Cam744 - 0x10); G2EC = (ushort)(G2EC + Cam746 - 0x30);   // 49E7-49FA
        Queue9AC4(e.Frame28);                                           // 49FF-4A03
    }

    // 4A07-4A66: letra que sale disparada (velocidad +12/+14): pos += vel con &0x1FF/&0xFF; 72DD, 7512; dibujo 9A7F en (x+[744], y+[746]).
    void LetterScatter_4A07(Entity e)
    {
        G2EA = (ushort)((e.X + e.W(0x12)) & 0x1FF); G2EC = (ushort)((e.Y + e.W(0x14)) & 0xFF);   // 4A07-4A30
        EntityAdvanceAnim_72DD(e); EntityPathMove_7512(e);              // 4A37, 4A3A
        e.X = G2EA; e.Y = G2EC;                                         // 4A3D-4A4C
        G2EA = (ushort)(G2EA + Cam744); G2EC = (ushort)(G2EC + Cam746); // 4A4D-4A5A
        QueueSprite_9A7F(e.Frame28);                                    // 4A5F-4A63
    }

    // 457B-45AC: cada paso ([41E7]&0 == 0 siempre) crea una explosion 9608(bx=5D6E, dx=77C0) en x=rand(0x120)+0x10, y=rand(0xA0).
    void FireworkSpawner_457B(Entity e)
    {
        G22C = 0x120; G2EA = (ushort)(Random_F56D_CF(false) + 0x10);    // 4584-4591
        G22C = 0xA0; G2EC = Random_F56D_CF(false);                      // 4595-459F
        Heap.Spawn9608(G2EC, 0x5D6E, 0x77C0, G2EA, G2EC);               // 45A3-45A9 (ax = y)
    }

    // 45AD-462F: texto de creditos. Tabla cs:4630 (49 deltas + 0x8000) indexada por +3C; cadena en cs apuntada por +3A (guardadas invertidas, se dibujan de derecha a izquierda desde x=+0E).
    public int CreditsX, CreditsLen;   // WIDESCREEN (solo render): x inicial (+0E) y n.o de caracteres (con espacios) de la linea de creditos actual
    void CreditsText_45AD(Entity e)
    {
        G2EA = e.X; G2EC = e.Y;                                         // 45AD-45BC
        ushort bx = e.W(0x3A);
        ushort cx = RdCs((ushort)(0x4630 + 2 * e.W(0x3C)));             // 45C1-45CC
        WrCs(0x41CD, cx);                                               // 45CF
        if (cx == 0x8000)                                               // 45D4
        {
            while (RdCsB(bx++) != 0) { }                                // 45DA-45E0
            if (RdCsB(bx) == 0) { WrCs(0x41D5, 0xFFFF); bx = e.W(0x3A); }   // 45E4-45F0 (lista agotada)
            e.SetW(0x3A, bx); e.SetW(0x3C, 0xFFFF); WrCs(0x41CD, 0);   // 45F4-45FF
        }
        e.SetW(0x3C, (ushort)(e.W(0x3C) + 1));                          // 4606-460C
        CreditsX = e.X; CreditsLen = 0; for (ushort p = bx; RdCsB(p) != 0; p++) CreditsLen++;   // WIDESCREEN (solo render): ancla y n.o de caracteres de la linea, para centrar el texto
        for (;;)                                                        // 460D-462F
        {
            G2EA = (ushort)(G2EA + RdCs(0x41CD));
            byte ch = RdCsB(bx++);
            if (ch == 0) return;
            if (ch == 0x20) continue;
            QueueSprite_9A7F((ushort)((sbyte)(ch - 0x41) + 0x0B));      // 4624-462A (sub al,41h; cbw; add ax,0Bh)
        }
    }

    // 46F6-4795: pantalla "STORING CONTINUE": fila de [4211] iconos (sprite 0x233+k en x=0x40+32k, y+4) y el Spot que llega y deja el siguiente.
    void ContinueStored_46F6(Entity e)
    {
        G2EA = e.X; G2EC = e.Y;                                         // 46F6-4702
        EntityAdvanceAnim_72DD(e); EntityPathMove_7512(e);              // 4706, 4709
        e.X = G2EA; e.Y = G2EC;                                         // 470C-471B
        ushort f = e.Frame28; if (e.Flip != 0) f |= 0x8000;            // 471C-4728
        WrCs(0x4233, f);                                                // 472B
        G2EC = (ushort)(G2EC + 4);                                      // 472F
        ushort k = 0;
        for (;;)                                                        // 4735-476C
        {
            G2EA = (ushort)(k * 32 + 0x40);
            if (k == RdCs(0x4211)) break;
            QueueSprite_9A7F((ushort)(k + 0x233));
            k++;
        }
        WrCs(0x41CD, k);
        ushort cxv = (ushort)(e.X - 0x1E);                              // 476E-4772
        G41C5 = cxv;                                                    // 4775
        if ((short)cxv <= (short)G2EA)                                  // 477A jg 478D
        {
            if (e.Anim26 != 0x70D9) SetEntityAnim_7651(e, 0x70D9);      // 4781-478A (cmp bx,[bp+26]; call 7651)
        }
        G2EA = cxv;                                                     // 478D
        QueueSprite_9A7F((ushort)(k + 0x233));                          // 4792 (ax = 0x233+[41CD])
    }

    // 9772: [21C] (boton 1) pulsado -> [41D5]=-1.
    void FireWait_9772(Entity e)
    {
        if (RdCsB(0x21C) != 0) WrCs(0x41D5, 0xFFFF);                    // 9774-977B
    }
}
