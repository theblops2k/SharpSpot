namespace CoolSpotPort;

// Handlers de entidades de los niveles 1..10 (altas A1C8+tipo, updates +6, golpes +A). Todo observed en zx.bum (cs = archivo - 0x200)
// salvo lo marcado hypothesis. Orden de las altas: 120CE (AllocBlock) -> [ajuste de 2EA/2EC] -> 220A (InitDefaults) -> 224E (+4 = entrada, +12/+14 = posicion) -> campos.
// "Gate": comprobacion de dificultad (cs:[41D7] < umbral -> [si+2] = 0 y no se genera); el cuerpo comun es el mismo para los tres tipos de cada familia.
public sealed partial class EntityUpdater
{
    // 120CE + 1220A + 1224E de las altas simples.
    ushort NewEnt(ushort size, ushort ax, ushort si)
    {
        ushort di = Heap.AllocBlock(size);
        Heap.InitDefaults(di, ax, G2EA, G2EC);
        Heap.Wr16(di + 0x04, si); Heap.Wr16(di + 0x12, G2EA); Heap.Wr16(di + 0x14, G2EC);
        return di;
    }

    // Despacho de las altas de los niveles 1..10. Devuelve false si el tipo sigue sin portar.
    bool SpawnObjectEntryLevels(byte[] table, int entry, int type)
    {
        ushort ax = type < 0x132 ? RdCs((ushort)(0xA1C8 + type)) : (ushort)0;   // 18BE: call ax (= word[A1C8+tipo]); ax = direccion de entrada del tipo
        ushort si = (ushort)entry;
        bool Gate(int baseType)
        {
            int thr = (type - baseType) / 2;                                    // +0 sin umbral, +2 umbral 1, +4 umbral 2
            if (Difficulty41D7 >= thr) return true;
            table[entry + 2] = 0; table[entry + 3] = 0;                         // xor ax,ax; mov [si+2],ax
            return false;
        }
        switch (type)
        {
            case 204: case 206: case 208: if (Gate(204)) SpawnB187(ax, si); return true;          // B169/B16B/B179 -> B187
            case 168: SpawnB0DF(ax, si); return true;                                              // B0DF
            case 256: case 258: case 260: if (Gate(256)) SpawnB117(ax, si); return true;           // B0F9/B0FB/B109 -> B117
            case 2: SpawnPlatform_B420(ax, si, 0x640D, 0, -24, 3, 0x32, false, 0x63CA); return true;   // B732 (B735-B792): +54=640D, +56=0, anim 63CA, caja (-24,3,50)
            case 102: case 104: case 106: if (Gate(102)) SpawnWalkerAAA9(ax, si, 0x32, (ushort)(0x32 >> 1), 2, 0x6512); return true;   // B793.. -> B7B1 dx=0x32 -> B7D7
            case 140: case 142: case 144: if (Gate(140)) SpawnWalkerAAA9(ax, si, 0x1E, (ushort)(0x1E >> 1), 2, 0x6512); return true;   // B7B6.. -> B7D4 dx=0x1E -> B7D7
            case 134: case 136: case 138: if (Gate(134)) SpawnWalkerAAA9(ax, si, 0x10, 0x08, 0, 0x659A); return true;                  // B82F.. -> B84D
            case 96: case 98: case 100: if (Gate(96)) SpawnWalkerAAA9(ax, si, 0x28, 0x14, 3, 0x656A); return true;                     // B8C6.. -> B8E4 dx=0x28 -> B8E7
            case 248: case 250: case 252: if (Gate(248)) SpawnWalkerAAA9(ax, si, 0x14, 0x0A, 3, 0x656A); return true;                  // B8A3.. -> B8C1 dx=0x14 -> B8E7
            case 170: case 172: case 174: if (Gate(170)) SpawnWalkerAAA9(ax, si, 0x28, 0x28, 2, 0x5F94); return true;                  // AD39.. -> AD57 (+3A = +3C sin shr)
            case 262: case 264: case 266: if (Gate(262)) SpawnWalkerAAA9(ax, si, 0x1E, 0x1E, 2, 0x5F6E); return true;                  // ADB0.. -> ADCE
            case 224: case 226: case 228: if (Gate(224)) SpawnB24B(ax, si); return true;           // B22D/B22F/B23D -> B24B
            case 176: SpawnPlatform_B420(ax, si, 0x6330, 0x6330, -36, -2, 0x46, true); return true;   // B31F: dx=FFFF -> B324 (como el tipo 18 B322 pero +2E=FF)
            case 212: SpawnA617(ax, si); return true;                                              // A617
            case 210: SpawnB1B6(ax, si); return true;                                              // B1B6
            case 270: case 272: case 274: if (Gate(270)) SpawnB95D(ax, si); return true;           // B93F.. -> B95D
            case 120: case 122: case 124: if (Gate(120)) SpawnB9EA(ax, si); return true;           // B9CC.. -> B9EA
            case 32: case 34: case 36: if (Gate(32)) SpawnBA4D(ax, si); return true;               // BA2F.. -> BA4D
            case 128: case 130: case 132: if (Gate(128)) SpawnAF65(ax, si); return true;           // AF47.. -> AF65
            case 38: case 40: case 42: if (Gate(38)) SpawnAFCE(ax, si); return true;               // AFB0.. -> AFCE
            case 114: case 116: case 118: if (Gate(114)) SpawnAD03(ax, si); return true;           // ACE5.. -> AD03
            case 236: case 238: case 240: if (Gate(236)) { G2EA = (ushort)(G2EA + 0x0F); SpawnAE6C(ax, si, 0xFFFF); } return true;   // AE23.. -> AE41 (dx=FFFF, 2EA += 0xF)
            case 242: case 244: case 246: if (Gate(242)) SpawnAE6C(ax, si, 0); return true;        // AE4C.. -> AE6A (dx=0)
            case 192: case 194: case 196: if (Gate(192)) SpawnBC81(ax, si); return true;           // BC63.. -> BC81
            // Niveles de bonus (lb*): objetos recogibles 288..298 (BCEA..BD03 -> BD06, sin umbral) y el objeto 180 (BD5E).
            case 288: SpawnBonusPickup_BD06(ax, si, 0x68AA); return true;                          // BCEA
            case 290: SpawnBonusPickup_BD06(ax, si, 0x68B0); return true;                          // BCEF
            case 292: SpawnBonusPickup_BD06(ax, si, 0x68B6); return true;                          // BCF4
            case 294: SpawnBonusPickup_BD06(ax, si, 0x68BC); return true;                          // BCF9
            case 296: SpawnBonusPickup_BD06(ax, si, 0x68C2); return true;                          // BCFE
            case 298: SpawnBonusPickup_BD06(ax, si, 0x68C8); return true;                          // BD03
            case 180: SpawnBonus180_BD5E(ax, si); return true;                                     // BD5E
            case 50: case 52: case 54: if (Gate(50)) SpawnBDFE(ax, si); return true;               // BDE0.. -> BDFE
            case 22: case 24: case 26: if (Gate(22)) SpawnBB63(ax, si, 9, 0x6778); return true;    // BB45.. -> BB63 (2EC -= 9)
            case 230: case 232: case 234: if (Gate(230)) SpawnBB63(ax, si, 1, 0x67F4); return true;   // BB9F.. -> BBBD (2EC -= 1)
            case 64: SpawnBAF5(ax, si); return true;                                               // BAF5
            case 108: SpawnTypeA337(ax, si, 0x59EA, 0x92DD); return true;                          // A32C: dx=92DD -> A334 (bx=59EA)
            case 112: SpawnTypeA337(ax, si, 0x59EA, 0x92C7); return true;                          // A322: dx=92C7
            case 178: SpawnTypeA337(ax, si, 0x59EA, 0x92D2); return true;                          // A327: dx=92D2
            case 90: case 92: case 94: if (Gate(90)) SpawnB58B(ax, si); return true;               // B56D/B56F/B57D -> B58B
            case 160: case 162: case 164: if (Gate(160)) SpawnA9AC(ax, si, 0x93BB); return true;   // A968.. -> A986 bx=93BB -> A9AC
            case 44: case 46: case 48: if (Gate(44)) SpawnA9AC(ax, si, 0x93AB); return true;       // A98B.. -> A9A9 bx=93AB -> A9AC
            // Tipos que las recogidas 92C7/92D2/92DD escriben en la tabla (cx*2 = 0x114 / 0x11C): re-alta del destello 950C al volver a pasar la camara.
            case 276: SpawnType278_A87E(ax, si, 0x5BFE, 0x77D0); return true;                      // A868: bx=5BFE, dx=77D0 -> A87E
            case 284: SpawnType278_A87E(ax, si, 0x5BF8, 0x7804); return true;                      // A878: bx=5BF8, dx=7804 -> A87E
            case 78: SpawnType80_AC26(ax, si); return true;                                        // AC08: jmp AC26 (sin umbral)
            // Nivel 10: entradas A386..A3B8 = bx (ruta 767E) y jmp A3C4 (dx=0x200) -> cuerpo del tipo 14 (A3C7), update A40A.
            case 158: SpawnType14_A3BD(ax, si, 0x200, 0x76C4); return true;    // A386
            case 152: SpawnType14_A3BD(ax, si, 0x200, 0x776C); return true;    // A38B
            case 154: SpawnType14_A3BD(ax, si, 0x200, 0x7710); return true;    // A390
            case 182: SpawnType14_A3BD(ax, si, 0x200, 0x7734); return true;    // A395
            case 184: SpawnType14_A3BD(ax, si, 0x200, 0x7750); return true;    // A39A
            case 186: SpawnType14_A3BD(ax, si, 0x200, 0x7740); return true;    // A39F
            case 188: SpawnType14_A3BD(ax, si, 0x200, 0x775C); return true;    // A3A4
            case 216: SpawnType14_A3BD(ax, si, 0x200, 0x7788); return true;    // A3A9
            case 218: SpawnType14_A3BD(ax, si, 0x200, 0x7794); return true;    // A3AE
            case 190: SpawnType14_A3BD(ax, si, 0x200, 0x77B0); return true;    // A3B3
            case 214: SpawnType14_A3BD(ax, si, 0x200, 0x77A4); return true;    // A3B8
            default: return false;
        }
    }

    // ---- Altas simples (cuerpos comunes) ----

    // B187-B1B5: item 0x3A, update 950C, golpe 915B, +8=9620, +C=6200, anim 6114.
    ushort SpawnB187(ushort ax, ushort si)
    {
        ushort di = NewEnt(0x3A, ax, si);                           // B187-B190
        Heap.Wr16(di + 0x06, 0x950C); Heap.Wr16(di + 0x0A, 0x915B); // B193-B19D
        Heap.Wr16(di + 0x08, 0x9620); Heap.Wr16(di + 0x0C, 0x6200); // B1A1-B1AB
        Heap.SetAnimClear(di, 0x6114);                              // B1AF
        return di;
    }

    // B0DF-B0F8: 0x3A, update BE26, anim 61D0.
    ushort SpawnB0DF(ushort ax, ushort si)
    {
        ushort di = NewEnt(0x3A, ax, si);                           // B0DF-B0E8
        Heap.Wr16(di + 0x06, 0xBE26);                               // B0EB
        Heap.SetAnimClear(di, 0x61D0);                              // B0F2
        return di;
    }

    // B117-B14C: 0x3A, update B14D, golpe 915B, +8=9649, +C=6000, +20=5, anim 6168.
    ushort SpawnB117(ushort ax, ushort si)
    {
        ushort di = NewEnt(0x3A, ax, si);                           // B117-B120
        Heap.Wr16(di + 0x06, 0xB14D); Heap.Wr16(di + 0x0A, 0x915B); // B123-B12D
        Heap.Wr16(di + 0x08, 0x9649); Heap.Wr16(di + 0x0C, 0x6000); // B131-B13B
        Heap.Wr16(di + 0x20, 5);                                    // B13F
        Heap.SetAnimClear(di, 0x6168);                              // B146
        return di;
    }

    // B1B6-B1DD: 0x3A, update B1DE, +8=B1FA (LaunchTrigger), +C=4000, anim 61BA.
    ushort SpawnB1B6(ushort ax, ushort si)
    {
        ushort di = NewEnt(0x3A, ax, si);                           // B1B6-B1BF
        Heap.Wr16(di + 0x06, 0xB1DE); Heap.Wr16(di + 0x08, 0xB1FA); // B1C2-B1CC
        Heap.Wr16(di + 0x0C, 0x4000);                               // B1D0
        Heap.SetAnimClear(di, 0x61BA);                              // B1D7
        return di;
    }

    // Enemigo caminante AAA9 (0x46): B7D7 (dx=3C, +3A=dx>>1, +40=2, +44=6512), B84D, B8E7, AD57, ADCE comparten el esquema:
    // +6=AAA9, +A=915B, +8=9620, +C=6200, +20=5, +40=v40, +42=FFFF, +3E=0, +3C=c3C, +3A=c3A, (+44 = anim = bx de 761C solo en B7D7/B84D/B8E7/AD57/ADCE).
    ushort SpawnWalkerAAA9(ushort ax, ushort si, ushort c3C, ushort c3A, ushort v40, ushort anim)
    {
        ushort di = NewEnt(0x46, ax, si);                           // B7D7-B7E0
        Heap.Wr16(di + 0x06, 0xAAA9); Heap.Wr16(di + 0x0A, 0x915B); // B7E3-B7ED
        Heap.Wr16(di + 0x08, 0x9620); Heap.Wr16(di + 0x0C, 0x6200); // B7F1-B7FB
        Heap.Wr16(di + 0x20, 5);                                    // B7FF
        Heap.Wr16(di + 0x40, v40); Heap.Wr16(di + 0x42, 0xFFFF);    // B806-B810
        Heap.Wr16(di + 0x3E, 0);                                    // B814-B816
        Heap.Wr16(di + 0x3C, c3C); Heap.Wr16(di + 0x3A, c3A);       // B81A-B820
        Heap.Wr16(di + 0x44, anim);                                 // B824-B827
        Heap.SetAnimClear(di, anim);                                // B82B
        return di;
    }

    // B24B-B2A1: 0x46, AAA9, 915B, +8=9620, +C=6200, +20=5, +3C=0x1E, +3A=0xF, +40=4, +3E=0, +42=0x171, anim 6202 (sin +44).
    ushort SpawnB24B(ushort ax, ushort si)
    {
        ushort di = NewEnt(0x46, ax, si);                           // B24B-B254
        Heap.Wr16(di + 0x06, 0xAAA9); Heap.Wr16(di + 0x0A, 0x915B); // B257-B261
        Heap.Wr16(di + 0x08, 0x9620); Heap.Wr16(di + 0x0C, 0x6200); // B265-B26F
        Heap.Wr16(di + 0x20, 5);                                    // B273
        Heap.Wr16(di + 0x3C, 0x1E); Heap.Wr16(di + 0x3A, 0x0F);     // B27A-B283
        Heap.Wr16(di + 0x40, 4); Heap.Wr16(di + 0x3E, 0);           // B287-B290
        Heap.Wr16(di + 0x42, 0x171);                                // B294
        Heap.SetAnimClear(di, 0x6202);                              // B29B
        return di;
    }

    // B95D-B992: 0x3A, update B993, 915B, +8=9620, +C=6200, +20=0xA, anim 6650.
    ushort SpawnB95D(ushort ax, ushort si)
    {
        ushort di = NewEnt(0x3A, ax, si);                           // B95D-B966
        Heap.Wr16(di + 0x06, 0xB993); Heap.Wr16(di + 0x0A, 0x915B); // B969-B973
        Heap.Wr16(di + 0x08, 0x9620); Heap.Wr16(di + 0x0C, 0x6200); // B977-B981
        Heap.Wr16(di + 0x20, 0x0A);                                 // B985
        Heap.SetAnimClear(di, 0x6650);                              // B98C
        return di;
    }

    // B9EA-BA1F: 0x3A, BE26, golpe BA20, +8=9620, +C=6000, +20=2, anim 66B0.
    ushort SpawnB9EA(ushort ax, ushort si)
    {
        ushort di = NewEnt(0x3A, ax, si);                           // B9EA-B9F3
        Heap.Wr16(di + 0x06, 0xBE26); Heap.Wr16(di + 0x0A, 0xBA20); // B9F6-BA00
        Heap.Wr16(di + 0x08, 0x9620); Heap.Wr16(di + 0x0C, 0x6000); // BA04-BA0E
        Heap.Wr16(di + 0x20, 2);                                    // BA12
        Heap.SetAnimClear(di, 0x66B0);                              // BA19
        return di;
    }

    // BA4D-BA7B: 0x3A, BE26, golpe BA7C, +8=9620, +C=6000, anim 64E2.
    ushort SpawnBA4D(ushort ax, ushort si)
    {
        ushort di = NewEnt(0x3A, ax, si);                           // BA4D-BA56
        Heap.Wr16(di + 0x06, 0xBE26); Heap.Wr16(di + 0x0A, 0xBA7C); // BA59-BA63
        Heap.Wr16(di + 0x08, 0x9620); Heap.Wr16(di + 0x0C, 0x6000); // BA67-BA71
        Heap.SetAnimClear(di, 0x64E2);                              // BA75
        return di;
    }

    // AF65-AF9A: 0x3A, BE42, golpe AF9B, +8=9620, +C=6000, +20=2, anim 605A.
    ushort SpawnAF65(ushort ax, ushort si)
    {
        ushort di = NewEnt(0x3A, ax, si);                           // AF65-AF6E
        Heap.Wr16(di + 0x06, 0xBE42); Heap.Wr16(di + 0x0A, 0xAF9B); // AF71-AF7B
        Heap.Wr16(di + 0x08, 0x9620); Heap.Wr16(di + 0x0C, 0x6000); // AF7F-AF89
        Heap.Wr16(di + 0x20, 2);                                    // AF8D
        Heap.SetAnimClear(di, 0x605A);                              // AF94
        return di;
    }

    // AFCE-B002: 0x3A, update B003, 915B, +8=9620, +C=6A00, anim 5FEE, ruta 7932 (767E).
    ushort SpawnAFCE(ushort ax, ushort si)
    {
        ushort di = NewEnt(0x3A, ax, si);                           // AFCE-AFD7
        Heap.Wr16(di + 0x06, 0xB003); Heap.Wr16(di + 0x0A, 0x915B); // AFDA-AFE4
        Heap.Wr16(di + 0x08, 0x9620); Heap.Wr16(di + 0x0C, 0x6A00); // AFE8-AFF2
        Heap.SetAnimClear(di, 0x5FEE);                              // AFF6
        Heap.SetField34(di, 0x7932);                                // AFFC
        return di;
    }

    // AD03-AD38: 0x3A, BE42, 915B, +8=9620, +C=6000, +20=8, anim 60D0.
    ushort SpawnAD03(ushort ax, ushort si)
    {
        ushort di = NewEnt(0x3A, ax, si);                           // AD03-AD0C
        Heap.Wr16(di + 0x06, 0xBE42); Heap.Wr16(di + 0x0A, 0x915B); // AD0F-AD19
        Heap.Wr16(di + 0x08, 0x9620); Heap.Wr16(di + 0x0C, 0x6000); // AD1D-AD27
        Heap.Wr16(di + 0x20, 8);                                    // AD2B
        Heap.SetAnimClear(di, 0x60D0);                              // AD32
        return di;
    }

    // AE6C-AEC6 (tipos 236..246): 0x46; flip = dl (tras 220A, antes de 224E); update AEC7, 915B, +8=9620, +C=6200, +3C=0x46, +3A=0x23, +40=1, +3E=0,
    // +42=5F22, +44=5F48, anim 5F48. dx=FFFF entra por AE41 con 2EA += 0xF (hecho por el llamador).
    ushort SpawnAE6C(ushort ax, ushort si, ushort dx)
    {
        ushort di = Heap.AllocBlock(0x46);                          // AE6C-AE6F
        Heap.InitDefaults(di, ax, G2EA, G2EC);                      // AE72
        Heap.WrB(di + 0x2E, (byte)dx);                              // AE75
        Heap.Wr16(di + 0x04, si); Heap.Wr16(di + 0x12, G2EA); Heap.Wr16(di + 0x14, G2EC);   // AE79 (224E)
        Heap.Wr16(di + 0x06, 0xAEC7); Heap.Wr16(di + 0x0A, 0x915B); // AE7C-AE86
        Heap.Wr16(di + 0x08, 0x9620); Heap.Wr16(di + 0x0C, 0x6200); // AE8A-AE94
        Heap.Wr16(di + 0x3C, 0x46); Heap.Wr16(di + 0x3A, 0x23);     // AE98-AEA1
        Heap.Wr16(di + 0x40, 1); Heap.Wr16(di + 0x3E, 0);           // AEA5-AEAE
        Heap.Wr16(di + 0x42, 0x5F22); Heap.Wr16(di + 0x44, 0x5F48); // AEB2-AEBC
        Heap.SetAnimClear(di, 0x5F48);                              // AEC0
        return di;
    }

    // BC81-BCAF: 0x3A, BE26, golpe BCB3, +8=BCB0, +C=6000, anim 68CE.
    ushort SpawnBC81(ushort ax, ushort si)
    {
        ushort di = NewEnt(0x3A, ax, si);                           // BC81-BC8A
        Heap.Wr16(di + 0x06, 0xBE26); Heap.Wr16(di + 0x0A, 0xBCB3); // BC8D-BC97
        Heap.Wr16(di + 0x08, 0xBCB0); Heap.Wr16(di + 0x0C, 0x6000); // BC9B-BCA5
        Heap.SetAnimClear(di, 0x68CE);                              // BCA9
        return di;
    }

    // BD06-BD2A (bx = anim de la entrada BCEA..BD03): 0x3A, update BE26, +8=BD2B (recogida en rafaga, PickupBurst), +C=4000, anim bx (761C).
    ushort SpawnBonusPickup_BD06(ushort ax, ushort si, ushort bx)
    {
        ushort di = NewEnt(0x3A, ax, si);                           // BD06-BD0F
        Heap.Wr16(di + 0x06, 0xBE26); Heap.Wr16(di + 0x08, 0xBD2B); // BD12-BD1C
        Heap.Wr16(di + 0x0C, 0x4000);                               // BD20-BD23
        Heap.SetAnimClear(di, bx);                                  // BD27
        return di;
    }

    // BD5E-BD84: 0x3A, update BD85, +C=0x200, anim 6876 (761C), ruta 7A52 (767E).
    ushort SpawnBonus180_BD5E(ushort ax, ushort si)
    {
        ushort di = NewEnt(0x3A, ax, si);                           // BD5E-BD67
        Heap.Wr16(di + 0x06, 0xBD85); Heap.Wr16(di + 0x0C, 0x0200); // BD6A-BD74
        Heap.SetAnimClear(di, 0x6876);                              // BD78-BD7B
        Heap.SetField34(di, 0x7A52);                                // BD7E-BD81
        return di;
    }

    // FUNC_EntityUpdate_BD85 (cs:BD85-BDDD; observed). Ventana 9812; Y limitado a [41ED]-0x48 (si lo supera: anim 6890 por 7651 y ruta 0 por 768F);
    // 72DD, 7512; sin anim (+24==0) -> 9860 (liberar); si no guarda +E/+10 y encola +28 en la lista trasera (9AC4).
    void UpdateBD85(Entity e)
    {
        G2EA = e.X; G2EC = e.Y;                                         // BD85-BD91
        if (!OnScreenWindow_9812(e)) return;                            // BD95-BD98
        short lim = (short)(RdCs(0x41ED) - 0x48);                       // BD9A-BD9E
        if ((short)G2EC > lim)                                          // BDA1-BDA6 jle
        {
            G2EC = (ushort)lim;                                         // BDA8
            SetEntityAnim_7651(e, 0x6890);                              // BDAC-BDAF
            e.Field34 = 0; e.W36 = 0; e.Counter38 = 0;                  // BDB2-BDB4 (768F, bx=0 + 7693)
        }
        EntityAdvanceAnim_72DD(e);                                      // BDB7
        EntityPathMove_7512(e);                                         // BDBA
        if (e.Anim24 == 0) { ReleaseEntity_9860(e); return; }           // BDBD-BDC3 -> BDDD jmp 9860
        e.X = G2EA; e.Y = G2EC;                                         // BDC5-BDD1
        QueueSpriteBackRaw_9AC4(e.Frame28);                             // BDD5-BDD9 (ax = +28)
    }

    // BDFE-BE25: 0x3A, BE26, +8=932F, +C=4000, anim 5B4C.
    ushort SpawnBDFE(ushort ax, ushort si)
    {
        ushort di = NewEnt(0x3A, ax, si);                           // BDFE-BE07
        Heap.Wr16(di + 0x06, 0xBE26); Heap.Wr16(di + 0x08, 0x932F); // BE0A-BE14
        Heap.Wr16(di + 0x0C, 0x4000);                               // BE18
        Heap.SetAnimClear(di, 0x5B4C);                              // BE1F
        return di;
    }

    // BB63-BB9E (dy=9, anim 6778) y BBBD-BBFA (dy=1, anim 67F4): 0x3A; 2EC -= dy ENTRE 120CE y 220A; BE42, 915B, 9620, 6000, +20=5.
    ushort SpawnBB63(ushort ax, ushort si, ushort dy, ushort anim)
    {
        ushort di = Heap.AllocBlock(0x3A);                          // BB63-BB66 / BBBD-BBC0
        G2EC = (ushort)(G2EC - dy);                                 // BB69 / BBC6
        Heap.InitDefaults(di, ax, G2EA, G2EC);                      // BB6F
        Heap.Wr16(di + 0x04, si); Heap.Wr16(di + 0x12, G2EA); Heap.Wr16(di + 0x14, G2EC);   // BB72
        Heap.Wr16(di + 0x06, 0xBE42); Heap.Wr16(di + 0x0A, 0x915B); // BB75-BB7F
        Heap.Wr16(di + 0x08, 0x9620); Heap.Wr16(di + 0x0C, 0x6000); // BB83-BB8D
        Heap.Wr16(di + 0x20, 5);                                    // BB91
        Heap.SetAnimClear(di, anim);                                // BB98
        return di;
    }

    // BAF5-BB0E: 0x3A, update 950C, anim 66FE.
    ushort SpawnBAF5(ushort ax, ushort si)
    {
        ushort di = NewEnt(0x3A, ax, si);                           // BAF5-BAFE
        Heap.Wr16(di + 0x06, 0x950C);                               // BB01
        Heap.SetAnimClear(di, 0x66FE);                              // BB08
        return di;
    }

    // A617-A659 (tipo 212): 0x44; 767E(bx=76A0) tras 224E; +C=0x200, update A65A, +42=0, +3C=0, +3A=-6, +3E=+40=0x10, anim 5AF0.
    ushort SpawnA617(ushort ax, ushort si)
    {
        ushort di = NewEnt(0x44, ax, si);                           // A61A-A623
        Heap.SetField34(di, 0x76A0);                                // A626 (767E, bx=76A0 de A617)
        Heap.Wr16(di + 0x0C, 0x0200); Heap.Wr16(di + 0x06, 0xA65A); // A629-A633
        Heap.Wr16(di + 0x42, 0); Heap.Wr16(di + 0x3C, 0);           // A637-A63D
        Heap.Wr16(di + 0x3A, 0xFFFA);                               // A641-A644
        Heap.Wr16(di + 0x3E, 0x10); Heap.Wr16(di + 0x40, 0x10);     // A648-A64F
        Heap.SetAnimClear(di, 0x5AF0);                              // A653
        return di;
    }

    // B58B-B5D4 (tipos 90/92/94): 0x3C, update B5D5 (el mismo de BC19: tipos 8/10/12), 915B, +8=9620, +C=6200, +20=5, +3A=63B2 (anim del proyectil), anim 6390, ruta 7992, +32=0xA.
    ushort SpawnB58B(ushort ax, ushort si)
    {
        ushort di = NewEnt(0x3C, ax, si);                           // B58B-B594
        Heap.Wr16(di + 0x06, 0xB5D5); Heap.Wr16(di + 0x0A, 0x915B); // B597-B5A1
        Heap.Wr16(di + 0x08, 0x9620); Heap.Wr16(di + 0x0C, 0x6200); // B5A5-B5AF
        Heap.Wr16(di + 0x20, 5);                                    // B5B3
        Heap.Wr16(di + 0x3A, 0x63B2);                               // B5BA
        Heap.SetAnimClear(di, 0x6390);                              // B5C1
        Heap.SetField34(di, 0x7992);                                // B5C7
        Heap.Wr16(di + 0x32, 0x0A);                                 // B5CD (palabra: +32=0xA, +33=0)
        return di;
    }

    // A9AC-A9D6: item 0x3A (tipos 44/160): update 950C, +8=bx (93AB vida / 93BB energia), +C=4000, anim 5BB6, ruta 79C6.
    ushort SpawnA9AC(ushort ax, ushort si, ushort bx)
    {
        ushort di = NewEnt(0x3A, ax, si);                           // A9AC-A9B5
        Heap.Wr16(di + 0x06, 0x950C); Heap.Wr16(di + 0x08, bx);     // A9B8-A9BF
        Heap.Wr16(di + 0x0C, 0x4000);                               // A9C3
        Heap.SetAnimClear(di, 0x5BB6);                              // A9CA
        Heap.SetField34(di, 0x79C6);                                // A9D0
        return di;
    }

    // ---- Updates (+6) ----

    bool CallHandlerLevels(ushort h, ushort off)
    {
        var e = new Entity(Heap, off);
        switch (h)
        {
            case 0xB14D: UpdateB14D(e); return true;
            case 0xBD85: UpdateBD85(e); return true;
            case 0xB1DE: UpdateB1DE(e); return true;
            case 0xB993: UpdateB993(e); return true;
            case 0xB003: UpdateB003(e); return true;
            case 0xAEC7: UpdateAEC7(e); return true;
            case 0xB5D5: UpdateShooter_B5D5(e); return true;
            case 0xB6A4: UpdateShot_B6A4(e); return true;
            case 0xA65A: UpdateA65A(e); return true;
            default: return false;
        }
    }

    // FUNC_EntityUpdate_B14D (cs:B14D-B168; COMPLETA observed). Ventana 980A (0x8C x 0x50); 72DD; encola con flip (9A70). No guarda +E/+10.
    void UpdateB14D(Entity e)
    {
        G2EA = e.X; G2EC = e.Y;                                         // B14D-B159
        if (!OnScreenWindow_9818(e, 0x8C, 0x50)) return;                // B15D
        EntityAdvanceAnim_72DD(e);                                      // B162
        QueueSpriteFlip_9A70(e);                                        // B165
    }

    // FUNC_QueueSprite_9AC4 (cs:9AC4-9AF9; COMPLETA observed): como 9AB5 pero con ax dado (sin flip); lista trasera 71E.
    void QueueSpriteBackRaw_9AC4(ushort ax) =>
        SpriteQueueBack.Add(new QueuedSprite(ax, Pal720[ax & 0x7FF], G2EA, (ushort)(G2EC + 1), CurEnt));

    // FUNC_EntityUpdate_B1DE (cs:B1DE-B1F9; COMPLETA observed; gatillo de salto). Ventana 9812; 72DD; encola +28 en la lista trasera (9AC4).
    // ax de 9AC4 = es:[bp+28] (hypothesis: 72DD deja ax = +28, mismo supuesto que BE26).
    void UpdateB1DE(Entity e)
    {
        G2EA = e.X; G2EC = e.Y;                                         // B1DE-B1EA
        if (!OnScreenWindow_9812(e)) return;                            // B1EE
        EntityAdvanceAnim_72DD(e);                                      // B1F3
        QueueSpriteBackRaw_9AC4(e.Frame28);                             // B1F6
    }

    // FUNC_EntityUpdate_B993 (cs:B993-B9CB; COMPLETA observed). Ventana 9812; 72DD; 7512; cs:[41D3]=0x8000; 8A70 (resultado ignorado); guarda +E/+10; 9A70.
    void UpdateB993(Entity e)
    {
        G2EA = e.X; G2EC = e.Y;                                         // B993-B99F
        if (!OnScreenWindow_9812(e)) return;                            // B9A3
        EntityAdvanceAnim_72DD(e);                                      // B9A8
        EntityPathMove_7512(e);                                         // B9AB
        WrCs(0x41D3, 0x8000);                                           // B9AE
        if (TileWall8A70 == null) Unported.Add(0x8A70); else TileWall8A70(e.Off);   // B9B5
        e.X = G2EA; e.Y = G2EC;                                         // B9B8-B9C4
        QueueSpriteFlip_9A70(e);                                        // B9C8
    }

    // FUNC_EntityUpdate_B003 (cs:B003-B0DE; COMPLETA observed). Vuela hacia el jugador: ventana 9812; 7512; en pasos pares de cs:[41E7] baja 1 px en Y hasta (Y jugador - 0x18), si lo alcanza sube 2 (sub 3 tras inc).
    // Si +30 != 0 (anim en bloque): guarda +E/+10 y, si el jugador esta dentro de la caja (-0x30,+0x18,0x60,0x40) por 97CF, cambia a anim 6016 + ruta 7946 (768F) y 72DD.
    // Si +24 == 0: anim 5FEE + ruta 7932 + 72DD. Siempre guarda +E/+10 y dibuja con flip.
    void UpdateB003(Entity e)
    {
        G2EA = e.X; G2EC = e.Y;                                         // B003-B00F
        if (!OnScreenWindow_9812(e)) return;                            // B013-B016
        EntityPathMove_7512(e);                                         // B01A
        if ((RdCs(0x41E7) & 1) == 0)                                    // B01D-B024
        {
            if (PlayerOff is ushort p)                                  // B026 (cs:[41DF])
            {
                ushort cx = (ushort)(Heap.Rd16(p + 0x10) - 0x18);       // B02B-B02F
                G2EC = (ushort)(G2EC + 1);                              // B032
                if (!(G2EC < cx)) G2EC = (ushort)(G2EC - 3);            // B037-B041 (jb B046 sin signo)
            }
            else Unported.Add(0xB003);
        }
        EntityAdvanceAnim_72DD(e);                                      // B046
        if (e.B(0x30) != 0)                                             // B049-B04F
        {
            e.X = G2EA; e.Y = G2EC;                                     // B051-B05D
            ushort s2EA = G2EA, s2EC = G2EC;                            // B061-B06A
            G2EA = (ushort)(G2EA - 0x30); G2EC = (ushort)(G2EC + 0x18); // B06B-B071
            G41C5 = (ushort)(G2EA + 0x60); G41C7 = (ushort)(G2EC + 0x40);   // B077-B08C
            if (PlayerOff is ushort p2)                                 // B091
            {
                if (ShotOverlap_97CF(p2) == 0)                          // B096-B099
                {
                    SetEntityAnim_7651(e, 0x6016);                      // B09B
                    Heap.SetField34(e.Off, 0x7946);                     // B0A1 (768F)
                    EntityAdvanceAnim_72DD(e);                          // B0A7
                }
            }
            else Unported.Add(0xB003);
            G2EC = s2EC; G2EA = s2EA;                                   // B0AA-B0B0
        }
        if (e.Anim24 == 0)                                              // B0B4-B0BA
        {
            SetEntityAnim_7651(e, 0x5FEE);                              // B0BC
            Heap.SetField34(e.Off, 0x7932);                             // B0C2 (768F)
            EntityAdvanceAnim_72DD(e);                                  // B0C8
        }
        e.X = G2EA; e.Y = G2EC;                                         // B0CB-B0D7
        QueueSpriteFlip_9A70(e);                                        // B0DB
    }

    // FUNC_EntityUpdate_AEC7 (cs:AEC7-AF46; COMPLETA observed). Enemigo vertical (tipos 236..246): ventana 9812; 72DD; si cs:[2BA] es par:
    // --(+3A); con +24 == 0 y +3A < 0 invierte +3E (xor FFFF) y recarga +3A = +3C; anim = +42 (si +3E != 0) o +44 (7651 + 72DD).
    // Mueve Y por +/-(+40) segun +3E. Guarda +E/+10 y dibuja con flip.
    void UpdateAEC7(Entity e)
    {
        G2EA = e.X; G2EC = e.Y;                                         // AEC7-AED3
        if (!OnScreenWindow_9812(e)) return;                            // AED7
        EntityAdvanceAnim_72DD(e);                                      // AEDC
        if ((RdCs(0x2BA) & 1) == 0)                                     // AEDF-AEE6
        {
            e.SetW(0x3A, (ushort)(e.W(0x3A) - 1));                      // AEE8-AEEB
            if (e.Anim24 == 0)                                          // AEF1-AEF5 (jne AF20)
            {
                if ((short)e.W(0x3A) < 0)                               // AEF7-AEFB (jns AF0A)
                {
                    e.SetW(0x3E, (ushort)(e.W(0x3E) ^ 0xFFFF));         // AEFD-AEFE
                    e.SetW(0x3A, e.W(0x3C));                            // AF02-AF06
                }
                ushort bx = e.W(0x3E) != 0 ? e.W(0x42) : e.W(0x44);     // AF0A-AF16
                SetEntityAnim_7651(e, bx);                              // AF1A
                EntityAdvanceAnim_72DD(e);                              // AF1D
            }
            short dx = (short)e.W(0x40);                                // AF20
            if (e.W(0x3E) != 0) dx = (short)-dx;                        // AF26-AF2C
            G2EC = (ushort)(G2EC + dx);                                 // AF2E
        }
        e.X = G2EA; e.Y = G2EC;                                         // AF33-AF3F
        QueueSpriteFlip_9A70(e);                                        // AF43
    }

    // FUNC_EntityUpdate_Shooter_B5D5 (cs:B5D5-B66D; COMPLETA observed). Tipos 8/10/12 (spawn BC19) y 90/92/94 (B58B). Ventana 9812; si |X jugador - X| >= 0x70 mira al jugador (96CE);
    // 72DD; 7512; guarda +E/+10; --(byte +32) y al hacerse negativo: +32 = random(0x1E) + 0x14 y dispara un proyectil 0x3A (update B6A4, 915B, +8=B66E, +C=7800, flip del padre, anim = +3A del padre).
    // CF de F56D = borrow del sub byte (+32 era 0).
    void UpdateShooter_B5D5(Entity e)
    {
        G2EA = e.X; G2EC = e.Y;                                         // B5D5-B5E1
        if (!OnScreenWindow_9812(e)) return;                            // B5E5-B5E8
        if (PlayerOff is not ushort p) { Unported.Add(0xB5D5); return; }   // B5EC (cs:[41DF])
        ushort d = (ushort)(Heap.Rd16(p + 0x0E) - G2EA);                // B5F1-B5F5
        if ((short)d < 0) d = (ushort)-d;                               // B5FA-B5FC
        if (d >= 0x70) FaceTowardsPlayer_96CE(e);                       // B5FE-B603
        EntityAdvanceAnim_72DD(e);                                      // B606
        EntityPathMove_7512(e);                                         // B609
        e.X = G2EA; e.Y = G2EC;                                         // B60C-B618
        byte old = e.B(0x32), nb = (byte)(old - 1);                     // B61C-B61F
        e.SetB(0x32, nb);
        if ((nb & 0x80) != 0)                                           // B623 jns B66A
        {
            G22C = 0x1E;                                                // B625
            ushort ax = (ushort)(Random_F56D_CF(old == 0) + 0x14);      // B62C-B62F
            e.SetB(0x32, (byte)ax);                                     // B632
            ushort c = Heap.AllocBlock(0x3A);                           // B636-B639
            Heap.InitDefaults(c, ax, G2EA, G2EC);                       // B63C (sin 224E: +4 = 0)
            Heap.Wr16(c + 0x06, 0xB6A4); Heap.Wr16(c + 0x0A, 0x915B);   // B63F-B649
            Heap.Wr16(c + 0x08, 0xB66E); Heap.Wr16(c + 0x0C, 0x7800);   // B64D-B657
            Heap.WrB(c + 0x2E, e.Flip);                                 // B65B-B65F
            Heap.SetAnimClear(c, e.W(0x3A));                            // B663-B667
        }
        QueueSpriteFlip_9A70(e);                                        // B66A
    }

    // FUNC_EntityUpdate_Shot_B6A4 (cs:B6A4-B731; COMPLETA observed). Proyectil del tirador: ventana 9812; 72DD; 7512; delta (41C5,41C7) = pos tras mover - pos guardada; 41D3=0x8000;
    // 8BF8 (suelo): ax == 0 -> guarda pos y dibuja con flip; ax != 0 -> sonido 0x2A, 9608 (anim 5D42, ax = 2EC) en la pos guardada y libera (213F).
    void UpdateShot_B6A4(Entity e)
    {
        G2EA = e.X; G2EC = e.Y;                                         // B6A4-B6B0
        if (!OnScreenWindow_9812(e)) return;                            // B6B4
        EntityAdvanceAnim_72DD(e);                                      // B6B9
        EntityPathMove_7512(e);                                         // B6BC
        ushort cx = G2EA, dx = G2EC;                                    // B6BF-B6C4
        G2EA = e.X; G2EC = e.Y;                                         // B6C9-B6D5
        G41C5 = (ushort)(cx - G2EA); G41C7 = (ushort)(dx - G2EC);       // B6D9-B6E8
        WrCs(0x41D3, 0x8000);                                           // B6ED
        short r = 0;
        if (Ground8BF8 == null) Unported.Add(0x8BF8); else r = Ground8BF8(e.Off);   // B6F4
        if (r == 0)                                                     // B6F7 jne B70D
        {
            e.X = G2EA; e.Y = G2EC;                                     // B6F9-B705
            QueueSpriteFlip_9A70(e);                                    // B709
            return;
        }
        SoundBank.Play(0x2A);                                           // B70D-B710
        G2EA = e.X; G2EC = e.Y;                                         // B713-B71F
        Heap.Spawn9608(G2EC, 0x5D42, 0, G2EA, G2EC);                    // B723-B728 (ax = 2EC)
        EntityFree_213F(e);                                             // B72B (2171 = ret)
    }

    // FUNC_EntityUpdate_A65A (cs:A65A-A71D; COMPLETA observed; spawn A617, tipo 212). Ventana 9812; 7512; guarda +E/+10. Si byte +30 != 0 y +42 == 0 y el jugador (cs:[41DF])
    // tiene +60 == 0 y +5F == 0: caja = pos + (+3A,+3C), tam (+3E,+40); 97CF == 0 -> captura al jugador: bytes +58,+5A,+51,+52,+53 = 0, word +3E = +4C = 0, +60 = FF,
    // anim 4C16 (761C del jugador) y propia 5ADC (7651). Siempre: 2EA/2EC = pos, 72DD, encola +28 (9A7F).
    void UpdateA65A(Entity e)
    {
        G2EA = e.X; G2EC = e.Y;                                         // A65A-A666
        if (!OnScreenWindow_9812(e)) return;                            // A66A
        EntityPathMove_7512(e);                                         // A671
        e.X = G2EA; e.Y = G2EC;                                         // A674-A680
        if (e.B(0x30) != 0 && e.W(0x42) == 0)                           // A684-A692
        {
            if (PlayerOff is not ushort di) Unported.Add(0xA65A);       // A694 (cs:[41DF])
            else if (Heap.RdB(di + 0x60) == 0 && Heap.RdB(di + 0x5F) == 0)   // A699-A6A3
            {
                G2EA = (ushort)(G2EA + e.W(0x3A)); G2EC = (ushort)(G2EC + e.W(0x3C));   // A6A5-A6BC
                G41C5 = (ushort)(G2EA + e.W(0x3E)); G41C7 = (ushort)(G2EC + e.W(0x40)); // A6C1-A6CE
                if (ShotOverlap_97CF(di) == 0)                          // A6D3-A6D6
                {
                    foreach (int o in new[] { 0x58, 0x5A, 0x51, 0x52, 0x53 }) Heap.WrB(di + o, 0);   // A6DA-A6EA
                    Heap.Wr16(di + 0x3E, 0); Heap.Wr16(di + 0x4C, 0);   // A6EE-A6F2
                    Heap.WrB(di + 0x60, 0xFF);                          // A6F6-A6F7
                    Heap.SetAnimClear(di, 0x4C16);                      // A6FB (761C, di = jugador)
                    SetEntityAnim_7651(e, 0x5ADC);                      // A701 (7651, bp = enemigo)
                }
            }
        }
        G2EA = e.X; G2EC = e.Y;                                         // A707-A713
        EntityAdvanceAnim_72DD(e);                                      // A717
        QueueSprite_9A7F(e.Frame28);                                    // A71A
    }

    // ---- Golpes (+A) ----

    bool TryHitLevels(ushort h, ushort di, out short ax)
    {
        switch (h)
        {
            case 0xBA20: ax = Hit_BA20(di); return true;
            case 0xAF9B: ax = Hit_AF9B(di); return true;
            case 0xBA7C: ax = Hit_BA7C(di); return true;
            case 0xBCB3: ax = Hit_BCB3(di); return true;
        }
        ax = 0; return false;
    }

    // Hit_BA20 (cs:BA20-BA2E): byte +30 == 0 -> 915B; si no ax = 1 (absorbe).
    short Hit_BA20(ushort di) => Heap.RdB(di + 0x30) == 0 ? Hit_915B(di) : (short)1;

    // Hit_AF9B (cs:AF9B-AFAD): byte +30 == 0 -> anim 605A (761C), ax = 1; si no jmp 915B.
    short Hit_AF9B(ushort di)
    {
        if (Heap.RdB(di + 0x30) != 0) return Hit_915B(di);              // AF9D-AFAD
        Heap.SetAnimClear(di, 0x605A);                                  // AFA3-AFA6
        return 1;                                                       // AFA9
    }

    // Hit_BA7C (cs:BA7C-BAF4; COMPLETA observed). +100 puntos; 2EA/2EC = +E/+10; 98E1; 9 esquirlas 0x3E (9246, 9620, 915B, +C=6800, +3A = rand(0x10)-8, +3C = rand(0xC)-0x14, anim 650C);
    // 9608 (anim 5D42, dx=0); ax = -1. Hypothesis: ax de entrada de 220A (data02) = 0 en la 1a esquirla, luego el ultimo (rand-0x14); CF de F56D = 0 / (r1 < 8).
    short Hit_BA7C(ushort di)
    {
        WrCs(0x41DD, (ushort)(RdCs(0x41DD) + 0x64));                    // BA7C
        G2EA = Heap.Rd16(di + 0x0E); G2EC = Heap.Rd16(di + 0x10);       // BA82-BA8E
        FreeSlot_98E1(di);                                              // BA92
        ushort ax = 0;
        for (int i = 0; i < 9; i++)                                     // BA95-BAE7
        {
            ushort d = Heap.AllocBlock(0x3E);                           // BA9C-BA9F
            Heap.InitDefaults(d, ax, G2EA, G2EC);                       // BAA2
            Heap.Wr16(d + 0x06, 0x9246); Heap.Wr16(d + 0x08, 0x9620);   // BAA5-BAAF
            Heap.Wr16(d + 0x0A, 0x915B); Heap.Wr16(d + 0x0C, 0x6800);   // BAB3-BABD
            G22C = 0x10;                                                // BAC1
            ushort r1 = Random_F56D_CF(false);                          // BAC8
            Heap.Wr16(d + 0x3A, (ushort)(r1 - 8));                      // BACB-BACE
            G22C = 0x0C;                                                // BAD2
            ushort r2 = Random_F56D_CF(r1 < 8);                         // BAD9
            ax = (ushort)(r2 - 0x14);                                   // BADC
            Heap.Wr16(d + 0x3C, ax);                                    // BADF
            Heap.SetAnimClear(d, 0x650C);                               // BAE3
        }
        Heap.Spawn9608(ax, 0x5D42, 0, G2EA, G2EC);                      // BAE9-BAEE
        return -1;                                                      // BAF1-BAF4
    }

    // Hit_BCB3 (cs:BCB3-BCE9; COMPLETA observed; mismo cuerpo que BCB0 sin el dano de 9649). 5 esquirlas (5D28), 98E1, 9608 (5D42, dx=0), sonido 0x11, ax = -1.
    // BCC5-BCD1 son `mov ax,[cs:2EA]` / `[cs:2EC]` (A1, lecturas): 2EA/2EC NO se escriben; 9608 usa ax = 2EC. Hypothesis: ax de entrada de las esquirlas = 0.
    short Hit_BCB3(ushort di)
    {
        for (int i = 0; i < 5; i++) SpawnShard_91F8(di, 0, 0x5D28);     // BCB3-BCC2
        FreeSlot_98E1(di);                                              // BCD5
        Heap.Spawn9608(G2EC, 0x5D42, 0, G2EA, G2EC);                    // BCD8-BCDD
        SoundBank.Play(0x11);                                           // BCE0-BCE3
        return -1;                                                      // BCE6-BCE9
    }
}
