namespace CoolSpotPort;

// Registro encolado por FUNC_QueueSprite_9A7F: [ax][byte seg720[ax&0x7FF]][cs:2EA][cs:2EC+1].
// Ent = (offset de heap de la entidad que encola)+1; 0 = encolado fuera del despacho. Solo para emparejar en el render (interpolacion); no existe en el original.
public readonly record struct QueuedSprite(ushort Sprite, ushort Seg720Byte, ushort X, ushort Y, ushort Ent = 0);

// Estado global usado por las rutinas de entidad (sustituye a cs:[2EA], [2EC], [744], [746], [4203], [41C5], [41C7], [24A]).
public sealed partial class EntityUpdater
{
    readonly byte[] zx;
    public ushort G2EA, G2EC;          // cs:2EA / cs:2EC (posición de trabajo)
    public ushort Cam744, Cam746;      // cs:744 / cs:746 (cámara; parámetro, no inventado)
    // hipótesis: valor de arranque de nivel (cs:06A4 y 9F59, observed en bytes); no verificado en ejecución
    public ushort Step4203 = 3;        // cs:4203 (paso de animación por actualización)
    public ushort G22C;                // cs:22C (límite de F56D)
    public static ushort G22E, G230;   // cs:22E/230 (semilla de F56D): estáticos, como en el original (se siembran una vez y continúan entre pantallas)
    public ushort G41C5, G41C7;        // cs:41C5 / cs:41C7 (dx/dy de 7512)
    public ushort G24A;                // cs:24A
    public readonly List<QueuedSprite> SpriteQueue = new();   // cs:421F cursor -> lista (segmento 71C, 9A7F)
    public readonly List<QueuedSprite> SpriteQueueBack = new();   // cs:4225 cursor -> lista (segmento 71E, 9AB5); 9AFA la dibuja ANTES que la 71C

    public readonly EntityHeap Heap;
    public ushort LastDi;              // registro di tras InlineCode_73F3 (entidad recien creada)

    // Semilla global de F56D (ECD4-ECE0: int 21h AH=2Ch; [230]=DX=(seg<<8)|centesimas, [22E]=AX=0x2C00|AL). null = valores de la imagen zx (0,0; los tests).
    public static (ushort Ax, ushort Dx)? SeedOverride;
    // ECD4-ECE0 (observed): mov ax,2C00h; int 21h; [230]=dx; add cx,dx (cx=hora/min no se guarda); [22E]=ax. AL tras la 2Ch = 0 (hypothesis: no documentado).
    public static void SeedFromClock() { var t = DateTime.Now; SeedOverride = ((ushort)0x2C00, (ushort)((t.Second << 8) | (t.Millisecond / 10))); ApplySeed(); }
    // --seed N: N de 32 bits = (AX<<16)|DX
    public static void SeedFixed(uint n) { SeedOverride = ((ushort)(n >> 16), (ushort)n); ApplySeed(); }
    static void ApplySeed() { if (SeedOverride is var sd && sd.HasValue) { G22E = sd.Value.Ax; G230 = sd.Value.Dx; } }
    public EntityUpdater(byte[] zx, EntityHeap heap) { this.zx = zx; Heap = heap; G22C = Rd16(0x22C); BuildPal720(); }

    ushort Rd16(int csOff) => (ushort)(zx[csOff + Entities.CsToFile] | (zx[csOff + Entities.CsToFile + 1] << 8));

    // FUNC_EntityCameraSprite_99E7 (cs:99E7-9A46 + 9A47). Devuelve false si la entidad fue liberada.
    public bool CameraSprite_99E7(Entity e)
    {
        G2EA = e.X;                                             // 99E7-99EB
        G2EC = e.Y;                                             // 99EF-99F3
        if (e.Field34 == 0 || e.Anim24 == 0)                    // 99F7-9A03
        {
            EntityFree_213F(e);                                 // 9A47 (9A4A call 2171 = ret)
            return false;
        }
        G2EA = (ushort)(G2EA + Cam744);                         // 9A05-9A09
        G2EC = (ushort)(G2EC + Cam746);                         // 9A0E-9A12
        EntityAdvanceAnim_72DD(e);                              // 9A17
        EntityPathMove_7512(e);                                 // 9A1A
        QueueSprite_9A7F(e.Frame28);                            // 9A1D-9A21
        G2EA = (ushort)(G2EA - Cam744);                         // 9A24-9A28
        G2EC = (ushort)(G2EC - Cam746);                         // 9A2D-9A31
        e.X = G2EA;                                             // 9A36-9A3A
        e.Y = G2EC;                                             // 9A3E-9A42
        return true;
    }

    // FUNC_EntityHeapDispatchAll (cs:2172-2209, COMPLETA en bytes). Dos pasadas sobre los bloques del heap:
    // pasada 1 marca bit12 y llama al handler; pasada 2 llama solo a los no marcados y limpia bit12; al final, bloque 0.
    // observed: bloque libre usa la palabra completa (bytes 2195-219A / 21D1-21D6).
    // Handlers: 99E7 portado; 2268 y 2265 son stubs (ret / 0xFFFF); el resto se registra en Unported.
    public readonly HashSet<ushort> Unported = new();
    public ushort DispCx;                                              // cx vivo en el call ax del despachador (2172): N-k en las pasadas, 0 en el bloque 0 (21A6/21E3/2203; lo usa 2BFB)
    public void DispatchAll_2172()
    {
        ushort cx0 = Heap.NUsed;                                       // 217A-217E
        if (cx0 == 0) return;
        for (int pass = 1; pass <= 2; pass++)
        {
            ushort cx = pass == 1 ? cx0 : Heap.NUsed;                  // 217A / 21B7 (pasada 2 relee [758])
            if (cx == 0) return;                                       // 217F-2181 / 21BC-21BE
            ushort bp = (ushort)(Heap.Rd16(0) & 0x7FF);                // 2185-218C / 21C0-21C7: salta el bloque 0
            if (--cx == 0) break;                                      // 218E-218F / 21C9-21CA -> 21F9
            while (cx > 0)                                             // 2191-21B3 / 21CC-21F7 (loop)
            {
                ushort hdr;
                for (;;)                                               // 2192-219C / 21CD-21D7: los bloques libres (bit15=0) se saltan con su tamano completo
                {
                    hdr = Heap.Rd16(bp);
                    if ((hdr & 0x8000) != 0) break;
                    if (hdr == 0 || bp >= EntityHeap.Size) return;     // heap corrupto (el original no lo comprueba)
                    bp = (ushort)(bp + hdr);
                }
                if (pass == 1)
                {
                    Heap.Wr16(bp, (ushort)(hdr | 0x1000));             // 219F-21A2 marca bit12
                    DispCx = cx; CallHandler(bp);                      // 21A6-21AA
                }
                else
                {
                    if ((Heap.Rd16(bp) & 0x1000) == 0) { DispCx = cx; CallHandler(bp); }   // 21D9-21E7: solo no marcados (creados en pasada 1)
                    Heap.Wr16(bp, (ushort)(Heap.Rd16(bp) & 0xEFFF));   // 21E9-21EC
                }
                bp = (ushort)(bp + (hdr & 0x7FF));                     // 21AC-21B0 / 21F0-21F4 (hdr = valor previo al handler)
                cx--;
            }
        }
        if ((Heap.Rd16(0) & 0x8000) != 0) { DispCx = 0; CallHandler(0); }   // 21F9-2207: bloque 0 al final (cx=0)
    }

    // Enganches de colisión de terreno de PlayerLogic (8A70 / 8BF8 con Load/Store de cs:2EA, 2EC, 41C5, 41C7, 41D3...). Devuelven ax.
    public Func<ushort, short>? TileWall8A70, Ground8BF8;

    // Enganche del handler del jugador (es:[bp+6] = BF4D); lo instala PlayerLogic.
    public Action<ushort>? PlayerHandler;

    void CallHandler(ushort off)
    {
        ushort h = Heap.Rd16(off + 6);                                 // call es:[bp+6]
        ushort prevEnt = CurEnt; CurEnt = (ushort)(off + 1);
        try { CallHandlerSwitch(h, off); } finally { CurEnt = prevEnt; }
    }

    void CallHandlerSwitch(ushort h, ushort off)
    {
        switch (h)
        {
            case 0x99E7: CameraSprite_99E7(new Entity(Heap, off)); break;
            case 0x950C: ScrollingSprite_950C(new Entity(Heap, off)); break;
            case 0xAC55: Update80_AC55(new Entity(Heap, off)); break;
            case 0xAAA9: Update86_AAA9(new Entity(Heap, off)); break;
            case 0x9880: ScreenWindowHandler_9880(new Entity(Heap, off)); break;
            case 0x954E: ScrollingSpriteFlip_954E(new Entity(Heap, off)); break;
            case 0x9246: DebrisHandler_9246(new Entity(Heap, off)); break;
            case 0x8FBE: PlayerShot_8FBE(new Entity(Heap, off)); break;
            case 0xA359: UpdateTypeA359(new Entity(Heap, off)); break;
            case 0xA8EA: Update62_A8EA(new Entity(Heap, off)); break;
            case 0xA824: UpdateTypeA824(new Entity(Heap, off)); break;
            case 0xA560: UpdateType4_A560(new Entity(Heap, off)); break;
            case 0xA40A: UpdateType14_A40A(new Entity(Heap, off)); break;
            case 0xBE26: UpdateType14_15_63_BE26(new Entity(Heap, off)); break;
            case 0xBE42: UpdateType14_15_63_BE42(new Entity(Heap, off)); break;
            case 0xB420: UpdatePlatform_B420(new Entity(Heap, off)); break;
            case 0xCC6F: DeathTimer_CC6F(new Entity(Heap, off)); break;
            case 0xBF4D:                                               // FUNC_PlayerUpdate_BF4D (PlayerLogic)
                if (PlayerHandler != null) PlayerHandler(off); else Unported.Add(h);
                break;
            case 0x9FE2: case 0x4541: DyingPlayer_9FE2(new Entity(Heap, off)); break;   // 4541-457A es byte a byte igual que 9FE2 (observed)
            case 0x47C6: TimeBonus_47C6(new Entity(Heap, off)); break;
            case 0x48C5: FollowPlayerIcon_48C5(new Entity(Heap, off)); break;
            case 0x48F4: ExtraLifeItem_48F4(new Entity(Heap, off)); break;
            case 0x49A1: Sparkle_49A1(new Entity(Heap, off)); break;
            case 0x4A07: LetterScatter_4A07(new Entity(Heap, off)); break;
            case 0x457B: FireworkSpawner_457B(new Entity(Heap, off)); break;
            case 0x45AD: CreditsText_45AD(new Entity(Heap, off)); break;
            case 0x46F6: ContinueStored_46F6(new Entity(Heap, off)); break;
            case 0x9772: FireWait_9772(new Entity(Heap, off)); break;   // jugador en la animacion de muerte / fin de tiempo (9DA8)
            case 0x2268: case 0x2265: break;                           // stubs
            default: if (CallHandlerLevels(h, off)) break; if (ExtHandler == null || !ExtHandler(h, off)) Unported.Add(h); break;
        }
    }

    // Enganche de handlers externos (escena del menu: 2D38/2CF9/2D6F). Devuelve true si lo atiende.
    public Func<ushort, ushort, bool>? ExtHandler;
    public void Queue9A7F(ushort ax) => QueueSprite_9A7F(ax);
    public void PathMove7512(Entity e) => EntityPathMove_7512(e);

    // WIDESCREEN (no esta en el original): px extra a la derecha del borde derecho de la ventana de 9903 (= 2*WideExtra; el dibujo ancho agrega todo el ancho a la derecha). 0 = original.
    public int WideRight, WideLeft;   // WideLeft: px extra a la izquierda (final de nivel en WIDESCREEN); 0 = original
    // FUNC_InScreenWindow_9903 (cs:9903-994E). w/h = ventana (cs:41C5 / cs:41C7). true = dentro.
    bool InScreenWindow_9903(short w, short h)
    {
        int ax = (short)(Cam744 - w);
        if ((short)G2EA < ax - WideLeft) return false;
        ax = (short)(ax + 0x120 + w + w + WideRight);
        if ((short)G2EA > ax) return false;
        ax = (short)(Cam746 - h);
        if ((short)G2EC < ax) return false;
        ax = (short)(ax + 0xA0 + h + h);
        return (short)G2EC <= ax;
    }

    // FUNC_EntityScreenWindowHandler_9880 (cs:9880-98C2): ventana 0x64 x 0x40. Devuelve true si sigue en pantalla.
    bool ScreenWindowHandler_9880(Entity e)
    {
        G2EA = e.X; G2EC = e.Y;                                         // 9880-988C
        G41C5 = 0x64; G41C7 = 0x40;                                     // 9890, 9897
        if (InScreenWindow_9903(0x64, 0x40)) return true;               // 989E-98A1
        ReleaseEntity_9860(e);
        return false;
    }

    // FUNC_OnScreenWindow_9812 (cs:9812-987F): ventana 0x78 x 0x40. true = dentro (ZF=0).
    // Fuera: si e.W0C & 0x200, reubica (2EA/2EC = e+12/14, e.X/Y = idem, handler = 9880, e.W0C = 0); si no, libera.
    bool OnScreenWindow_9812(Entity e) => OnScreenWindow_9818(e, 0x78, 0x40);   // 9812-9815: cx=0x78, dx=0x40

    // Cuerpo 9818-987F con ventana cx/dx de entrada (980A: cx=0x8C, dx=0x50 -> 9818).
    bool OnScreenWindow_9818(Entity e, short cx, short dx)
    {
        G41C5 = (ushort)cx; G41C7 = (ushort)dx;                         // 9818-981D
        if (InScreenWindow_9903(cx, dx)) return true;                   // 9822-9825
        if ((e.W(0x0C) & 0x200) != 0)                                   // 9827-982E
        {
            G2EA = e.W(0x12); G2EC = e.W(0x14);                         // 9830-983C
            e.X = G2EA; e.Y = G2EC;                                     // 9840-984C
            e.Handler = 0x9880;                                         // 9850-9853
            e.SetW(0x0C, 0);                                            // 9857-9859
            return false;
        }
        ReleaseEntity_9860(e);                                          // 9860-987A
        return false;
    }

    // Rama de liberación 9860-987F (seg714[+4+1]=0 portado 2026-10-23, observed).
    // 9860-9872 (observed): si +4 != 0, byte [seg714 + (+4) + 1] = 0 (la entrada podra volver a generarse); luego 213F. 2171 = ret.
    void ReleaseEntity_9860(Entity e)
    {
        ushort slot = e.W(0x04);
        if (slot != 0 && Seg714 != null && slot + 1 < Seg714.Length) Seg714[slot + 1] = 0;
        Heap.Free(e.Off);
    }

    // FUNC_EntityScrollingSprite_950C (cs:950C-954D). Handler de es:[di+6] = 950C (9611, 9635). Seg720 y 714 pendientes.
    public void ScrollingSprite_950C(Entity e)
    {
        G2EA = e.X; G2EC = e.Y;                                         // 950C-9518
        if (!OnScreenWindow_9812(e)) return;                            // 951C-951F
        if (e.Anim24 == 0) { EntityFree_213F(e); return; }              // 9521-9527 -> 9547
        EntityAdvanceAnim_72DD(e);                                      // 9529
        EntityPathMove_7512(e);                                         // 952C
        e.X = G2EA; e.Y = G2EC;                                         // 952F-953B
        QueueSprite_9A7F(e.Frame28);                                    // 953F-9543
    }

    // FUNC_DyingPlayer_9FE2 (cs:9FE2-A01B, observed): handler del jugador durante 9DA8. Avanza su animacion (72DD), movimiento (7512)
    // y deja el frame en cs:[4233] (bit15 = volteo [+2E]) para el dibujo del jugador (226B).
    void DyingPlayer_9FE2(Entity e)
    {
        G2EA = e.X; G2EC = e.Y;                                         // 9FE2-9FEE
        EntityAdvanceAnim_72DD(e);                                      // 9FF2
        EntityPathMove_7512(e);                                         // 9FF5
        e.X = G2EA; e.Y = G2EC;                                         // 9FF8-A004
        ushort ax = e.Frame28;                                          // A008
        if (e.Flip != 0) ax |= 0x8000;                                  // A00E-A014
        WrCs16(0x4233, ax);                                             // A017
    }

    // FUNC_EntityFree_213F (cs:213F-215F): ver EntityHeap.Free (ruta de error 2161 TODO).
    void EntityFree_213F(Entity e) { SignEnts.Remove((ushort)(e.Off + 1)); Heap.Free(e.Off); }
    public readonly Dictionary<ushort, int> SignEnts = new();   // WIDESCREEN (solo render): id (off+1, = QueuedSprite.Ent) -> grupo (0 = cartel de inicio 2384, 1 = bonus 7C5A, 2 = jaula 7C58, 3 = CONGRATULATIONS 7C92, 4 = letras de creditos 45AD, 5 = LEVEL COMPLETED 7C86, 6 = UNUSED TIME BONUS 7C88, 7 = COOLNESS BONUS 7C8A) de las entidades de carteles/mensajes; cada grupo se centra en la ventana al dibujar
    public void MarkSign(IEnumerable<Entity> ents, int group) { foreach (var e in ents) SignEnts[(ushort)(e.Off + 1)] = group; }   // WIDESCREEN (solo render): no afecta a la logica

    // FUNC_QueueSprite_9A7F (cs:9A7F-9AB4; bytes archivo 9C7F-9CB4 comparados, observed):
    //   06 53 57 | 2E 8E 06 1C 07 (es=cs:[71C]) | 2E 8B 3E 1F 42 (di=cs:[421F]) | AB (stosw ax) | 2E 8E 1E 20 07 (ds=cs:[720]) | 8B D8 81 E3 FF 07 (bx=ax&7FF) |
    //   33 C0 8A 07 AB (word [bx]) | 2E A1 EA 02 AB (cs:2EA) | 2E A1 EC 02 40 AB (cs:2EC+1) | 2E 89 3E 1F 42 (cs:[421F]=di) | 33 C0 48 AB (stosw 0xFFFF en di, sin avanzar) | 5F 5B 07 C3.
    // Cursor cs:[421F] = SpriteQueue.Count*8 (4 words/registro); el terminador 0xFFFF queda tras el ultimo registro y lo pisa el siguiente
    // registro (el cursor no lo salta), por eso la lista C# lo representa implicito (fin de lista). 9A4E pone cursor=0 y es:[0]=0xFFFF (= Clear()).
    public ushort Cursor421F => (ushort)(SpriteQueue.Count * 8);
    public const ushort QueueTerminator = 0xFFFF;                       // 9AAD-9AB0 (33 C0 48 AB)
    ushort CurEnt;   // entidad en despacho (CallHandler): solo para el id de emparejado de la cola (render)
    void QueueSprite_9A7F(ushort ax) => SpriteQueue.Add(new QueuedSprite(ax, Pal720[ax & 0x7FF], G2EA, (ushort)(G2EC + 1), CurEnt));   // 9A8D-9A9A: al = seg720[ax & 0x7FF]

    // Tabla cs:[720] (16A1-16BD, observed): registros (valor, pos) de words desde cs:4A9C hasta valor < 0; los bytes pos[k]..pos[k+1]-1 valen (valor << 4) & 0xFF (16C1-16D9: cuatro add ax,ax; rep stosb).
    // Es el sumando de paleta [30A] del sprite en 9B49. Fuera del relleno = 0 (hypothesis: la memoria asignada no se lee mas alla en el nivel 0).
    public readonly byte[] Pal720 = new byte[0x800];
    void BuildPal720()
    {
        int si = 0x4A9C, di = 0;
        for (;;)
        {
            short val = (short)Rd16(si); si += 2;                       // 16C1 lodsw; jns
            if (val < 0) break;
            int cnt = Rd16(si + 4) - Rd16(si); si += 2;                 // 16CF-16D4
            byte b = (byte)(val << 4);
            for (int i = 0; i < cnt && di < Pal720.Length; i++) Pal720[di++] = b;
        }
    }

    // FUNC_EntityPathMove_7512 (cs:7512-75DE). Port completo del C verificado; tabla 75A1 con 4 entradas.
    void EntityPathMove_7512(Entity e)
    {
        ushort di = e.Field34;                                  // 7512-751A
        if (di == 0) return;
        for (int guard = 0; guard < 4096; guard++)
        {
            byte dl = zx[di + Entities.CsToFile]; di++;         // 751C-751F
            if (dl == 0x85)                                     // 7520
            {
                sbyte b = (sbyte)zx[di + Entities.CsToFile]; di++;   // 7576-7579
                if (b < 0)                                      // 757C
                {
                    ushort cnt = (ushort)(sbyte)(byte)(-b);     // 757E neg dl; cbw
                    G41C5 = cnt;                                // 7583
                    e.Counter38 = cnt;                          // 7588
                    e.Field34 = di;                             // 758C
                    continue;                                   // 7590
                }
                switch (b)                                      // 7592-759F
                {
                    case 0: e.Field34 = 0; return;              // 75A9-75AF
                    case 1: di = Rd16(di); continue;            // 75B1-75B4
                    case 2: e.W36 = Rd16(di); di += 2; continue;   // 75B7-75C1
                    case 3:                                     // 75C4-75DC
                        {
                            ushort c = e.W36;
                            if (c != 0)
                            {
                                c--; e.W36 = c;
                                if (c != 0) { di = Rd16(di); continue; }   // 75D3-75D6
                            }
                            di += 2; continue;                  // 75D9-75DC
                        }
                    default: return;                            // hypothesis: fuera de tabla, no ocurre
                }
            }
            byte dh = zx[di + Entities.CsToFile]; di++;        // 7525-7528
            ushort c38 = e.Counter38;
            short dx = (sbyte)dl, dy = (sbyte)dh;               // 7544-7546 / 7550-7552 cbw
            if (c38 == 0) e.Field34 = di;                       // 7538
            else
            {
                c38--; e.Counter38 = c38;                       // 7531-7532
                if (c38 == 0) e.Field34 = di;                   // 7536
            }
            G2EA = (ushort)(e.Flip != 0 ? G2EA - dx : G2EA + dx);   // 7547 sub / 7560 add
            G41C5 = (ushort)dx;                                 // 754C / 7565
            G2EC = (ushort)(G2EC + dy);                         // 7553 / 756C
            G41C7 = (ushort)dy;                                 // 7558 / 7571
            return;
        }
    }

    // FUNC_EntityAdvanceAnim_72DD (cs:72DD-7362 + tabla 7363 + handlers 738B-7510). Núcleo (temporizador, cuadros, comandos
    // sin dependencias externas). Port del C verificado; las dependencias no decompiladas quedan como TODO.
    // FUNC_EntityDebrisHandler_9246 (cs:9246-92C6; COMPLETA observed, zx_dis.txt:14815-14856). Handler de las entidades de 6F5E.
    // vx = es:[+3A] limitada a [-8,8]; vy = es:[+3C] con el quirk de SF (SF de cmp sobre vx): SF=1 -> max(vy,-12), SF=0 -> min(vy,12).
    // Los valores sin limitar se guardan; se suma +2 de gravedad a +3C (sin limitar).
    void DebrisHandler_9246(Entity e)
    {
        G2EA = e.X; G2EC = e.Y;                                         // 9246-924E
        if (!OnScreenWindow_9812(e)) return;                            // 9259
        short vx = (short)e.W(0x3A);
        short vy = (short)e.W(0x3C);
        short vxL = Math.Clamp(vx, (short)-8, (short)8);
        bool sf = vx < 0 ? vx < -8 : vx < 8;                            // SF del cmp sobre vx (quirk 9275-9279)
        short vyL = sf ? Math.Max(vy, (short)-12) : Math.Min(vy, (short)12);
        G2EA = (ushort)(G2EA + vxL);                                    // suma limitada
        G2EC = (ushort)(G2EC + vyL);
        e.SetW(0x3C, (ushort)(vy + 2));                                 // 9297-929A gravedad sobre el vy sin limitar
        EntityAdvanceAnim_72DD(e);                                      // 929E
        e.X = G2EA; e.Y = G2EC;
        QueueSprite_9A7F((ushort)(e.Frame28 | (vx < 0 ? 0x8000 : 0)));  // flip si vx < 0
    }

    // Despacho de una entrada del barrido (ObjectTable.Sweep). Tipos 8/10/12 (word[A1C8+tipo] = BBFB/BBFD/BC0B; el tipo es byte offset, corregido 2026-10-23: antes 4/5/6) según dificultad
    // (cs:[41D7]: 0 easy, 1 norm, 2 hard). Umbral: BBFD=1, BC0B=2; si la dificultad es menor, la entrada se anula ([si+2]=0).
    // Otros tipos: sin portar (se registran en UnportedTypes).
    public readonly HashSet<int> UnportedTypes = new();
    public int Difficulty41D7 = 1;                                  // hypothesis de arranque: norm (dificultad real = menú)
    public void SpawnObjectEntry(byte[] table, int entry, int type, int px, int py)
    {
        G2EA = (ushort)px; G2EC = (ushort)py;
        switch (type)
        {
            case 8:                                                 // A1C8+8 -> BBFB: sin comprobación
                SpawnType4to6_BC19(0xBBFB, (ushort)entry); break;
            case 10:                                                // A1C8+10 -> BBFD: umbral 1
                if (Difficulty41D7 < 1) { table[entry + 2] = 0; table[entry + 3] = 0; }
                else SpawnType4to6_BC19(0xBBFD, (ushort)entry);
                break;
            case 12:                                                // A1C8+12 -> BC0B: umbral 2
                if (Difficulty41D7 < 2) { table[entry + 2] = 0; table[entry + 3] = 0; }
                else SpawnType4to6_BC19(0xBC0B, (ushort)entry);
                break;
            case 28:                                                // A1C8+28 -> BB0F: bx = 6852
                SpawnType14_15_63_Body_BB28(0xBB0F, (ushort)entry, 0x6852); break;
            case 30:                                                // A1C8+30 -> BB14: bx = 6864
                SpawnType14_15_63_Body_BB28(0xBB14, (ushort)entry, 0x6864); break;
            case 126:                                               // A1C8+126 -> BB19: g2EA-=2, g2EC-=1; bx = 6840
                G2EA = (ushort)(G2EA - 2); G2EC = (ushort)(G2EC - 1);
                SpawnType14_15_63_Body_BB28(0xBB19, (ushort)entry, 0x6840); break;
            case 66:                                                // A9D7: jmp A9F5 (sin umbral)
                SpawnType66_A9F5(0xA9D7, (ushort)entry); break;
            case 84:                                                // AA36: jmp AA54 (sin umbral; observed 2 bytes EB 1C)
                SpawnType86_88_AA54(0xAA36, (ushort)entry); break;
            case 86:                                                // AA38: umbral 1 -> AA54
                if (Difficulty41D7 < 1) { table[entry + 2] = 0; table[entry + 3] = 0; }
                else SpawnType86_88_AA54(0xAA38, (ushort)entry);
                break;
            case 88:                                                // AA46: umbral 2 -> AA54
                if (Difficulty41D7 < 2) { table[entry + 2] = 0; table[entry + 3] = 0; }
                else SpawnType86_88_AA54(0xAA46, (ushort)entry);
                break;
            case 80:                                                // AC0A: umbral 1 -> AC26
                if (Difficulty41D7 < 1) { table[entry + 2] = 0; table[entry + 3] = 0; }
                else SpawnType80_AC26(0xAC0A, (ushort)entry);
                break;
            case 278:                                               // A870: bx=5C04, dx=781E -> A87E
                SpawnType278_A87E(0xA870, (ushort)entry, 0x5C04, 0x781E); break;
            // Tipos pendientes de 2026-10-23 (tipo = byte offset en A1C8; observed en bytes de zx.bum+0x200).
            case 56:                                                // A71E: jmp A73C (sin umbral)
                SpawnType56_A73C(0xA71E, (ushort)entry); break;
            case 62:                                                // A8BB: sin umbral
                SpawnType62_A8BB(0xA8BB, (ushort)entry); break;
            case 70:                                                // A9E7: umbral 2 -> A9F5 (cuerpo del tipo 66)
                if (Difficulty41D7 < 2) { table[entry + 2] = 0; table[entry + 3] = 0; }
                else SpawnType66_A9F5(0xA9E7, (ushort)entry);
                break;
            case 82:                                                // AC18: umbral 2 -> AC26 (cuerpo del tipo 80)
                if (Difficulty41D7 < 2) { table[entry + 2] = 0; table[entry + 3] = 0; }
                else SpawnType80_AC26(0xAC18, (ushort)entry);
                break;
            case 110:                                               // A331: dx=92E8, bx=59EA -> A337
                SpawnTypeA337(0xA331, (ushort)entry, 0x59EA, 0x92E8); break;
            case 280:                                               // A31A: bx=5A3C, dx=935B -> A337
                SpawnTypeA337(0xA31A, (ushort)entry, 0x5A3C, 0x935B); break;
            case 254:                                               // A860: bx=5BF2, dx=77EA -> A87E
                SpawnType278_A87E(0xA860, (ushort)entry, 0x5BF2, 0x77EA); break;
            case 156:                                               // A7B4: si dificultad==0 ret (SIN anular la entrada); si no -> A7BD
                if (Difficulty41D7 != 0) SpawnTypePair_A7BD(0xA7B4, (ushort)entry);
                break;
            case 166:                                               // A7A3: genera si cs:[41D9]!=0 o dificultad==0; si no ret (sin anular)
                if (RdCs(0x41D9) != 0 || Difficulty41D7 == 0) SpawnTypePair_A7BD(0xA7A3, (ushort)entry);
                break;
            case 72:                                                // B4F3: sin umbral -> B511 (observed)
                SpawnType72_B511(0xB4F3, (ushort)entry); break;
            case 74:                                                // B4F5: umbral 1 -> B511
                if (Difficulty41D7 < 1) { table[entry + 2] = 0; table[entry + 3] = 0; }
                else SpawnType72_B511(0xB4F5, (ushort)entry);
                break;
            case 76:                                                // B503: umbral 2 -> B511
                if (Difficulty41D7 < 2) { table[entry + 2] = 0; table[entry + 3] = 0; }
                else SpawnType72_B511(0xB503, (ushort)entry);
                break;
            case 198:                                               // B2A2: sin umbral -> B2C0 (plataforma, observed)
                SpawnPlatform_B420(0xB2A2, (ushort)entry, 0x62F6, 0x62BC, -40, 12, 0x4C); break;
            case 200:                                               // B2A4: umbral 1 -> B2C0
                if (Difficulty41D7 < 1) { table[entry + 2] = 0; table[entry + 3] = 0; }
                else SpawnPlatform_B420(0xB2A4, (ushort)entry, 0x62F6, 0x62BC, -40, 12, 0x4C);
                break;
            case 202:                                               // B2B2: umbral 2 -> B2C0
                if (Difficulty41D7 < 2) { table[entry + 2] = 0; table[entry + 3] = 0; }
                else SpawnPlatform_B420(0xB2B2, (ushort)entry, 0x62F6, 0x62BC, -40, 12, 0x4C);
                break;
            case 18:                                                // B322: dx=0 (plataforma, anim 6330, caja (-36,-2,+70,+16), observed)
                SpawnPlatform_B420(0xB322, (ushort)entry, 0x6330, 0x6330, -36, -2, 0x46); break;
            case 16:                                                // B388: dx=FFFF (+2E=FF) -> B38B (plataforma grande invertida, observed)
                SpawnPlatform_B420(0xB388, (ushort)entry, 0x621E, 0x621E, -32, -10, 0x44, true); break;
            case 300:                                               // B519: jmp B537 (sin umbral, sin +0x10)
                SpawnTypeB537(0xB519, (ushort)entry); break;
            case 302:                                               // B51B: umbral 1 -> B537
                if (Difficulty41D7 < 1) { table[entry + 2] = 0; table[entry + 3] = 0; }
                else SpawnTypeB537(0xB51B, (ushort)entry);
                break;
            case 304:                                               // B529: umbral 2 -> B537
                if (Difficulty41D7 < 2) { table[entry + 2] = 0; table[entry + 3] = 0; }
                else SpawnTypeB537(0xB529, (ushort)entry);
                break;
            case 268:                                               // B384: dx=0 -> B38B (plataforma grande, observed)
                SpawnPlatform_B420(0xB384, (ushort)entry, 0x621E, 0x621E, -32, -10, 0x44); break;
            case 4:                                                 // A1C8+4 -> A513 (observed word en zx.bum+0xA3CC)
                SpawnType4_A513(0xA513, (ushort)entry); break;
            case 6:                                                 // A1C8+6 -> A312: bx=59EA, dx=934E -> A337
                SpawnTypeA337(0xA312, (ushort)entry, 0x59EA, 0x934E); break;
            case 14:                                                // A1C8+14 -> A3BD (dx=0)
                SpawnType14_A3BD(0xA3BD, (ushort)entry); break;
            default: if (!SpawnObjectEntryLevels(table, entry, type)) UnportedTypes.Add(type); break;   // tipos de los niveles 1..10 (EntityUpdateLevels.cs)
        }
    }

    // FUNC_Spawn_Type4_A513 (cs:A513-A55F; COMPLETA observed). Entidad 0x44; 767E(76A0); update A560 (SIN portar: usa 97CF + C3AC jugador),
    // +A=A60D (golpe, SIN portar), +C=2000, +42=+3C=0, +3A=-10, +3E=0x18, +40=0x14, anim 5A82.
    ushort SpawnType4_A513(ushort ax, ushort si)
    {
        ushort di = Heap.AllocBlock(0x44);                          // A513-A519
        Heap.InitDefaults(di, ax, G2EA, G2EC);                      // A51C
        Heap.Wr16(di + 0x04, si); Heap.Wr16(di + 0x12, G2EA); Heap.Wr16(di + 0x14, G2EC);   // A51F (224E)
        Heap.SetField34(di, 0x76A0);                                // A522 (767E)
        Heap.Wr16(di + 0x0C, 0x2000);                               // A525
        Heap.Wr16(di + 0x06, 0xA560); Heap.Wr16(di + 0x0A, 0xA60D); // A52C-A536
        Heap.Wr16(di + 0x42, 0); Heap.Wr16(di + 0x3C, 0);           // A53A-A544
        Heap.Wr16(di + 0x3A, 0xFFF6); Heap.Wr16(di + 0x3E, 0x18); Heap.Wr16(di + 0x40, 0x14);   // A544-A555
        Heap.SetAnimClear(di, 0x5A82);                              // A559
        return di;                                                  // A55F
    }

    // FUNC_Spawn_Type14_A3BD (cs:A3BD-A409; COMPLETA observed). Entrada A3BD: dx=0 (A3C4 pone dx=0x200, otro tipo no portado). Entidad 0x44; 767E(76A0);
    // +C=dx, update A40A (SIN portar: 980A + 97CF + jugador), +42=0, +3A=-4, +3C=0x46, +3E=+40=0xA, anim 5A6C.
    ushort SpawnType14_A3BD(ushort ax, ushort si, ushort dx = 0, ushort path = 0x76A0)   // dx = 0x200 y path = bx por tipo en las entradas A386..A3B8 (nivel 10)
    {
        ushort di = Heap.AllocBlock(0x44);                          // A3C7-A3CA
        Heap.InitDefaults(di, ax, G2EA, G2EC);                      // A3CD
        Heap.Wr16(di + 0x04, si); Heap.Wr16(di + 0x12, G2EA); Heap.Wr16(di + 0x14, G2EC);   // A3D0 (224E)
        Heap.SetField34(di, path);                                  // A3D3 (767E)
        Heap.Wr16(di + 0x0C, dx);                                   // A3D6
        Heap.Wr16(di + 0x06, 0xA40A); Heap.Wr16(di + 0x42, 0);      // A3DA-A3E3
        Heap.Wr16(di + 0x3A, 0xFFFC); Heap.Wr16(di + 0x3C, 0x46);  // A3E7-A3F1
        Heap.Wr16(di + 0x3E, 0x0A); Heap.Wr16(di + 0x40, 0x0A);    // A3F5-A3FF
        Heap.SetAnimClear(di, 0x5A6C);                              // A403
        return di;                                                  // A409
    }

    // FUNC_Spawn_Type56_A73C (cs:A73C-A763; COMPLETA observed). Entidad 0x3A, update BE26, +8=A764 (contacto/recogida, SIN portar), +C=4000, anim 5D58.
    // Mismo grupo: 58 (A720, umbral 1) y 60 (A72E, umbral 2) entran por A73C (no portados: no listados).
    ushort SpawnType56_A73C(ushort ax, ushort si)
    {
        ushort di = Heap.AllocBlock(0x3A);                          // A73C-A73F
        Heap.InitDefaults(di, ax, G2EA, G2EC);                      // A742
        Heap.Wr16(di + 0x04, si); Heap.Wr16(di + 0x12, G2EA); Heap.Wr16(di + 0x14, G2EC);   // A745 (224E)
        Heap.Wr16(di + 0x06, 0xBE26); Heap.Wr16(di + 0x08, 0xA764); // A748-A752
        Heap.Wr16(di + 0x0C, 0x4000);                               // A756-A759
        Heap.SetAnimClear(di, 0x5D58);                              // A75D-A760
        return di;                                                  // A763
    }

    // FUNC_Spawn_Type62_A8BB (cs:A8BB-A8E9; COMPLETA observed). Entidad 0x3A; +10 += 0xC tras 224E (el origen +12/+14 no cambia); update A8EA, +8=A933 (SIN portar), +C=4000, anim 5C10.
    ushort SpawnType62_A8BB(ushort ax, ushort si)
    {
        ushort di = Heap.AllocBlock(0x3A);                          // A8BB-A8BE
        Heap.InitDefaults(di, ax, G2EA, G2EC);                      // A8C1
        Heap.Wr16(di + 0x04, si); Heap.Wr16(di + 0x12, G2EA); Heap.Wr16(di + 0x14, G2EC);   // A8C4 (224E)
        Heap.Wr16(di + 0x10, (ushort)(Heap.Rd16(di + 0x10) + 0x0C));// A8C7-A8CA
        Heap.Wr16(di + 0x06, 0xA8EA); Heap.Wr16(di + 0x08, 0xA933); // A8CE-A8D8
        Heap.Wr16(di + 0x0C, 0x4000);                               // A8DC-A8DF
        Heap.SetAnimClear(di, 0x5C10);                              // A8E3-A8E6
        return di;                                                  // A8E9
    }

    // FUNC_Spawn_TypeA337 (cs:A337-A358; COMPLETA observed; tipos 110 y 280). Entidad 0x3A, update A359, +8=dx (SIN portar), +C=4000, anim bx.
    ushort SpawnTypeA337(ushort ax, ushort si, ushort bx, ushort dx)
    {
        ushort di = Heap.AllocBlock(0x3A);                          // A337-A33A
        Heap.InitDefaults(di, ax, G2EA, G2EC);                      // A33D
        Heap.Wr16(di + 0x04, si); Heap.Wr16(di + 0x12, G2EA); Heap.Wr16(di + 0x14, G2EC);   // A340 (224E)
        Heap.Wr16(di + 0x06, 0xA359); Heap.Wr16(di + 0x08, dx);     // A343-A34A
        Heap.Wr16(di + 0x0C, 0x4000);                               // A34E-A351
        Heap.SetAnimClear(di, bx);                                  // A355
        return di;                                                  // A358
    }

    // FUNC_EntityUpdate_TypeA359 (cs:A359-A385, COMPLETA observed). Ventana 9812; dentro: 72DD, caja 9BD3(0xB9), +1E=FFFF, encola +28 (9A7F). No guarda +E/+10.
    void UpdateTypeA359(Entity e)
    {
        G2EA = e.X; G2EC = e.Y;                                     // A359-A365
        if (!OnScreenWindow_9812(e)) return;                        // A369
        EntityAdvanceAnim_72DD(e);                                  // A36E
        SpriteBox_9BD3(e, 0xB9);                                    // A371-A374
        e.SetW(0x1E, 0xFFFF);                                       // A377-A37A
        QueueSprite_9A7F(e.Frame28);                                // A37E-A382
    }

    // FUNC_PlayerHurt_C3AC (cs:C3AC-C406, COMPLETA observed; C3A6 = PlaySound(8) + esta; igual que PlayerLogic.StartJump sin sonido).
    // p = entidad del jugador (bp). Limpia banderas, +3E=1 (o 0x2A y +52=0 si [41CD]&0xC != 0xC), anim 7651(bx=0). Devuelve 0.
    short PlayerHurt_C3AC(ushort p)
    {
        foreach (int o in new[] { 0x5E, 0x59, 0x58, 0x5A, 0x51, 0x5F, 0x60, 0x62, 0x64, 0x53 }) Heap.WrB(p + o, 0);   // C3AE-C3D2
        Heap.WrB(p + 0x56, 0xFF); Heap.WrB(p + 0x52, 0xFF);                // C3D6-C3DB (ax=FFFF tras dec)
        Heap.Wr16(p + 0x3E, 1);                                            // C3DF-C3E2
        if ((RdCs(0x41CD) & 0xC) != 0xC) { Heap.Wr16(p + 0x3E, 0x2A); Heap.WrB(p + 0x52, 0); }   // C3E6-C3FB
        SetEntityAnim_7651(new Entity(Heap, p), 0);                        // C3FF-C401
        return 0;
    }

    // FUNC_EntityUpdate_Type4_A560 (cs:A560-A60C, COMPLETA observed; spawn A513, golpe A60D). Ventana 9812; 7512; guarda +E/+10.
    // Si +42==0 y el jugador (cs:[41DF]) tiene +60==0 y +5F==0: caja = pos + (+3A,+3C), tam (+3E,+40); solape 97CF==0 -> daño C3AC al jugador,
    // jugador +52=0, +3E=0x7C, anim 4FE6 (761C); propia anim 5AA4 (7651). Siempre: 72DD y encola +28 (9A7F).
    void UpdateType4_A560(Entity e)
    {
        G2EA = e.X; G2EC = e.Y;                                         // A560-A56C
        if (!OnScreenWindow_9812(e)) return;                            // A570-A573
        EntityPathMove_7512(e);                                         // A577
        e.X = G2EA; e.Y = G2EC;                                         // A57A-A586
        if (e.W(0x42) == 0)                                             // A58A-A590
        {
            if (PlayerOff is not ushort di) Unported.Add(0xA560);       // sin jugador en el port (cs:[41DF])
            else if (Heap.RdB(di + 0x60) == 0 && Heap.RdB(di + 0x5F) == 0) // A597-A5A1
            {
                G2EA = (ushort)(G2EA + e.W(0x3A)); G2EC = (ushort)(G2EC + e.W(0x3C));   // A5A3-A5BA
                G41C5 = (ushort)(G2EA + e.W(0x3E)); G41C7 = (ushort)(G2EC + e.W(0x40)); // A5BF-A5CC
                if (ShotOverlap_97CF(di) == 0)                          // A5D1-A5D4
                {
                    PlayerHurt_C3AC(di);                                // A5D6-A5DC (bp=di)
                    Heap.WrB(di + 0x52, 0);                             // A5DD-A5DF
                    Heap.Wr16(di + 0x3E, 0x7C);                         // A5E3-A5E6
                    Heap.SetAnimClear(di, 0x4FE6);                      // A5EA-A5ED
                    SetEntityAnim_7651(e, 0x5AA4);                      // A5F0-A5F3
                }
            }
        }
        G2EA = e.X; G2EC = e.Y;                                         // A5F6-A602
        EntityAdvanceAnim_72DD(e);                                      // A606
        QueueSprite_9A7F(e.Frame28);                                    // A609
    }

    // FUNC_EntityUpdate_Type14_A40A (cs:A40A-A512, COMPLETA observed; spawn A3BD). Ventana 980A (0x8C x 0x50); 7512; guarda +E/+10.
    // Caja = pos + (+3A,+3C), tam (+3E,+40) vs jugador por 97CF. Con solape: si jugador +3E!=0 y +48<=0 (signo) -> sin contacto;
    // si jugador +5F!=0 -> (e+42==0 ? sin contacto : A4C2); si no, e+42==0 y jugador +60==0 -> jugador +3E=0,+53=0,+59=0,+5F=FF, anim 4F36,
    // e+42=FFFF, anim propia 5A66; A4C2: jugador +E/+10 = e.X/e.Y+0x31 (lo lleva encima). Sin contacto: si e+42!=0 -> e+42=0, anim 5A6C.
    void UpdateType14_A40A(Entity e)
    {
        G2EA = e.X; G2EC = e.Y;                                         // A40A-A416
        if (!OnScreenWindow_9818(e, 0x8C, 0x50)) return;                // A41A-A41D
        EntityPathMove_7512(e);                                         // A421
        e.X = G2EA; e.Y = G2EC;                                         // A424-A430
        G2EA = (ushort)(G2EA + e.W(0x3A)); G41C5 = (ushort)(G2EA + e.W(0x3E));   // A434-A444
        G2EC = (ushort)(G2EC + e.W(0x3C)); G41C7 = (ushort)(G2EC + e.W(0x40));   // A448-A458
        if (PlayerOff is not ushort di) { Unported.Add(0xA40A); }       // A45C (cs:[41DF])
        else
        {
            bool contact = false, carry = false;                        // carry = salto a A4C2
            if (ShotOverlap_97CF(di) == 0)                              // A461-A464
            {
                bool ok = Heap.Rd16(di + 0x3E) == 0 || (short)Heap.Rd16(di + 0x48) > 0;   // A46A-A478
                if (ok)
                {
                    if (Heap.RdB(di + 0x5F) != 0) { if (e.W(0x42) != 0) { contact = true; carry = true; } }   // A47C-A488
                    else if (e.W(0x42) == 0 && Heap.RdB(di + 0x60) == 0)  // A48C-A496
                    {
                        Heap.Wr16(di + 0x3E, 0); Heap.WrB(di + 0x53, 0); Heap.WrB(di + 0x59, 0); Heap.WrB(di + 0x5F, 0xFF);   // A498-A4A5
                        Heap.SetAnimClear(di, 0x4F36);                  // A4A9-A4AC
                        e.SetW(0x42, 0xFFFF); SetEntityAnim_7651(e, 0x5A66);   // A4B1-A4BF (+42 es 0 aqui)
                        contact = true; carry = true;
                    }
                }
            }
            if (contact && carry)                                       // A4C2-A4E8
            {
                Heap.Wr16(di + 0x0E, e.X); Heap.Wr16(di + 0x10, (ushort)(e.Y + 0x31));
            }
            else if (e.W(0x42) != 0) { e.SetW(0x42, 0); SetEntityAnim_7651(e, 0x5A6C); }   // A4EA-A4F9
        }
        G2EA = e.X; G2EC = e.Y;                                         // A4FC-A508
        EntityAdvanceAnim_72DD(e);                                      // A50C
        QueueSprite_9A7F(e.Frame28);                                    // A50F
    }

    // FUNC_Spawn_TypePair_A7BD (cs:A7BD-A809; COMPLETA observed; tipos 156 y 166). Dos entidades 0x3A:
    //  1) update BE26, +A=A80A (golpe), +C=2000, anim 5BB0.
    //  2) G2EC -= 0xA antes de 220A/224E; update A824, anim 5C0A, 767E(bx=77D0). Ambas con ax = direccion de entrada.
    ushort SpawnTypePair_A7BD(ushort ax, ushort si)
    {
        ushort di = Heap.AllocBlock(0x3A);                          // A7BD-A7C0
        Heap.InitDefaults(di, ax, G2EA, G2EC);                      // A7C3
        Heap.Wr16(di + 0x04, si); Heap.Wr16(di + 0x12, G2EA); Heap.Wr16(di + 0x14, G2EC);   // A7C6 (224E)
        Heap.Wr16(di + 0x06, 0xBE26); Heap.Wr16(di + 0x0A, 0xA80A); // A7C9-A7D3
        Heap.Wr16(di + 0x0C, 0x2000);                               // A7D7-A7DA
        Heap.SetAnimClear(di, 0x5BB0);                              // A7DE-A7E1
        ushort d2 = Heap.AllocBlock(0x3A);                          // A7E4-A7E7
        G2EC = (ushort)(G2EC - 0x0A);                               // A7EA
        Heap.InitDefaults(d2, ax, G2EA, G2EC);                      // A7F0
        Heap.Wr16(d2 + 0x04, si); Heap.Wr16(d2 + 0x12, G2EA); Heap.Wr16(d2 + 0x14, G2EC);  // A7F3 (224E)
        Heap.Wr16(d2 + 0x06, 0xA824);                               // A7F6-A7F9
        Heap.SetAnimClear(d2, 0x5C0A);                              // A7FD-A800
        Heap.SetField34(d2, 0x77D0);                                // A803-A806
        return d2;                                                  // A809
    }

    // FUNC_EntityUpdate_Type62_A8EA (cs:A8EA-A932, COMPLETA observed). Ventana 9812; dentro: 72DD, 7512, guarda +E/+10, encola +28 (9A7F);
    // luego en el origen (+12/+14) encola el sprite 0xCB (9A7F).
    void Update62_A8EA(Entity e)
    {
        G2EA = e.X; G2EC = e.Y;                                     // A8EA-A8F6
        if (!OnScreenWindow_9812(e)) return;                        // A8FA
        EntityAdvanceAnim_72DD(e);                                  // A8FF
        EntityPathMove_7512(e);                                     // A902
        e.X = G2EA; e.Y = G2EC;                                     // A905-A911
        QueueSprite_9A7F(e.Frame28);                                // A915-A919
        G2EA = e.W(0x12); G2EC = e.W(0x14);                         // A91C-A928
        QueueSprite_9A7F(0xCB);                                     // A92C-A92F
    }

    // FUNC_EntityUpdate_TypeA824 (cs:A824-A85F, COMPLETA observed; hijo de 156/166). Ventana 9812; si cs:[41E1]!=0 no hace nada (ni dibuja);
    // si no: 72DD, 7512, guarda +E/+10, encola con flip (9A70).
    void UpdateTypeA824(Entity e)
    {
        G2EA = e.X; G2EC = e.Y;                                     // A824-A830
        if (!OnScreenWindow_9812(e)) return;                        // A834
        if (RdCs(0x41E1) != 0) return;                              // A839-A840
        EntityAdvanceAnim_72DD(e);                                  // A842
        EntityPathMove_7512(e);                                     // A845
        e.X = G2EA; e.Y = G2EC;                                     // A848-A854
        QueueSpriteFlip_9A70(e);                                    // A858-A85C
    }

    // FUNC_Hit_A80A (cs:A80A-A823, COMPLETA observed). cs:[41E1]==0 -> ax=1 (absorbe); si no: +C=0, 9952 (avanza cs:[4209]), ax=-1.
    short Hit_A80A(ushort di)
    {
        if (RdCs(0x41E1) == 0) return 1;                            // A80A-A816
        Heap.Wr16(di + 0x0C, 0);                                    // A817-A819
        Advance4209_9952();                                         // A81D
        return -1;                                                  // A820-A823
    }

    // FUNC_Advance4209_9952 (cs:9952-9970, COMPLETA observed): ax=[41D9]+1; si >=0xB: ax=0 y [4213]=FFFF; [4209]=ax; [41FD]=FFFF.
    void Advance4209_9952()
    {
        ushort ax = (ushort)(RdCs(0x41D9) + 1);
        if ((short)ax >= 0x0B) { ax = 0; WrCs(0x4213, 0xFFFF); }
        WrCs(0x4209, ax); WrCs(0x41FD, 0xFFFF);
    }

    // FUNC_Spawn_Type66_A9F5 (cs:A9F5-AA35; COMPLETA observed). Entidad 0x3A, update BE42.
    ushort SpawnType66_A9F5(ushort ax, ushort si)
    {
        ushort di = Heap.AllocBlock(0x3A);                          // A9F5-A9F8
        G2EA = (ushort)(G2EA - 8); G2EC = (ushort)(G2EC + 1);       // A9FB-AA01
        Heap.InitDefaults(di, ax, G2EA, G2EC);                      // AA06
        Heap.Wr16(di + 0x04, si); Heap.Wr16(di + 0x12, G2EA); Heap.Wr16(di + 0x14, G2EC);   // AA09 (224E)
        Heap.Wr16(di + 0x06, 0xBE42); Heap.Wr16(di + 0x0A, 0x915B); // AA0C-AA16
        Heap.Wr16(di + 0x08, 0x9649); Heap.Wr16(di + 0x0C, 0x6000); // AA1A-AA24
        Heap.Wr16(di + 0x20, 5);                                    // AA28-AA2B
        Heap.SetAnimClear(di, 0x5D98);                              // AA2F-AA32
        return di;                                                  // AA35
    }

    // FUNC_Spawn_Type86_88_AA54 (cs:AA54-AAA8; COMPLETA observed). Entidad 0x46; update AAA9 (sin portar: 8bf8/8a70/9bd3).
    ushort SpawnType86_88_AA54(ushort ax, ushort si)
    {
        ushort di = Heap.AllocBlock(0x46);                          // AA54-AA57
        Heap.InitDefaults(di, ax, G2EA, G2EC);                      // AA5A
        Heap.Wr16(di + 0x04, si); Heap.Wr16(di + 0x12, G2EA); Heap.Wr16(di + 0x14, G2EC);   // AA5D (224E)
        Heap.Wr16(di + 0x06, 0xAAA9); Heap.Wr16(di + 0x0A, 0xAB82); // AA60-AA6A
        Heap.Wr16(di + 0x08, 0x9649); Heap.Wr16(di + 0x0C, 0x6800); // AA6E-AA78
        Heap.Wr16(di + 0x20, 6);                                    // AA7C
        Heap.Wr16(di + 0x3C, 0x32); Heap.Wr16(di + 0x3A, 0x19);     // AA83-AA8C
        Heap.Wr16(di + 0x40, 3); Heap.Wr16(di + 0x3E, 0); Heap.Wr16(di + 0x42, 0xFFFF);    // AA90-AA9E
        Heap.SetAnimClear(di, 0x5E54);                              // AAA2-AAA5
        return di;                                                  // AAA8
    }

    // FUNC_Spawn_Type80_AC26 (cs:AC26-AC54; COMPLETA observed). Entidad 0x3A, update AC55, anim 5DEC.
    ushort SpawnType80_AC26(ushort ax, ushort si)
    {
        ushort di = Heap.AllocBlock(0x3A);                          // AC26-AC29
        Heap.InitDefaults(di, ax, G2EA, G2EC);                      // AC2C
        Heap.Wr16(di + 0x04, si); Heap.Wr16(di + 0x12, G2EA); Heap.Wr16(di + 0x14, G2EC);   // AC2F (224E)
        Heap.Wr16(di + 0x06, 0xAC55); Heap.Wr16(di + 0x0A, 0x915B); // AC32-AC3C
        Heap.Wr16(di + 0x08, 0x9620); Heap.Wr16(di + 0x0C, 0x6800); // AC40-AC4A
        Heap.SetAnimClear(di, 0x5DEC);                              // AC4E-AC51
        return di;                                                  // AC54
    }

    // FUNC_EntityUpdate_Type80_AC55 (cs:AC55-ACDD, un ret en ACDD; COMPLETA observed). Insecto perseguidor: en pasos pares de cs:[41E7]
    // se acerca 1 px por eje al jugador (x, y-0x20); sin ruta (+34==0) mira al jugador y carga la ruta 78B0.
    void Update80_AC55(Entity e)
    {
        G2EA = e.X; G2EC = e.Y;                                             // AC55-AC61
        if (!OnScreenWindow_9812(e)) return;                                // AC65 call 9812; je ACDD
        ushort cx = 0x78, dx = 0x40;                                        // 9818 deja cx=0x78, dx=0x40 (9903 los conserva)
        if ((RdCs(0x41E7) & 1) == 0)                                        // AC6A-AC71
        {
            if (PlayerOff is ushort p)
            {
                cx = Heap.Rd16(p + 0x0E); dx = (ushort)(Heap.Rd16(p + 0x10) - 0x20);   // AC73-AC80
                G2EA = (ushort)(cx < G2EA ? G2EA - 1 : G2EA + 1);           // AC83-AC91 (jb sin signo)
                G2EC = (ushort)(dx < G2EC ? G2EC - 1 : G2EC + 1);           // AC96-ACA4
            }
            else Unported.Add(0xAC55);                                      // sin jugador en el port
        }
        G41C5 = cx; G41C7 = dx;                                             // ACA9-ACAE
        if (e.Field34 == 0)                                                 // ACB3-ACB9
        {
            FaceTowardsPlayer_96CE(e);                                      // ACBB
            e.Field34 = 0x78B0; e.W36 = 0; e.Counter38 = 0;                 // ACBE-ACC1 (768F + 7693)
        }
        EntityAdvanceAnim_72DD(e);                                          // ACC4
        EntityPathMove_7512(e);                                             // ACC7
        e.X = G2EA; e.Y = G2EC;                                             // ACCA-ACD6
        QueueSpriteFlip_9A70(e);                                            // ACDA
    }

    // FUNC_Spawn_Type278_A87E (cs:A870-A899; COMPLETA observed). Entidad 0x3A, update 950C, anim 5C04, path 781E.
    ushort SpawnType278_A87E(ushort ax, ushort si, ushort bx, ushort dx)
    {
        ushort di = Heap.AllocBlock(0x3A);                          // A87E-A881
        Heap.InitDefaults(di, ax, G2EA, G2EC);                      // A884
        Heap.Wr16(di + 0x04, si); Heap.Wr16(di + 0x12, G2EA); Heap.Wr16(di + 0x14, G2EC);   // A887 (224E)
        Heap.Wr16(di + 0x06, 0x950C);                               // A88A-A88D
        Heap.SetAnimClear(di, bx);                                  // A891
        Heap.SetField34(di, dx);                                    // A894-A896
        return di;                                                  // A899
    }

    // FUNC_EntityUpdate_Type14_15_63_BE26 (cs:BE26-BE41; verificado por el engineer). Ventana 9812; si dentro: 72DD y 9A7F.
    public void UpdateType14_15_63_BE26(Entity e)
    {
        G2EA = e.X; G2EC = e.Y;                                     // BE26-BE32
        if (!OnScreenWindow_9812(e)) return;                        // BE36-BE39
        EntityAdvanceAnim_72DD(e);                                  // BE3B
        QueueSprite_9A7F(e.Frame28);                                // BE3E (ax = es:[bp+28], ver 72FC-7305)
    }

    // FUNC_EntityScrollingSpriteFlip_954E (cs:954E-958B; verificado por el engineer). Igual que 950C salvo la llamada final: 9A70 (flip).
    public void ScrollingSpriteFlip_954E(Entity e)
    {
        G2EA = e.X; G2EC = e.Y;                                     // 954E-955A
        if (!OnScreenWindow_9812(e)) return;                        // 9561
        if (e.Anim24 == 0) { EntityFree_213F(e); return; }          // 9565-9569 -> 9585
        EntityAdvanceAnim_72DD(e);                                  // 956B
        EntityPathMove_7512(e);                                     // 956E
        e.X = G2EA; e.Y = G2EC;                                     // reescritura de +0E/+10
        QueueSpriteFlip_9A70(e);                                    // 9581 (call 9A70)
    }

    // FUNC_QueueSpriteFlip_9A70 (cs:9A70-9A7E, COMPLETA observed): recarga ax = es:[bp+28]; si es:[bp+2E] != 0, ax ^= 0x8000; luego 9A7F.
    void QueueSpriteFlip_9A70(Entity e)
    {
        ushort ax = e.Frame28;
        if (e.Flip != 0) ax ^= 0x8000;                              // 9A76-9A7C
        QueueSprite_9A7F(ax);                                       // 9A7F
    }

    // FUNC_EntityUpdate_Type14_15_63_BE42 (cs:BE42-BE5D, COMPLETA observed): igual que BE26 pero dibuja con 9A70 (flip).
    public void UpdateType14_15_63_BE42(Entity e)
    {
        G2EA = e.X; G2EC = e.Y;                                     // BE42-BE4E
        if (!OnScreenWindow_9812(e)) return;                        // BE52-BE55
        EntityAdvanceAnim_72DD(e);                                  // BE57
        QueueSpriteFlip_9A70(e);                                    // BE5A
    }

    // FUNC_Spawn_Type72_B511 (cs:B4F3 -> B511-B56C; COMPLETA observed, zx.bum+0x200). 72 = B4F3 (sin umbral), 74 = B4F5 (umbral 1), 76 = B503 (umbral 2).
    // [2EC]+=0x10; entidad 0x3A; update BE42, golpe 915B, +8=9620, +C=6000, +20=5, anim 6290 (761C).
    ushort SpawnType72_B511(ushort ax, ushort si)
    {
        G2EC = (ushort)(G2EC + 0x10);                               // B511
        return SpawnTypeB537(ax, si);                               // B517 jmp B537
    }

    // FUNC_Spawn_TypeB537 (cs:B537-B56C): cuerpo comun. 300 = B519 (sin umbral, sin +0x10), 302 = B51B (umbral 1), 304 = B529 (umbral 2) entran aqui directamente.
    ushort SpawnTypeB537(ushort ax, ushort si)
    {
        ushort di = Heap.AllocBlock(0x3A);                          // B537-B53A
        Heap.InitDefaults(di, ax, G2EA, G2EC);                      // B53D
        Heap.Wr16(di + 0x04, si); Heap.Wr16(di + 0x12, G2EA); Heap.Wr16(di + 0x14, G2EC);   // B540 (224E)
        Heap.Wr16(di + 0x06, 0xBE42); Heap.Wr16(di + 0x0A, 0x915B); // B543-B54D
        Heap.Wr16(di + 0x08, 0x9620); Heap.Wr16(di + 0x0C, 0x6000); // B551-B55B
        Heap.Wr16(di + 0x20, 5);                                    // B55F-B562
        Heap.SetAnimClear(di, 0x6290);                              // B566-B569
        return di;
    }

    // FUNC_Spawn_PlatformB420 (cs:B2C0-B31E tipo 198/200/202 y B38B-B3EA tipo 268; COMPLETA observed, zx.bum+0x200). Plataforma solida.
    // Bloque de 0x58: entidad 0x3C + caja en +0x3C.. (desplazada: +42/+44 izq/arriba, +46/+48 der/abajo, +4A = arriba+2, +40 = mascara 0xF000, +3E = 1).
    // 20B4 pone el bit 0x4000 en la cabecera del bloque (lo busca 8BF8/SolidScan). dx de B384 (tipo 268) = byte +2E (0).
    // Cajas (ox,oy,w,h=16): 198/200/202 (-40,12,76) anim 62BC/62F6; 268 y 16 (-32,-10,68) anim 621E; 18 (-36,-2,70) anim 6330. +3A = FFFF (estado).
    ushort SpawnPlatform_B420(ushort ax, ushort si, ushort a54, ushort a56, short ox, short oy, short w, bool flip = false, ushort? anim = null)
    {
        ushort di = Heap.AllocBlock(0x58);                          // B2C0-B2C3 / B324-B327 / B38B-B38E
        Heap.InitDefaults(di, ax, G2EA, G2EC);                      // 220A
        if (flip) Heap.WrB(di + 0x2E, 0xFF);                        // B388: dx = FFFF -> [di+2E] = dl (tipo 16)
        Heap.Wr16(di + 0x04, si); Heap.Wr16(di + 0x12, G2EA); Heap.Wr16(di + 0x14, G2EC);   // 224E
        Heap.Wr16(di + 0x06, 0xB420);                               // B2CC / B334 / B39B
        Heap.Wr16(di + 0x54, a54); Heap.Wr16(di + 0x56, a56);       // B2D3-B2DD / B33B-B342 / B3A2-B3A9
        Heap.SetAnimClear(di, anim ?? a56);                         // 761C con bx = +56 (B732: bx = 63CA distinto de +56 = 0)
        Heap.Wr16(di + 0x3A, 0xFFFF);                               // B2E4-B2E7
        ushort sub = (ushort)(di + 0x3C);
        Heap.Wr16(sub + 0x10, (ushort)ox); Heap.Wr16(sub + 0x12, (ushort)oy);
        Heap.Wr16(sub + 0x14, (ushort)w); Heap.Wr16(sub + 0x16, 0x10);
        PlatformBox_B3EB(sub);                                      // B30A / B36F / B3D6
        Heap.Wr16(di, (ushort)(Heap.Rd16(di) | 0x4000));            // 20B4: cabecera del bloque principal
        Heap.Wr16(sub + 0x04, 0xF000); Heap.Wr16(sub + 0x02, 1);    // B310-B31A
        return di;
    }

    // FUNC_PlatformBox_B3EB (cs:B3EB-B41F): di = sub-bloque. [2EA]/[2EC] = posicion actual.
    void PlatformBox_B3EB(ushort di)
    {
        ushort cx = (ushort)(G2EA + Heap.Rd16(di + 0x10)), dx = (ushort)(G2EC + Heap.Rd16(di + 0x12));
        Heap.Wr16(di + 0x06, cx); Heap.Wr16(di + 0x08, dx);          // izq / arriba
        Heap.Wr16(di + 0x0E, (ushort)(dx + 2));                      // arriba+2
        cx = (ushort)(cx + Heap.Rd16(di + 0x14)); dx = (ushort)(dx + Heap.Rd16(di + 0x16));
        Heap.Wr16(di + 0x0A, cx); Heap.Wr16(di + 0x0C, dx);          // der / abajo
    }

    // FUNC_EntityUpdate_DeathTimer_CC6F (cs:CC6F-CC85; COMPLETA observed; spawn CC5A): +3A -= 1; si queda negativo: 213F (libera) y cs:[41FF] = FFFF (fin de vida).
    void DeathTimer_CC6F(Entity e)
    {
        e.SetW(0x3A, (ushort)(e.W(0x3A) - 1));                      // CC6F-CC72
        if ((short)e.W(0x3A) < 0)                                   // CC76 jns
        {
            Heap.Free(e.Off);                                       // CC78 (213F), CC7B (2171 = ret)
            WrCs(0x41FF, 0xFFFF);                                   // CC7E
        }
    }

    // FUNC_EntityUpdate_PlatformB420 (cs:B420-B4F2; COMPLETA observed). Ventana 9812; 72DD; 7512; caja = pos + offsets (B3EB).
    // Jugador (cs:[41DF]) con +3E==0 y (+10+0x18+0x1C, +E) dentro de la caja +42..+48: estado +3A FFFF->7FFF y anim +54; fuera: 7FFF->FFFF y anim +56.
    // Dibuja con 9AB5 en (+12,+14). Fuera de ventana: si +3A!=0 quita el bit 0x4000 (120C1).
    void UpdatePlatform_B420(Entity e)
    {
        G2EA = e.X; G2EC = e.Y;                                     // B420-B42C
        if (!OnScreenWindow_9812(e))                                // B430-B433
        {
            if (e.W(0x3A) != 0) Heap.Wr16(e.Off, (ushort)(Heap.Rd16(e.Off) & 0xBFFF));   // B4E2-B4EF (120C1)
            return;
        }
        EntityAdvanceAnim_72DD(e);                                  // B437
        EntityPathMove_7512(e);                                     // B43A
        e.X = G2EA; e.Y = G2EC;                                     // B43D-B449
        PlatformBox_B3EB((ushort)(e.Off + 0x3C));                   // B44D-B452
        bool inside = false;
        if (PlayerOff is ushort di)                                 // B455 (cs:[41DF])
        {
            if (Heap.Rd16(di + 0x3E) == 0)                          // B45C-B460
            {
                short dy = (short)(Heap.Rd16(di + 0x10) + Heap.Rd16(di + 0x18) + Heap.Rd16(di + 0x1C));   // B462-B46A
                short cx = (short)Heap.Rd16(di + 0x0E);             // B47A
                inside = !(dy < (short)e.W(0x44)) && !(dy > (short)e.W(0x48)) && !(cx < (short)e.W(0x42)) && !(cx > (short)e.W(0x46));
            }
        }
        else Unported.Add(0xB420);
        ushort bx = 0; bool anim = false;
        if (inside)
        {
            if (e.W(0x3A) == 0xFFFF) { e.SetW(0x3A, 0x7FFF); bx = e.W(0x54); anim = true; }   // B48A-B49E
        }
        else if (e.W(0x3A) == 0x7FFF) { e.SetW(0x3A, 0xFFFF); bx = e.W(0x56); anim = true; }  // B4A0-B4B0
        if (anim && bx != 0)                                        // B4B4-B4B6
        {
            SetEntityAnim_7651(e, bx);                              // B4B8
            EntityAdvanceAnim_72DD(e);                              // B4BB
            e.X = e.W(0x12); e.Y = e.W(0x14);                       // B4BE-B4CB
        }
        G2EA = e.W(0x12); G2EC = e.W(0x14);                         // B4CE-B4DA
        QueueSpriteBack_9AB5(e);                                    // B4DE
    }

    // FUNC_Spawn_Type14_15_63_Body_BB28 (cs:BB28-BB44; verificado en bytes por el engineer). Alta de entidad de 0x3A.
    // Orden: +0x10 a G2EC, luego 220A (defaults con G2EC ya cambiado), 224E (+4=si, +12/+14), +6=BE26, 761C con bx.
    ushort SpawnType14_15_63_Body_BB28(ushort ax, ushort si, ushort bx)
    {
        ushort di = Heap.AllocBlock(0x3A);                          // BB28-BB2B
        G2EC = (ushort)(G2EC + 0x10);                               // BB2E
        Heap.InitDefaults(di, ax, G2EA, G2EC);                      // BB34
        Heap.Wr16(di + 0x04, si); Heap.Wr16(di + 0x12, G2EA); Heap.Wr16(di + 0x14, G2EC);   // BB37 (224E)
        Heap.Wr16(di + 0x06, 0xBE26);                               // BB3A-BB3D (handler update sin analizar)
        Heap.SetAnimClear(di, bx);                                  // BB41
        return di;                                                  // BB44
    }

    // FUNC_Spawn_Type4to6_Body_BC19 (cs:BC19-BC62; COMPLETA observed por el engineer). Cuerpo común de los tipos 4..6.
    // Las entradas BBFB/BBFD/BC0B (dificultad) necesitan la tabla de objetos del nivel (cs:[714]): pendiente.
    public ushort SpawnType4to6_BC19(ushort ax, ushort si)
    {
        ushort di = Heap.AllocBlock(0x3C);                              // BC19-BC1C
        Heap.InitDefaults(di, ax, G2EA, G2EC);                          // BC1F
        Heap.Wr16(di + 0x04, si);                                       // 224E: es:[+4] = entrada de nivel
        Heap.Wr16(di + 0x12, G2EA); Heap.Wr16(di + 0x14, G2EC);         // 2253-225F
        Heap.Wr16(di + 0x06, 0xB5D5);                                   // BC25-BC28 (handler sin portar)
        Heap.Wr16(di + 0x0A, 0x915B);                                   // BC2C-BC2F
        Heap.Wr16(di + 0x08, 0x9620);                                   // BC33-BC36
        Heap.Wr16(di + 0x0C, 0x6200);                                   // BC3A-BC3D
        Heap.Wr16(di + 0x20, 0x0005);                                   // BC41-BC44
        Heap.Wr16(di + 0x3A, 0x6758);                                   // BC48-BC4B
        Heap.SetAnimClear(di, 0x673E);                                  // BC4F-BC52
        Heap.SetField34(di, 0x7A32);                                    // BC55-BC58
        Heap.Wr16(di + 0x32, 0x000A);                                   // BC5B-BC5E
        return di;                                                      // BC62
    }

    // FUNC_Script_CallRoutine_x (despacho de call dx, cs:73D3). Objetivos verificados sin portar: 96CE, 6F34, 6F5E,
    // 95D2 y stubs 958C..95CC. Se registran en Unported; los demás valores no hacen nada (default de la C = 0).
    // FUNC_Script_SpawnDebrisBurst_6F5E (cs:6F5E-6FDA; COMPLETA, cf0=0). 7 entidades de 3E con handler 9246.
    public void SpawnDebrisBurst_6F5E(bool cf0)
    {
        bool cf = cf0;
        for (int i = 0; i < 7; i++)
        {
            ushort s2EA = G2EA, s2EC = G2EC;                            // 6F62-6F6B
            G22C = 0x40;                                                // 6F6C
            ushort r1 = Random_F56D_CF(cf);                             // 6F73
            ushort v = (ushort)(G2EA + r1);                             // 6F76
            G2EA = (ushort)(v - 0x20); cf = v < 0x20;                   // 6F7B
            ushort r2 = Random_F56D_CF(cf);                             // 6F81
            G2EA = (ushort)((ushort)(G2EA + r2) - 0x20);                // 6F84-6F89
            ushort di = Heap.AllocBlock(0x3E);                          // 6F8F-6F92
            Heap.InitDefaults(di, r2, G2EA, G2EC);                      // 6F95
            Heap.Wr16(di + 6, 0x9246);                                  // 6F98-6F9B
            G22C = 0x10;                                                // 6F9F
            ushort r3 = Random_F56D_CF(false);                          // 6FA6
            Heap.Wr16(di + 0x3A, (ushort)(r3 - 8));                     // 6FA9-6FAC
            G22C = 0x0C;                                                // 6FB0
            ushort r4 = Random_F56D_CF(r3 < 8);                         // 6FB7
            Heap.Wr16(di + 0x3C, (ushort)(r4 - 0x10));                  // 6FBA-6FBD
            Heap.SetAnimClear(di, 0x6FDB);                              // 6FC1-6FC4
            G2EC = s2EC; G2EA = s2EA;                                   // 6FC7-6FCC
            cf = false;                                                 // CF=0 desde 761C
        }
        MarkSign(Entities.SpawnEntityList(zx, Heap, 0x7C86), 5);        // 6FD4-6FD7 (call 9972, "LEVEL COMPLETED"); WIDESCREEN (solo render): grupo 5 = cartel centrado en la ventana
    }

    // FUNC_Script_SpawnProjectile_95D2 (cs:95D2-9607; COMPLETA). Entidad 0x3A con handler 954E; flip copiado del padre.
    // ax/bx/dx: 95D2 llamado con 0,0,0; stubs 958C..95CC dan (bx,dx) fijos y saltan a 95D2 (ax=0, hypothesis).
    public void SpawnProjectile_95D2(Entity parent, ushort bx, ushort dx)
    {
        ushort di = Heap.AllocBlock(0x3A);                          // 95D2-95D5
        Heap.InitDefaults(di, 0, G2EA, G2EC);                       // 95D8
        Heap.Wr16(di + 0x06, 0x954E);                               // 95DB-95DE
        Heap.Wr16(di + 0x0A, 0x91BF);                               // 95E2-95E5
        Heap.Wr16(di + 0x08, 0x9620);                               // 95E9-95EC
        Heap.Wr16(di + 0x0C, 0x7800);                               // 95F0-95F3
        Heap.WrB(di + 0x2E, parent.Flip);                           // 95F7-95FB (flip del padre)
        Heap.SetAnimClear(di, bx);                                  // 95FF
        Heap.SetField34(di, dx);                                    // 9602-9604
    }

    static readonly Dictionary<ushort, (ushort Bx, ushort Dx)> ProjectileStubs = new()
    {
        [0x958C] = (0x6832, 0x7A28), [0x9594] = (0x67DC, 0x7A1A), [0x959C] = (0x6548, 0x79B0),
        [0x95A4] = (0x64C6, 0x7980), [0x95AC] = (0x61A8, 0x7958), [0x95B4] = (0x60CA, 0x7928),
        [0x95BC] = (0x60CA, 0x7922), [0x95C4] = (0x60F8, 0x7910), [0x95CC] = (0x5E1A, 0x7906),
    };

    // FUNC_Script_SpawnChild_6F34 (cs:6F34-6F5D; COMPLETA). Guarda 2EA/2EC; 2EA+=0x28, 2EC+=2; alta 9608(ax=2EC orig, 5D6E, 77C0); restaura.
    public void SpawnChild_6F34()
    {
        ushort s2EA = G2EA, s2EC = G2EC;                             // 6F34-6F39
        G2EA = (ushort)(G2EA + 0x28); G2EC = (ushort)(G2EC + 2);     // 6F3E, 6F44
        Heap.Spawn9608(s2EC, 0x5D6E, 0x77C0, G2EA, G2EC);            // 6F4A-6F50
        G2EC = s2EC; G2EA = s2EA;                                    // 6F58-6F5D
    }

    // FUNC_PlayerSpawn_BE5E (cs:BE5E-BF4C; COMPLETA observed por engineer). Alta de 0x66 bytes del jugador; PlayerOff = di (cs:[41DF]).
    // Posición inicial: cs:[41E3]/[41E5] (lo fija el nivel; aquí parámetro). Handler +6 = BF4D (update) sin portar.
    // bx de 761C = 5310, o 4EB6 si cs:[4229]!=0 (BEA6-BEB1, verificado en bytes). Pendiente: globales cs:[422B], [422F], [4233] no modelados.
    public ushort SpawnPlayer(ushort startX, ushort startY)
    {
        G2EA = startX; G2EC = startY;                               // BE5E-BE6E
        ushort di = Heap.AllocBlock(0x66);                          // BE6E-BE71 (cx=0x66)
        Heap.InitDefaults(di, G2EC, G2EA, G2EC);                    // BE74 (ax = cs:[2EC] preservado por 20CE)
        Heap.Wr16(di + 0x02, 3);                                    // BE77-BE7A
        PlayerOff = di;                                             // BE7E (cs:[41DF]=di)
        Heap.Wr16(di + 0x06, 0xBF4D);                               // BE83-BE86
        Heap.Wr16(di + 0x16, 0xFFF4);                               // BE8A-BE8D
        Heap.Wr16(di + 0x1A, 0x18);                                 // BE91
        Heap.Wr16(di + 0x18, 0xFFFF);                               // BE98
        Heap.Wr16(di + 0x1C, 0x20);                                 // BE9F
        Heap.SetAnimClear(di, RdCs(0x4229) != 0 ? (ushort)0x4EB6 : (ushort)0x5310);   // BEA6-BEB4: cmp cs:[4229],0 / je / mov bx,4EB6
        Heap.WrB(di + 0x50, 0xFF); Heap.WrB(di + 0x5D, 0xFF);       // BEB7-BEBE
        foreach (int o in new[] { 0x3A, 0x3C, 0x3E, 0x40, 0x42, 0x44, 0x46, 0x4A, 0x4C, 0x4E })
            Heap.Wr16(di + o, 0);                                   // BEC8-BED0 (+48 no se escribe)
        foreach (int o in new[] { 0x2E, 0x51, 0x52, 0x53, 0x54, 0x55, 0x56, 0x57, 0x58, 0x5B, 0x5C, 0x5F, 0x60, 0x61, 0x62, 0x63, 0x64, 0x59, 0x5E })
            Heap.WrB(di + o, 0);                                    // BEF0-BF38
        Heap.WrB(di + 0x5A, 0xFF);                                  // BF40-BF41
        return di;
    }

    // Posición del jugador: cs:[41DF] = offset de su entidad en el heap (lo fija el nivel; no portado todavía).
    public ushort? PlayerOff;

    // FUNC_EntityFaceTowardsPlayer_96CE (cs:96CE-96EB; COMPLETA). flip del padre = 0xFF si G2EA >= X del jugador (con signo), si no 0.
    public void FaceTowardsPlayer_96CE(Entity e)
    {
        if (PlayerOff is not ushort p) { Unported.Add(0x96CE); return; }   // sin jugador en el port: no se puede decidir el flip
        ushort x = Heap.Rd16(p + 0x0E);
        bool face = !((short)G2EA < (short)x);                      // 96DC-96E0 jl -> 96E5
        e.Flip = (byte)(face ? 0xFF : 0);                           // 96E5 mov [es:bp+2E],al
    }

    void CallRoutine_73D3(Entity e, ushort addr)
    {
        switch (addr)
        {
            case 0x6F5E: SpawnDebrisBurst_6F5E(false); break;
            case 0x95D2: SpawnProjectile_95D2(e, 0, 0); break;
            case 0x96CE: FaceTowardsPlayer_96CE(e); break;
            case 0x6F34: SpawnChild_6F34(); break;
            default:
                if (ProjectileStubs.TryGetValue(addr, out var s)) SpawnProjectile_95D2(e, s.Bx, s.Dx);
                break;
        }
    }

    // FUNC_EntityUpdate_Type86_AAA9 (cs:AAA9-AB81, un ret en AB81; COMPLETA observed). Enemigo caminante tipos 86/88.
    // Campos: +30/+31/+32 flags de la animacion (bytes), +3A contador, +3C periodo, +3E flag aire (0xFFFF = cayendo), +40 velocidad, +42 anim de caja (<0 = no), +44 anim de giro.
    // Nota: 980A = ventana 0x8C x 0x50 (OnScreenWindow_9818). 9AB5 equivale a 9A70 (flip + encolado; bytes comparados).
    void Update86_AAA9(Entity e)
    {
        ushort bp = e.Off;
        G2EA = e.X; G2EC = e.Y;                                             // AAA9-AAB5
        if (!OnScreenWindow_9818(e, 0x8C, 0x50)) return;                    // AAB9 call 980A; je AB81
        bool inBlock = e.B(0x30) != 0;                                      // AAC2 cmp [bp+30],0; je AB12
        bool forceTurn = false;                                             // true = entrada por AB5C jmp AAD4
        if (inBlock) EntityPathMove_7512(e);                                // AAC8
        for (;;)
        {
            if (inBlock)
            {
                bool doTurn = forceTurn;
                if (!doTurn)
                {
                    e.SetW(0x3A, (ushort)(e.W(0x3A) - 1));                  // AACB-AACE sub [bp+3A],1
                    doTurn = e.W(0x3A) == 0;                                // AAD2 jne AAFF
                }
                if (doTurn)
                {
                    e.SetW(0x3A, e.W(0x3C));                                // AAD4-AAD8
                    if (e.B(0x31) != 0) FaceTowardsPlayer_96CE(e);          // AADE-AAE4
                    else
                    {
                        if (e.B(0x32) != 0) SetEntityAnim_7651(e, e.W(0x44));   // AAE9-AAF5
                        e.Flip = (byte)(e.Flip ^ 0xFF);                     // AAF8-AAFB xor [bp+2E],al (al=FF)
                    }
                }
                short dx = (short)e.W(0x40);                                // AAFF
                if (e.Flip != 0) dx = (short)-dx;                           // AB05-AB0B
                G2EA = (ushort)(G2EA + dx);                                 // AB0D
            }
            EntityAdvanceAnim_72DD(e);                                      // AB12
            if ((short)e.W(0x42) >= 0) SpriteBox_9BD3(e, e.W(0x42));        // AB15-AB1D
            if (e.W(0x3E) != 0)                                             // AB22 cmp [bp+3E],0; je AB49
            {
                G41C5 = 0; G41C7 = 6; WrCs(0x41D3, 0x8000);                 // AB28-AB35
                if (Ground8BF8 == null) Unported.Add(0x8BF8);
                else if (Ground8BF8(bp) != 0) e.SetW(0x3E, 0);              // AB3C call 8BF8; je AB5F; si ax!=0 -> [3E]=0
                break;
            }
            WrCs(0x41D3, 0x8000);                                           // AB49
            if (TileWall8A70 == null) { Unported.Add(0x8A70); break; }
            if (TileWall8A70(bp) != 0) break;                               // AB50 call 8A70; jne AB5F
            e.SetW(0x3E, 0xFFFF);                                           // AB55-AB58
            inBlock = true; forceTurn = true;                               // AB5C jmp AAD4
        }
        e.X = G2EA; e.Y = G2EC;                                             // AB5F-AB6B
        if ((short)e.W(0x42) >= 0) SpriteBox_9BD3(e, e.Frame28);            // AB6F-AB7B
        QueueSpriteBack_9AB5(e);                                            // AB7E call 9AB5
    }

    // FUNC_QueueSprite_9AB5 (cs:9AB5-9AF9; COMPLETA, bytes comparados con 9A70+9A7F: mismos 54 bytes salvo seg [71E] (71C) y cursor cs:[4225] (421F), distinto de 9A70).
    // ax = es:[bp+28] ^ (flip ? 0x8000 : 0); encola en la lista 71E (se dibuja primero: 9AFA, 9B01-9B0F, luego 71C 9B20-9B25).
    void QueueSpriteBack_9AB5(Entity e)
    {
        ushort ax = e.Frame28;
        if (e.Flip != 0) ax ^= 0x8000;
        SpriteQueueBack.Add(new QueuedSprite(ax, Pal720[ax & 0x7FF], G2EA, (ushort)(G2EC + 1), CurEnt));
    }

    // FUNC_SetEntityAnim_7651 (cs:7651-767D, COMPLETA): +28,+2A,+2C=0; +2F..+32=0; +24=+26=bx.
    public void SetAnim7651(ushort off, ushort bx) => SetEntityAnim_7651(new Entity(Heap, off), bx);
    void SetEntityAnim_7651(Entity e, ushort bx)
    {
        e.SetW(0x28, 0); e.SetW(0x2A, 0); e.SetW(0x2C, 0);
        e.SetB(0x2F, 0); e.SetB(0x30, 0); e.SetB(0x31, 0); e.SetB(0x32, 0);
        e.SetW(0x24, bx); e.SetW(0x26, bx);
    }

    // FUNC_SpriteBox_9BD3x (cs:9BD3-9C4D): caja de sprite desde fram.dat (segmento cs:[706]); ver SpriteBox_9BD3.
    static byte[]? _fram;
    static byte[] Fram => _fram ??= LoadFram();
    static string OriginalDir() => GameFiles.Dir;   // Files junto al exe (o respaldo de desarrollo, ver GameFiles)
    static byte[] LoadFram() => File.ReadAllBytes(Path.Combine(OriginalDir(), "fram.dat"));

    // Tamanos (w, h) de los registros de sprite (cabecera de .xun/.xis: palabras en 6+6k, E621-E6BE movsw), indice relativo = id + 0x156 (DB98 suma ademas [316]).
    // Por [760] (modo de sprites de nivel, 117C): 20 comunes + ficheros de nivel de cs:0D05.
    static readonly Dictionary<int, List<(int W, int H)>> _spriteSizes = new();
    List<(int W, int H)> SpriteSizes()
    {
        int mode = (int)RdCs(0x760);
        if (_spriteSizes.TryGetValue(mode, out var cached)) return cached;
        var l = new List<(int, int)>();
        foreach (string name in SpriteBank.Files.Concat(SpriteBank.LevelFileNames(zx, mode)))
        {
            byte[] d = File.ReadAllBytes(Path.Combine(OriginalDir(), name));
            int count = d[2] | (d[3] << 8);
            for (int k = 0; k < count; k++) l.Add((d[6 + 6 * k] | (d[7 + 6 * k] << 8), d[8 + 6 * k] | (d[9 + 6 * k] << 8)));
        }
        return _spriteSizes[mode] = l;
    }

    // Alta de cajas de colision de frames en carga de nivel: 0FF2 call 9C4E (cx=0, dx=0xE6) y 0FF5 jmp 9C62 (cx,dx = cs:[A04E+4*[41D9]], sin accion si cx==dx),
    // ambos -> 9C88 (FUNC_BuildSpriteBoundsRange, decompiladofinal.c:179). fram.dat se recarga limpio (11A4) y se rellena en sitio; las cajas que ya no son
    // el marcador (4 palabras 0x100) se conservan. Hypothesis: sprites fuera de lo cargado aportan w=h=0 (el original leeria memoria ajena).
    public void BuildFramBoxes_9C4E()
    {
        _fram = LoadFram();
        BuildFramBoxRange_9C88(0, 0xE6);
        ushort a = (ushort)(0xA04E + 4 * RdCs(0x41D9));
        short cx = (short)Rd16(zx, a + CsToFileOff), dx = (short)Rd16(zx, a + 2 + CsToFileOff);
        if (cx != dx) BuildFramBoxRange_9C88(cx, dx);
    }
    const int CsToFileOff = 0x200;

    void BuildFramBoxRange_9C88(short start, short end)
    {
        byte[] f = Fram;
        var sz = SpriteSizes();
        short i = start;
        do
        {
            int bp = i * 4;
            int p = FramRd(f, bp + 2);
            if (p != 0 && p + 7 < f.Length && FramRd(f, p) == 0x100 && FramRd(f, p + 2) == 0x100 && FramRd(f, p + 4) == 0x100 && FramRd(f, p + 6) == 0x100)
            {
                short minX = 0x400, minY = 0x400, maxX = unchecked((short)0xFC00), maxY = unchecked((short)0xFC00);
                int di = FramRd(f, bp), guard = 0;
                for (;;)
                {
                    short id = (short)FramRd(f, di);                                       // 9CE8-9CED
                    if (id < 0 || ++guard > 4096) break;
                    int idx = (ushort)(id + 0x156);                                        // 9CEF + DB98
                    var (w, h) = idx < sz.Count ? sz[idx] : (0, 0);
                    short cx = (short)FramRd(f, di + 2); if (cx < minX) minX = cx;         // 9CF5-9D00
                    short dx = (short)FramRd(f, di + 4); if (dx < minY) minY = dx;         // 9D05-9D10
                    short ax = (short)(w + cx); if (ax > maxX) maxX = ax;                  // 9D15-9D20
                    ax = (short)(h + dx); if (ax > maxY) maxY = ax;                        // 9D24-9D30
                    di += 6;                                                               // 9D34
                }
                minX = (short)(minX + 2);                                                  // 9D39
                short rw = (short)(maxX - minX - 2); if (rw < 0) rw = 0;                   // 9D3F-9D4F
                minY = (short)(minY + 2);                                                  // 9D53
                short rh = (short)(maxY - minY - 2); if (rh < 0) rh = 0;                   // 9D59-9D69
                f[p] = (byte)minX; f[p + 1] = (byte)(minX >> 8);                           // 9D6D-9D8F
                f[p + 2] = (byte)minY; f[p + 3] = (byte)(minY >> 8);
                f[p + 4] = (byte)rw; f[p + 5] = (byte)(rw >> 8);
                f[p + 6] = (byte)rh; f[p + 7] = (byte)(rh >> 8);
            }
            i++;                                                                           // 9D92-9D95
        } while (i < end);                                                                 // 9D9A-9DA3
    }

    // 9BD3: tabla 603 x 4 bytes (word+2 = puntero a caja, 0 = sin caja); caja = 4 words, primer word 0x100 = vacía.
    // Índices fuera de la tabla leen 0 (caja vacía). Supuesto (hypothesis): ax & 0x1FFF nunca supera 602 en el juego.
    bool SpriteBox_9BD3(Entity e, ushort ax)
    {
        byte[] f = Fram;
        int bx = (ax & 0x1FFF) * 4;
        int dx = FramRd(f, bx + 2);
        if (dx != 0)
        {
            bx = dx;
            dx = FramRd(f, bx); bx += 2;
            if (dx != 0x100)
            {
                e.SetW(0x16, (ushort)dx);
                e.SetW(0x18, (ushort)FramRd(f, bx)); bx += 2;
                e.SetW(0x1A, (ushort)FramRd(f, bx)); bx += 2;
                e.SetW(0x1C, (ushort)FramRd(f, bx));
                if ((ax & 0x8000) != 0) e.SetW(0x16, (ushort)(0 - (e.W(0x16) + e.W(0x1A))));   // 9C1E-9C2D (flip)
                return e.Off != 0xFFFF;                             // 9C33-9C36
            }
        }
        e.SetW(0x16, 0); e.SetW(0x18, 0); e.SetW(0x1A, 0); e.SetW(0x1C, 0);   // 9C37-9C49
        return false;
    }

    static int FramRd(byte[] b, int o) => o + 1 < b.Length ? b[o] | (b[o + 1] << 8) : 0;
    // TODO cmd 4 (73C2-73E0, call dx indirecto, guarda/restaura cs:2EA/2EC): solo se consume el operando.
    // TODO cmd 7 (73F3 FUNC_Script_InlineCode_73F3, código en línea): se detiene la animación (return).
    // cmd 8 (73F8 call 249F FUNC_PlaySound): hecho abajo (SoundBank.Play(cs:[bx]), observed).
    // cmd 17 llama 7693 (verificado, FUNC_ResetAnimAccumulator_7693): es:[36]=es:[38]=0, preserva ax. Hecho en línea abajo.
    // FUNC_Script_InlineCode_73F3 (código en línea de cmd 7). Devuelve bx de continuación; 0 = rama no portada.
    // Campos sin nombre (bp+00, +3A, +51, +53, +59, +5A, +62) se leen/escriben en el heap (Entity.W/B).
    ushort InlineCode_73F3(Entity e, ushort bx)
    {
        const ushort ax = 0x73F3;
        switch (bx)
        {
            case 0x4D64: case 0x4DEE:
                LastDi = Heap.Spawn9608(ax, 0x592C, 0x7878, G2EA, G2EC);
                Heap.Wr16(LastDi + 0x0E, (ushort)(Heap.Rd16(LastDi + 0x0E) - 4));   // 4D6D-4D70
                return bx == 0x4D64 ? (ushort)0x4D78 : (ushort)0x4E02;
            case 0x4F6E:                                        // 4F6E-4F87
                if (e.B(0x5A) != 0) return 0x4F8C;             // 4F70-4F74 jnz 4F88
                // CE4D: [3E]=0, [5A]=0, [51]=0, [53]=1, [62]=0
                e.SetW(0x3E, 0); e.SetB(0x5A, 0); e.SetB(0x51, 0); e.SetW(0x53, 1); e.SetB(0x62, 0);
                e.SetB(0x53, 1); e.SetB(0x59, 0);              // 4F79-4F80
                return 0x4E5E;
            case 0x63E4:
                LastDi = Heap.AllocBlock(0x3A);                 // 63E4-63E7
                Heap.InitDefaults(LastDi, ax, G2EA, G2EC);      // 63EA
                Heap.Wr16(LastDi + 0x10, (ushort)(Heap.Rd16(LastDi + 0x10) + 0x0E));   // 63ED-63F0
                Heap.Wr16(LastDi + 6, 0x950C);                  // 63F4
                Heap.SetField34(LastDi, 0x77C0);                // 63FB
                Heap.SetAnimClear(LastDi, 0x5D6E);              // 6401
                return 0x640B;
            case 0x6463:                                        // 6463-6474
                e.SetW(0x3A, 0);
                LastDi = (ushort)(e.Off + 0x3C);
                e.SetW(0, (ushort)(e.W(0) & 0xBFFF));           // 20C1: es:[bp] &= BFFF
                return 0x6475;
            case 0x64AF:                                        // 64AF-64C1
                LastDi = (ushort)(e.Off + 0x3C);
                e.SetW(0, (ushort)(e.W(0) | 0x4000));           // 20B4: es:[bp] |= 4000
                e.SetW(0x3A, 0xFFFF);
                return 0x64C2;
            default: return 0;                                  // sin instancias en datos (observed: solo 6 sitios)
        }
    }

    static ushort Rd16(byte[] b, int o) => (ushort)(b[o] | (b[o + 1] << 8));
    static void Wr16(byte[] b, int o, ushort v) { b[o] = (byte)v; b[o + 1] = (byte)(v >> 8); }

    public void EntityAdvanceAnim_72DD(Entity e)
    {
        ushort ax, bx;
        G24A = e.Frame28;                                       // 72DD-72E1
        while (true)
        {
        L72E5:
            if (e.W2A != 0)                                     // 72E5-72EB
            {
                ax = (ushort)(e.W2A - Step4203);                // 72ED-72F1
                if ((short)ax >= 0) { e.W2A = ax; return; }     // 72F6 js 7306; 72F8
            }
            bx = e.Anim24;                                      // 7306
            if (bx == 0) return;                                // 730C-730E
            for (int g2 = 0; g2 < 4096; g2++)
            {
                ax = Rd16(bx); bx += 2;                         // 7310-7313
                if (ax < 0xFFEC)                                // 7316-7319
                {
                    e.W2A = (ushort)(e.W2A + ax);               // 731B
                    ax = Rd16(bx); bx += 2;                     // 731F-7322
                    e.Frame28 = ax;                             // 7325
                    e.Anim24 = bx;                              // 7329
                    if (PlayerOff == e.Off) goto L72E5;         // 732D-7332 (cmp bp,[41DF]; jz 72E5): jugador conserva +16/+18/+1A/+1C
                    if (e.Flip != 0) ax |= 0x8000;             // 7336-733C
                    e.W1E = SpriteBox_9BD3(e, ax) ? (ushort)0xFFFF : (ushort)0;   // 733F-7353
                    goto L72E5;
                }
                switch ((ushort)(ax ^ 0xFFFF))                  // 7355-7362
                {
                    case 0: e.Anim24 = 0; return;               // 738B-7391
                    case 1: bx = e.Anim26; continue;            // 7394-7398
                    case 2: ax = Rd16(bx); bx += 2; WrB(e, ax, 0xFF); continue;                // 739B-73AC
                    case 3: ax = Rd16(bx); bx += 2; WrB(e, ax, 0); continue;                   // 73AF-73BF
                    case 14: ax = Rd16(bx); bx += 2; WrB(e, ax, (byte)(RdB(e, ax) ^ 0xFF)); continue;   // 749B-74AC
                    case 4:                                     // 73C2-73E0: call dx con guardado de 2EA/2EC
                        {
                            ushort dx = Rd16(bx); bx += 2;
                            ushort s1 = G2EA, s2 = G2EC;
                            CallRoutine_73D3(e, dx);
                            G2EC = s2; G2EA = s1;                   // 73D5-73DB
                            continue;
                        }
                    case 5: bx = Rd16(bx); e.Anim26 = bx; continue;   // 73E3-73EA
                    case 6: bx = Rd16(bx); continue;            // 73ED-73F0
                    case 7:                                     // 73F3 call bx (código en línea, CONFORME en bytes)
                        bx = InlineCode_73F3(e, bx);
                        if (bx == 0) return;                    // bx no instanciado (default)
                        continue;
                    case 8: SoundBank.Play(Rd16(bx)); bx += 2; continue;   // 73F8: mov ax,cs:[bx]; add bx,2; call 249F (observed)
                    case 9:                                     // 7404-743B
                        ax = Rd16(bx); bx += 2;
                        G2EA = (ushort)(e.Flip != 0 ? G2EA - ax : G2EA + ax);
                        ax = Rd16(bx); bx += 2;
                        G2EC = (ushort)(G2EC + ax);
                        continue;
                    case 10: e.W2C = Rd16(bx); bx += 2; continue;   // 743E-7448
                    case 11:                                    // 744B-7466
                        {
                            ax = Rd16(bx); bx += 2;
                            ushort lo = Rd16(bx);
                            bool cf = ax < lo;                  // borrow de sub ax,[cs:bx]
                            G22C = (ushort)(ax - lo + 1);       // cs:[22C]
                            ax = (ushort)(Random_F56D_CF(cf) + lo); bx += 2;
                            e.W2C = ax; continue;
                        }
                    case 12:                                    // 7469-7481
                        {
                            ushort c = e.W2C;
                            if (c != 0)
                            {
                                c--; e.W2C = c;
                                if (c != 0) { bx = Rd16(bx); continue; }
                            }
                            bx += 2; continue;
                        }
                    case 13:                                    // 7484-7498
                        G2EA = Rd16(bx); bx += 2;
                        G2EC = Rd16(bx); bx += 2;
                        continue;
                    case 15: case 16:                           // 74AF-74C3 / 74C6-74DA
                        ax = Rd16(bx); bx += 2;
                        WrW(e, ax, Rd16(bx)); bx += 2; continue;
                    case 17:                                    // 74DD-74EA (+call 7693 TODO)
                        e.Field34 = Rd16(bx); bx += 2;
                        e.Counter38 = 0; e.W36 = 0;
                        continue;
                    case 18:                                    // 74ED-74FB
                        e.W2A = Rd16(bx); bx += 2;
                        e.Anim24 = bx;
                        goto L72E5;
                    default:                                    // 19: 74FE-750F cs:[w]=w2
                        ax = Rd16(bx); bx += 2;
                        WrCs16(ax, Rd16(bx)); bx += 2; continue;
                }
            }
            return;
        }
    }

    // FUNC_PlayerShot_8FBE (cs:8FBE-90ED; COMPLETA observed). Handler del disparo del jugador (creado por FUNC_PlayerFireShot_C45D).
    // Sin audio: 249F(0xA) omitido. Golpe a enemigo: ver ShotHitScan_90EE / CallHitHandler.
    void PlayerShot_8FBE(Entity e)
    {
        G2EA = e.X; G2EC = e.Y;                                         // 8FBE-8FCA
        EntityPathMove_7512(e);                                         // 8FCE
        G2EA = (ushort)(G2EA + e.W(0x3A));                              // 8FD1-8FD5
        e.X = G2EA; e.Y = G2EC;                                         // 8FDA-8FE6
        if (e.W(0x3E) != 0)                                             // 8FEA-8FF0
        {
            e.SetW(0x3E, (ushort)(e.W(0x3E) - 1));                      // 8FF5
            EntityPathMove_7512(e);                                     // 8FF9 (resultado de posicion descartado: 902D recarga de +E/+10)
        }
        else
        {
            short ax = ShotHitScan_90EE(e);                             // 8FFE
            if (ax == 0)
            {
                G2EA = e.X; G2EC = e.Y;                                 // 9005-9011
                EntityPathMove_7512(e);                                 // 9015
                e.X = G2EA; e.Y = G2EC;                                 // 9018-9024
                ax = ShotHitScan_90EE(e);                               // 9028
            }
            if (ax != 0)                                                // 902B / 9001 jne 9080
            {
                if (ax < 0)                                             // 9080 js 90DF
                {
                    EntityFree_213F(e);                                 // 90DF (2171 = ret)
                    WrCs(0x41EF, (ushort)(RdCs(0x41EF) - 1));          // 90E5-90ED
                    return;
                }
                ushort dx = e.W(0x3C);                                  // 9082
                if (e.Flip != 0) dx |= 2;                               // 9088-908E
                G22C = 2;                                               // 9091
                ushort r = Random_F56D_CF(false);                       // 9098 (cf=0: cmp/or previos)
                ushort a = (ushort)((r + dx) & 0x3F);                   // 909B-90A0
                ushort al = zx[0x7BE0 + a + Entities.CsToFile];         // 909D-90A5
                e.Flip = (byte)((al & 8) != 0 ? 0xFF : 0);              // 90A8-90B4
                a = (ushort)(al + al);                                  // 90B8
                e.SetW(0x3C, a);                                        // 90BA
                e.Field34 = Rd16(0x7BC0 + a); e.SetW(0x38, 0); e.SetW(0x36, 0);   // 90BE-90C6 (768F)
                e.SetW(0x3A, 0); e.SetW(0x3E, 0x0A); SoundBank.Play(0x0A);   // 90C9-90D2 + 90D9 PlaySound(0xA)
            }
        }
        G2EA = e.X; G2EC = e.Y;                                         // 902D-903A
        if (!OnScreenWindow_9812(e))                                    // 903D-9040 je 90E5
        {
            WrCs(0x41EF, (ushort)(RdCs(0x41EF) - 1));                  // 90E5-90ED
            return;
        }
        if ((RdCs(0x41E7) & 3) == 0)                                    // 9044-904B
        {
            ushort di = Heap.AllocBlock(0x3A);                          // 904D-9050
            Heap.InitDefaults(di, 0, G2EA, G2EC);                       // 9053 (ax=0)
            Heap.Wr16(di + 0x06, 0x950C);                               // 9056-9059
            Heap.SetField34(di, 0x77C0);                                // 905D-9060
            Heap.SetAnimClear(di, 0x5D6E);                              // 9063-9066
        }
        EntityAdvanceAnim_72DD(e);                                      // 9069
        G2EA = e.X; G2EC = e.Y;                                         // 906C-9078
        QueueSpriteFlip_9A70(e);                                        // 907C
    }

    // FUNC_ShotHitScan_90EE (cs:90EE-915A; COMPLETA observed). Desplaza 2EA/2EC por +16/+18, caja 41C5/41C7 = pos + (+1A,+1C);
    // recorre el heap (cx = cs:[758] bloques usados); candidato: +C&0x2000, +1E!=0, 97CF==0 -> llama a es:[di+A]. Devuelve ax (0 = sin golpe).
    short ShotHitScan_90EE(Entity e)
    {
        ushort bp = e.Off;
        G2EA = (ushort)(G2EA + Heap.Rd16(bp + 0x16));                   // 90EE-90F2
        G2EC = (ushort)(G2EC + Heap.Rd16(bp + 0x18));                   // 90F7-90FB
        G41C5 = (ushort)(G2EA + Heap.Rd16(bp + 0x1A));                  // 9100-910E
        G41C7 = (ushort)(G2EC + Heap.Rd16(bp + 0x1C));                  // 9105-9117
        ushort di = 0, cx = Heap.NUsed;                                 // 911C-911E
        if (cx == 0) return 0;                                          // 9123-9125
        for (int guard = 0; guard < 100000; guard++)
        {
            ushort dx = Heap.Rd16(di);                                  // 9132
            if ((short)dx >= 0) { di = (ushort)(di + (dx & 0x7FF)); continue; }   // 9137 jns 912C (bloque libre, sin dec cx)
            if ((Heap.Rd16(di + 0x0C) & 0x2000) != 0 && Heap.Rd16(di + 0x1E) != 0 && ShotOverlap_97CF(di) == 0)   // 9139-914D
                return CallHitHandler(di);                              // 914F-9157
            if (--cx == 0) return 0;                                    // 9129-912A
            di = (ushort)(di + (dx & 0x7FF));                           // 912C-9130
        }
        return 0;
    }

    // FUNC_ShotOverlap_97CF (cs:97CF-9809; COMPLETA observed). 0 = solape con la caja 41C5/41C7 / 2EA/2EC; -1 = no.
    short ShotOverlap_97CF(ushort di)
    {
        short ax = (short)(Heap.Rd16(di + 0x0E) + Heap.Rd16(di + 0x16));
        if (ax >= (short)G41C5) return -1;
        ax = (short)(ax + Heap.Rd16(di + 0x1A));
        if (ax < (short)G2EA) return -1;
        ax = (short)(Heap.Rd16(di + 0x10) + Heap.Rd16(di + 0x18));
        if (ax >= (short)G41C7) return -1;
        ax = (short)(ax + Heap.Rd16(di + 0x1C));
        if (ax < (short)G2EC) return -1;
        return 0;
    }

    // call es:[di+A] (915B..). Solo 2265 (stub: ax=0xFFFF) esta portado; 0xAB82 y demas (golpe real) se registran en Unported y se tratan como fallo (ax=0).
    short CallHitHandler(ushort di)
    {
        ushort h = Heap.Rd16(di + 0x0A);
        if (h == 0x2265) return -1;
        if (h == 0xAB82) return Hit_Type86_AB82(di);
        if (h == 0xA80A) return Hit_A80A(di);
        if (h == 0xA60D) { Heap.SetAnimClear(di, 0x5AA4); return -1; }   // A60D-A616: bx=5AA4, 761C, ax=-1 (observed)
        if (h == 0x915B) return Hit_915B(di);
        if (h == 0x91BF) return Hit_91BF(di);
        if (TryHitLevels(h, di, out short hr)) return hr;     // BA20, BA7C, AF9B, BCB3 (EntityUpdateLevels.cs)
        Unported.Add(h);
        return 0;
    }

    // Prueba: disparo (caja 0..16) sobre un objetivo tipo 86 con +20=2: 1er golpe absorbe (ax=1), 2o golpe muere (-1) y crea hijo 954E.
    public void SelfTestShotHit()
    {
        ushort tg = Heap.AllocBlock(0x46); Heap.InitDefaults(tg, 0, 100, 100);
        Heap.Wr16(tg + 0x0A, 0xAB82); Heap.Wr16(tg + 0x0C, 0x2000); Heap.Wr16(tg + 0x1E, 1); Heap.Wr16(tg + 0x20, 2);
        Heap.Wr16(tg + 0x1A, 20); Heap.Wr16(tg + 0x1C, 20); Heap.WrB(tg + 0x30, 0);
        ushort sh = Heap.AllocBlock(0x3A); Heap.InitDefaults(sh, 0, 100, 100);
        Heap.Wr16(sh + 0x1A, 8); Heap.Wr16(sh + 0x1C, 8);
        for (int i = 1; i <= 3; i++)
        {
            G2EA = 100; G2EC = 100;
            short ax = ShotHitScan_90EE(new Entity(Heap, sh));
            Console.WriteLine($"golpe {i}: ax={ax} +20={Heap.Rd16(tg + 0x20)} +A=0x{Heap.Rd16(tg + 0x0A):X4} bloques={Heap.NUsed}");
        }
    }

    // Prueba sintetica (--test-pending-types): genera los 9 tipos con dificultad 2, comprueba campos de heap, ejecuta sus updates
    // sobre la camara en el origen y el golpe A80A. Imprime OK/FALLO por comprobacion.
    public void SelfTestPendingTypes()
    {
        Difficulty41D7 = 2; UnportedTypes.Clear(); Unported.Clear();
        var t = new byte[8 * 4 + 4];
        int[] types = { 56, 62, 70, 82, 110, 156, 166, 254, 280 };
        int[] expUpd = { 0xBE26, 0xA8EA, 0xBE42, 0xAC55, 0xA359, 0xA824, 0xA824, 0x950C, 0xA359 };
        WrCs(0x41D9, 1);                                            // 166 genera si [41D9]!=0
        int fails = 0;
        void Chk(bool ok, string what) { if (!ok) fails++; Console.WriteLine((ok ? "OK    " : "FALLO ") + what); }
        for (int i = 0; i < types.Length; i++)
        {
            int before = Heap.NUsed;
            SpawnObjectEntry(t, i * 4, types[i], 40 + i * 4, 40);
            int added = Heap.NUsed - before;
            bool two = types[i] is 156 or 166;
            Chk(added == (two ? 2 : 1) && !UnportedTypes.Contains(types[i]), $"tipo {types[i]}: bloques +{added}");
            // El ultimo bloque creado es el que tiene +4 == entry; para el par, el segundo es el que lleva update A824.
            int found = -1;
            for (int o = 0; o < 0x2000; )
            {
                ushort hd = Heap.Rd16(o); int sz = hd & 0x7FF; if (sz == 0) break;
                if ((hd & 0x8000) != 0 && Heap.Rd16(o + 4) == i * 4 + 0 && Heap.Rd16(o + 2) != 0) found = o;
                o += sz;
            }
            Chk(found >= 0 && Heap.Rd16(found + 6) == expUpd[i], $"tipo {types[i]}: update esperado 0x{expUpd[i]:X4} real 0x{(found >= 0 ? Heap.Rd16(found + 6) : 0):X4}");
        }
        // Dificultad 0: 70/82 se anulan; 156/166 no generan y no anulan.
        Difficulty41D7 = 0; var t0 = new byte[16]; t0[2] = 1; t0[6] = 1; t0[10] = 1; int nb = Heap.NUsed;
        SpawnObjectEntry(t0, 0, 70, 0, 0); SpawnObjectEntry(t0, 4, 156, 0, 0); SpawnObjectEntry(t0, 8, 166, 0, 0);
        Chk(t0[2] == 0 && t0[6] == 1 && Heap.NUsed - nb == 2, $"dificultad 0: 70 anulado, 156 sin cambios, 166 genera (bloques +{Heap.NUsed - nb})");
        // Mapeo corregido: handler = word[A1C8+tipo]. Tipos 8/10/12/28/30/126 generan (BBFB/BBFD/BC0B/BB0F/BB14/BB19); 4/5/6/14/15/63 NO son esos.
        Difficulty41D7 = 2; UnportedTypes.Clear();
        var tm = new byte[32]; int nm = Heap.NUsed;
        foreach (int ty in new[] { 8, 10, 12, 28, 30, 126 }) SpawnObjectEntry(tm, 0, ty, 40, 40);
        Chk(Heap.NUsed - nm >= 6 && UnportedTypes.Count == 0, $"tipos 8,10,12,28,30,126 generan (bloques +{Heap.NUsed - nm})");
        UnportedTypes.Clear(); nm = Heap.NUsed;
        foreach (int ty in new[] { 5, 15, 63 }) SpawnObjectEntry(tm, 0, ty, 40, 40);
        Chk(Heap.NUsed == nm && UnportedTypes.Count == 3, "tipos 5,15,63 (indices misalineados de A1C8) no se portan");
        // Tipos crudos 4/6/14 = word[A1C8+4]=A513, [+6]=A312, [+14]=A3BD (observed): ya no quedan en UnportedTypes.
        UnportedTypes.Clear(); nm = Heap.NUsed;
        foreach (int ty in new[] { 4, 6, 14 }) SpawnObjectEntry(tm, 0, ty, 40, 40);
        bool okA513 = false, okA312 = false, okA3BD = false;
        for (int o = 0; o < 0x2000; )
        {
            ushort hd = Heap.Rd16(o); int sz = hd & 0x7FF; if (sz == 0) break;
            if ((hd & 0x8000) != 0)
            {
                ushort id = Heap.Rd16(o + 2), u = Heap.Rd16(o + 6);
                if (id == 0xA513) okA513 = sz == 0x44 && u == 0xA560 && Heap.Rd16(o + 0x0A) == 0xA60D && Heap.Rd16(o + 0x0C) == 0x2000 && Heap.Rd16(o + 0x3A) == 0xFFF6 && Heap.Rd16(o + 0x24) == 0x5A82;
                if (id == 0xA312) okA312 = sz == 0x3A && u == 0xA359 && Heap.Rd16(o + 8) == 0x934E && Heap.Rd16(o + 0x24) == 0x59EA;
                if (id == 0xA3BD) okA3BD = sz == 0x44 && u == 0xA40A && Heap.Rd16(o + 0x3C) == 0x46 && Heap.Rd16(o + 0x24) == 0x5A6C;
            }
            o += sz;
        }
        Chk(Heap.NUsed - nm == 3 && UnportedTypes.Count == 0 && !UnportedTypes.Contains(4) && !UnportedTypes.Contains(6) && !UnportedTypes.Contains(14), $"tipos 4,6,14 ya no estan en UnportedTypes (bloques +{Heap.NUsed - nm})");
        Chk(okA513 && okA312 && okA3BD, $"campos de heap A513={okA513} A312={okA312} A3BD={okA3BD}");
        // Updates A560 (tipo 4) y A40A (tipo 14) con jugador sintetico superpuesto; C3AC. (cs:[41CD]&0xC==0 -> +3E=0x2A, +52=0)
        {
            var oldP = PlayerOff; Cam744 = 0; Cam746 = 0; WrCs(0x41CD, 0);
            ushort pl = Heap.AllocBlock(0x66); Heap.InitDefaults(pl, 0, 100, 100); PlayerOff = pl;
            Heap.Wr16(pl + 0x1A, 8); Heap.Wr16(pl + 0x1C, 8); Heap.WrB(pl + 0x5F, 0); Heap.WrB(pl + 0x60, 0);
            ushort a = Heap.AllocBlock(0x44); Heap.InitDefaults(a, 0, 100, 100);
            Heap.Wr16(a + 0x42, 0); Heap.Wr16(a + 0x3A, 0); Heap.Wr16(a + 0x3C, 0); Heap.Wr16(a + 0x3E, 0x18); Heap.Wr16(a + 0x40, 0x14);
            UpdateType4_A560(new Entity(Heap, a));
            Chk(Heap.Rd16(pl + 0x3E) == 0x7C && Heap.RdB(pl + 0x52) == 0 && Heap.Rd16(pl + 0x24) == 0x4FE6 && Heap.Rd16(a + 0x26) == 0x5AA4, "A560: solape -> C3AC, jugador +3E=0x7C, anim 4FE6");
            ushort b = Heap.AllocBlock(0x44); Heap.InitDefaults(b, 0, 100, 100);
            Heap.Wr16(b + 0x42, 0); Heap.Wr16(b + 0x3A, 0); Heap.Wr16(b + 0x3C, 0); Heap.Wr16(b + 0x3E, 0x18); Heap.Wr16(b + 0x40, 0x14);
            Heap.Wr16(pl + 0x3E, 0); Heap.WrB(pl + 0x5F, 0); Heap.Wr16(pl + 0x10, 100);
            UpdateType14_A40A(new Entity(Heap, b));
            Chk(Heap.RdB(pl + 0x5F) == 0xFF && Heap.Rd16(b + 0x42) == 0xFFFF && Heap.Rd16(b + 0x26) == 0x5A66, "A40A: 1er contacto -> jugador +5F=FF, +42=FFFF, anim 5A66 (+26)");
            UpdateType14_A40A(new Entity(Heap, b));
            Chk(Heap.Rd16(pl + 0x10) == (ushort)(Heap.Rd16(b + 0x10) + 0x31), "A40A: 2o paso -> jugador +10 = Y + 0x31 (A4C2)");
            PlayerOff = oldP; Unported.Remove(0xA560); Unported.Remove(0xA40A);
        }
        // Update A8EA sobre el tipo 62 y golpe A80A.
        Difficulty41D7 = 2; Cam744 = 0; Cam746 = 0;
        ushort d = Heap.AllocBlock(0x3A); Heap.InitDefaults(d, 0, 100, 100); Heap.Wr16(d + 0x0A, 0xA80A); Heap.Wr16(d + 0x0C, 0x2000);
        WrCs(0x41E1, 0); Chk(CallHitHandlerForTest(d) == 1, "A80A con [41E1]==0 -> 1");
        WrCs(0x41D9, 10); WrCs(0x41E1, 1);
        Chk(CallHitHandlerForTest(d) == -1 && Heap.Rd16(d + 0x0C) == 0 && RdCs(0x4209) == 0 && RdCs(0x4213) == 0xFFFF, "A80A con [41E1]!=0 -> -1, +C=0, 9952 envuelve a 0");
        Console.WriteLine(fails == 0 ? "SELFTEST pending-types: OK" : $"SELFTEST pending-types: {fails} FALLOS");
    }
    // Prueba nivel 0 (--test-contact-level0): enemigo tipo 4 (A560) sobre el jugador REAL (SpawnPlayer del nivel 0): sin Unported y con C3AC aplicado.
    public void SelfTestContactLevel0(ushort pl)
    {
        int fails = 0;
        void Chk(bool ok, string what) { if (!ok) fails++; Console.WriteLine((ok ? "OK    " : "FALLO ") + what); }
        Chk(PlayerOff == pl, $"PlayerOff={PlayerOff} == jugador real {pl} (offset 0 es valido)");
        Unported.Clear(); WrCs(0x41CD, 0);
        Heap.WrB(pl + 0x5F, 0); Heap.WrB(pl + 0x60, 0); Heap.Wr16(pl + 0x3E, 0);
        ushort x = Heap.Rd16(pl + 0x0E), y = Heap.Rd16(pl + 0x10);
        ushort a = Heap.AllocBlock(0x44); Heap.InitDefaults(a, 0, x, y);
        Heap.Wr16(a + 0x42, 0); Heap.Wr16(a + 0x3A, 0); Heap.Wr16(a + 0x3C, 0); Heap.Wr16(a + 0x3E, 0x18); Heap.Wr16(a + 0x40, 0x14);
        UpdateType4_A560(new Entity(Heap, a));
        Chk(!Unported.Contains(0xA560), "A560 no cae en Unported con el jugador real");
        Chk(Heap.Rd16(pl + 0x3E) == 0x7C && Heap.RdB(pl + 0x52) == 0 && Heap.Rd16(pl + 0x24) == 0x4FE6 && Heap.Rd16(a + 0x26) == 0x5AA4,
            $"C3AC aplicado: +3E=0x{Heap.Rd16(pl + 0x3E):X} anim=0x{Heap.Rd16(pl + 0x24):X4} enemigo +26=0x{Heap.Rd16(a + 0x26):X4}");
        // Tipo 14 (A40A) con el jugador real: 1er contacto (A498-A4BF) y 2o paso (A4C2).
        {
            Unported.Clear(); WrCs(0x41CD, 0);
            Heap.WrB(pl + 0x5F, 0); Heap.WrB(pl + 0x60, 0); Heap.Wr16(pl + 0x3E, 0);
            ushort b = Heap.AllocBlock(0x44); Heap.InitDefaults(b, 0, Heap.Rd16(pl + 0x0E), Heap.Rd16(pl + 0x10));
            Heap.Wr16(b + 0x42, 0); Heap.Wr16(b + 0x3A, 0); Heap.Wr16(b + 0x3C, 0); Heap.Wr16(b + 0x3E, 0x18); Heap.Wr16(b + 0x40, 0x14);
            UpdateType14_A40A(new Entity(Heap, b));
            Chk(!Unported.Contains(0xA40A), "A40A no cae en Unported con el jugador real");
            Chk(Heap.RdB(pl + 0x5F) == 0xFF && Heap.Rd16(b + 0x42) == 0xFFFF && Heap.Rd16(b + 0x26) == 0x5A66 && Heap.Rd16(pl + 0x24) == 0x4F36,
                $"A40A 1er contacto: jugador +5F=0x{Heap.RdB(pl + 0x5F):X2} anim=0x{Heap.Rd16(pl + 0x24):X4} enemigo +42=0x{Heap.Rd16(b + 0x42):X4} +26=0x{Heap.Rd16(b + 0x26):X4}");
            UpdateType14_A40A(new Entity(Heap, b));
            Chk(Heap.Rd16(pl + 0x10) == (ushort)(Heap.Rd16(b + 0x10) + 0x31), $"A40A 2o paso (A4C2): jugador +10={Heap.Rd16(pl + 0x10)} == Y+0x31");
        }
        // Entradas tipo 4/14 en Seg714 del nivel 0: recuento, y alta de la primera de cada tipo con SpawnObjectEntry.
        {
            var t = Seg714!; int si = 0, n4 = 0, n14 = 0; int e4 = -1, e14 = -1, p4 = 0, p14 = 0;
            int Rd(int o) => o + 1 < t.Length ? t[o] | (t[o + 1] << 8) : 0xFFFF;
            while (true)
            {
                int cx = Rd(si); si += 2; if (cx == 0xFFFF) break;
                while (true)
                {
                    int w = Rd(si); si += 2; if (w == 0xFFFF) break;
                    int ty = Rd(si); si += 2;
                    if (ty == 4) { n4++; if (e4 < 0) { e4 = si - 4; p4 = cx * 16; } }
                    if (ty == 14) { n14++; if (e14 < 0) { e14 = si - 4; p14 = cx * 16; } }
                }
            }
            Console.WriteLine($"Seg714 nivel 0: tipo 4 = {n4} entradas, tipo 14 = {n14} entradas; 1a tipo 4 @{e4} px={p4}, 1a tipo 14 @{e14} px={p14}");
            foreach (var (ent, ty, px, upd) in new[] { (e4, 4, p4, 0xA560), (e14, 14, p14, 0xA40A) })
            {
                if (ent < 0) { Console.WriteLine($"Tipo {ty}: sin entradas en el nivel 0"); continue; }
                int row = t[ent]; ushort nb = Heap.NUsed;
                SpawnObjectEntry(t, ent, ty, px, row * 16);
                ushort di = 0; bool found = false;
                for (int o = 0; o < 0x1000 && !found;)
                {
                    ushort hd = Heap.Rd16(o); int sz = hd & 0x7FF; if (sz == 0) break;
                    if ((hd & 0x8000) != 0 && Heap.Rd16(o + 4) == ent && Heap.Rd16(o + 6) == upd) { di = (ushort)o; found = true; }
                    o += sz;
                }
                Chk(found, $"tipo {ty} entrada@{ent} px=({px},{row * 16}) generada en heap con update 0x{upd:X4}" + (found ? $" (+A=0x{Heap.Rd16(di + 0x0A):X4} anim=0x{Heap.Rd16(di + 0x26):X4})" : ""));
                if (!found) continue;
                Cam744 = (ushort)Math.Max(0, px - 32); Cam746 = (ushort)Math.Max(0, row * 16 - 32);
                Unported.Clear();
                if (ty == 4) UpdateType4_A560(new Entity(Heap, di)); else UpdateType14_A40A(new Entity(Heap, di));
                Chk(!Unported.Contains((ushort)upd), $"update 0x{upd:X4} de la entidad generada no cae en Unported");
            }
        }
        Console.WriteLine(fails == 0 ? "SELFTEST contact-level0: OK" : $"SELFTEST contact-level0: {fails} FALLOS");
    }
    public short CallHitHandlerForTest(ushort di) => CallHitHandler(di);

    // Prueba nivel 0 (--test-kill-level0): busca la 1a entrada tipo 86 en Seg714, la genera con SpawnObjectEntry y la golpea hasta matarla.
    public void SelfTestKillLevel0()
    {
        var t = Seg714!; int si = 0, entry = -1, px = 0;
        int Rd(int o) => o + 1 < t.Length ? t[o] | (t[o + 1] << 8) : 0xFFFF;
        while (entry < 0)
        {
            int x = Rd(si); si += 2; if (x == 0xFFFF) break;
            while (true)
            {
                int w = Rd(si); si += 2; if (w == 0xFFFF) break;
                int ty = Rd(si); si += 2;
                if (ty == 86 && entry < 0) { entry = si - 4; px = x * 16; }
            }
        }
        if (entry < 0) { Console.WriteLine("FALLO: no hay entrada tipo 86 en Seg714 del nivel 0"); return; }
        int row = t[entry];
        Console.WriteLine($"entrada@{entry} fila={row} px=({px},{row * 16}) Seg714[+2]={t[entry + 2]} [+3]={t[entry + 3]} nUsed={Heap.NUsed}");
        SpawnObjectEntry(t, entry, 86, px, row * 16);
        ushort di = 0; bool found = false;
        for (int o = 0; o < 0x1000 && !found;)
        {
            ushort hd = Heap.Rd16(o); int sz = hd & 0x7FF; if (sz == 0) break;
            if ((hd & 0x8000) != 0 && Heap.Rd16(o + 4) == entry && Heap.Rd16(o + 0x0A) == 0xAB82) { di = (ushort)o; found = true; }
            o += sz;
        }
        if (!found) { Console.WriteLine("FALLO: entidad no localizada en el heap"); return; }
        Console.WriteLine($"ANTES: ranura slot={Heap.Rd16(di + 4)} Seg714[slot+2]={t[(ushort)(entry + 2)]} nUsed={Heap.NUsed} hdr=0x{Heap.Rd16(di):X4} +A=0x{Heap.Rd16(di + 0x0A):X4} +20={Heap.Rd16(di + 0x20)}");
        for (int i = 1; i <= 12; i++)
        {
            short ax = CallHitHandler(di);
            Console.WriteLine($"golpe {i}: ax={ax} +A=0x{Heap.Rd16(di + 0x0A):X4} +20={Heap.Rd16(di + 0x20)} Seg714[slot+2]={t[(ushort)(entry + 2)]} nUsed={Heap.NUsed} hdr=0x{Heap.Rd16(di):X4}");
            if (Heap.Rd16(di + 0x0A) != 0xAB82 && Heap.Rd16(di + 0x0A) != 0x915B) break;
            if ((Heap.Rd16(di) & 0x8000) == 0) break;
        }
        // el bloque liberado se reutiliza de inmediato (esquirlas/hijo 9608 tras 98E1): se comprueba que ninguna entidad viva conserve la ranura.
        bool alive = false;
        for (int o = 0; o < 0x1000;)
        {
            ushort hd = Heap.Rd16(o); int sz = hd & 0x7FF; if (sz == 0) break;
            if ((hd & 0x8000) != 0 && (hd & 0x7FF) == 0x46 && Heap.Rd16(o + 4) == entry) alive = true;
            o += sz;
        }
        bool ok = t[(ushort)(entry + 2)] == 0 && !alive;
        Console.WriteLine(ok ? "OK: Seg714[slot+2]==0 y bloque liberado (ninguna entidad 0x46 con slot=" + entry + ")" : "FALLO");
    }

    // seg714 (datos de nivel) para FreeSlot_98E1; si es null se omite el borrado de la ranura.
    public byte[]? Seg714;

    // FUNC_Hit_915B (cs:915B-91AC rama muerte, 91AD-91BF rama no letal; observed, bytes leidos de zx.bum+0x200).
    // 915B-9164: 26 8b 45 0c 25 00 80 75 49 (ax=+C & 8000; jnz 91AD). 9164-916D: b8 01 00 26 29 45 20 75 40 (sub +20,1; jnz 91AD).
    // NOTA: el informe previo era incorrecto: 5D28 es la anim de 5 llamadas a SpawnShard_91F8, no "aplica anim"; 5D42 es la anim del Spawn9608 final.
    // Devuelve ax = 0xFFFF (xor ax,ax; dec ax) en ambas ramas.
    short Hit_915B(ushort di)
    {
        ushort ax = 1;
        bool lethal = (Heap.Rd16(di + 0x0C) & 0x8000) == 0;             // 915B-9164
        if (lethal)
        {
            ushort v = (ushort)(Heap.Rd16(di + 0x20) - 1);              // 9164-916B
            Heap.Wr16(di + 0x20, v);
            lethal = v == 0;                                            // 916D jnz 91AD
        }
        if (!lethal)
        {
            // 91AD-91B0 `b8 19 00 e8 ec 92` = mov ax,19; call 249F; el ax resultante va a 9608 (91B3 bx=5D42, dx=0).
            // PlaySound 249F (observed, zx.bum+0x200): [0D92]==0 o [0D8E]<1 -> je/jl 2528 = ret SIN tocar ax (ax=0x19 se conserva).
            // Activo: ax se pisa (cs:[2*ax+0DFA] / cs:[2*ax+0E54] / retorno de far 0F68:0000 o int 88h); imagen estatica 0DFA[0x19]=0x18, 0E54[0x19]=0x19 (hypothesis: valor real depende de set.dat/driver).
            // Port: sonido desactivado (config distribuida DAE=0) -> 0x19 exacto (observed); PlaySound no se porta.
            SoundBank.Play(0x19);
            Heap.Spawn9608(0x19, 0x5D42, 0, G2EA, G2EC);                // 91B3-91BB (9608 con bx=5D42, dx=0)
            return -1;                                                  // 91BE-91C0
        }
        WrCs16(0x41DD, (ushort)(RdCs(0x41DD) + 0x64));                  // 916F-9174 2e 83 06 dd 41 64
        for (int i = 0; i < 5; i++) SpawnShard_91F8(di, ax, 0x5D28);    // 9176-9185 (bx=5D28, 5x call 91F8)
        G2EA = Heap.Rd16(di + 0x0E); G2EC = Heap.Rd16(di + 0x10);       // 9185-9195
        FreeSlot_98E1(di);                                              // 9195 call 98E1
        SoundBank.Play(0x2A);                                           // 9198-919B PlaySound(0x2A) (249F)
        ax = Pickup96EC();                                              // 919E call 96EC (devuelve ax)
        Heap.Spawn9608(ax, 0x5D42, 0, G2EA, G2EC);                      // 91A1-91A9 (bx=5D42, dx=0)
        return -1;                                                      // 91A9-91AC
    }

    // FUNC_SpawnShard_91F8 (cs:91F8-9245; observed). Esquirla 0x3E con update 9246; velocidad aleatoria (2EC=0x10/0x0C).
    void SpawnShard_91F8(ushort src, ushort ax, ushort bx)
    {
        ushort n = Heap.AllocBlock(0x3E);                               // 91FF-9203
        Heap.InitDefaults(n, ax, G2EA, G2EC);                           // 9206 (220A)
        Heap.Wr16(n + 0x06, 0x9246);
        Heap.Wr16(n + 0x0E, Heap.Rd16(src + 0x0E));
        Heap.Wr16(n + 0x10, Heap.Rd16(src + 0x10));
        G22C = 0x10;
        ushort r1 = Random_F56D_CF(false);
        Heap.Wr16(n + 0x3A, (ushort)(r1 - 8));
        G22C = 0x0C;
        ushort r2 = Random_F56D_CF(r1 < 8);
        Heap.Wr16(n + 0x3C, (ushort)(r2 - 0x10));
        Heap.SetAnimClear(n, bx);
    }

    // FUNC_EntityFreeSlot_98E1 (cs:98E1-9902; decompiladofinal.c:3106): seg714[+4 + 2] = 0 si hay ranura; libera el bloque.
    void FreeSlot_98E1(ushort di)
    {
        ushort slot = Heap.Rd16(di + 4);
        if (slot != 0 && Seg714 != null) { Seg714[(ushort)(slot + 2)] = 0; Seg714[(ushort)(slot + 3)] = 0; }
        Heap.Free(di);
    }

    // cs:96EC-9746 (observed): bonus con tabla cs:9747 {4,4,3,2,2,2,1,1} indexada por vidas [41FB]*2.
    // r = Random(22C=3) + [4201] + tabla; si r < 0x1E: [4201]=r y devuelve r. Si no: crea item 0x3A (+6=950C +8=93AB +C=4000 anim 5BB6, 34=7A5E), [4201]=0, devuelve 0.
    ushort Pickup96EC()
    {
        ushort lives = RdCs(0x41FB);
        uint b2 = (uint)lives * 2; ushort bx = (ushort)b2;               // 96ED-96F3 (add bx,bx: CF -> entra a Random)
        G22C = 3;                                                        // 96F4-96FA
        ushort ax = Random_F56D_CF(b2 > 0xFFFF);                         // 96FB
        ax = (ushort)(ax + RdCs(0x4201) + Rd16(0x9747 + bx));            // 96FE-9707
        if (ax < 0x1E) { WrCs16(0x4201, ax); return ax; }                // 9709-970D jb 9742
        ushort d = Heap.AllocBlock(0x3A);                                // 970E-9712
        Heap.InitDefaults(d, ax, G2EA, G2EC);                            // 9715 (220A)
        Heap.Wr16(d + 0x06, 0x950C); Heap.Wr16(d + 0x08, 0x93AB); Heap.Wr16(d + 0x0C, 0x4000);   // 9718-972C
        Heap.SetAnimClear(d, 0x5BB6);                                    // 972D-9730 (761C)
        Heap.SetField34(d, 0x7A5E);                                      // 9733-9736 (767E)
        SoundBank.Play(0x1E);                                            // 973A-973D PlaySound(0x1E) (sin muestra: no suena)
        WrCs16(0x4201, 0);                                               // 9740-9745
        return 0;
    }

    // Prueba sintetica 915B: --test-hit915b zx.bum. Rama no letal (+20=2), letal (+20=1, +41DD += 0x64, 5 esquirlas + hijo), flag 8000.
    public void SelfTestHit915B()
    {
        ushort Mk(ushort w20, ushort c)
        {
            ushort t = Heap.AllocBlock(0x46); Heap.InitDefaults(t, 0, 100, 100);
            Heap.Wr16(t + 0x0A, 0x915B); Heap.Wr16(t + 0x0C, c); Heap.Wr16(t + 0x20, w20); return t;
        }
        void Run(string n, ushort t)
        {
            int u0 = Heap.NUsed; ushort s0 = RdCs(0x41DD);
            short ax = CallHitHandler(t);
            Console.WriteLine($"{n}: ax={ax} +20={Heap.Rd16(t + 0x20)} dScore={(ushort)(RdCs(0x41DD) - s0)} dBloques={Heap.NUsed - u0}");
        }
        Run("no letal +20=2", Mk(2, 0));                // esperado: +20=1 dScore=0 dBloques=+2 (46 + 3A... hijo 9608)
        Run("letal +20=1", Mk(1, 0));                   // esperado: dScore=100 (0x64), 5 esquirlas + hijo (>=6) - 1 libre del slot
        Run("flag 8000", Mk(1, 0x8000));                // esperado: +20 sin cambio, dScore=0
    }

    // FUNC_Hit_91BF (cs:91BF-91F7; COMPLETA observed; zx.bum+0x200). Golpe al proyectil enemigo (SpawnProjectile_95D2, +C=7800).
    // bytes: 26 8b 45 0c 25 00 80 75 e5 b8 01 00 26 29 45 20 75 dc bb 28 5d (5x e8 xx xx = call 91F8) 26 8b 45 0e 2e a3 ea 02 26 8b 45 10 2e a3 ec 02 e8 eb 06 eb b5
    // Igual que 915B sin puntuacion ni bonus: +C&8000 -> 91AD; --(+20) != 0 -> 91AD; si 0: 5 esquirlas (bx=5D28, ax=1), 2EA/2EC=+E/+10, 98E1, jmp 91AD.
    // 91AD: PlaySound(0x19) omitido, 9608(ax=0x19, bx=5D42, dx=0) y ret ax=0xFFFF (33 c0 48 c3).
    short Hit_91BF(ushort di)
    {
        bool lethal = (Heap.Rd16(di + 0x0C) & 0x8000) == 0;             // 91BF-91C6
        if (lethal)
        {
            ushort v = (ushort)(Heap.Rd16(di + 0x20) - 1);              // 91C8-91CF
            Heap.Wr16(di + 0x20, v);
            lethal = v == 0;
        }
        if (lethal)
        {
            for (int i = 0; i < 5; i++) SpawnShard_91F8(di, 1, 0x5D28); // 91D1-91E0
            G2EA = Heap.Rd16(di + 0x0E); G2EC = Heap.Rd16(di + 0x10);   // 91E3-91EF
            FreeSlot_98E1(di);                                          // 91F3
        }
        SoundBank.Play(0x19);
        Heap.Spawn9608(0x19, 0x5D42, 0, G2EA, G2EC);                    // 91AD-91B8 (ax=0x19: sonido desactivado, igual que 915B)
        return -1;                                                      // 91BB-91BE
    }

    // Prueba sintetica 91BF: --test-hit91bf zx.bum. No letal (+20=2), letal (+20=1: 5 esquirlas + hijo, sin puntos), flag 8000.
    public void SelfTestHit91BF()
    {
        ushort Mk(ushort w20, ushort c)
        {
            ushort t = Heap.AllocBlock(0x3A); Heap.InitDefaults(t, 0, 100, 100);
            Heap.Wr16(t + 0x0A, 0x91BF); Heap.Wr16(t + 0x0C, c); Heap.Wr16(t + 0x20, w20); return t;
        }
        void Run(string n, ushort t)
        {
            int u0 = Heap.NUsed; ushort s0 = RdCs(0x41DD);
            short ax = CallHitHandler(t);
            Console.WriteLine($"{n}: ax={ax} +20={Heap.Rd16(t + 0x20)} dScore={(ushort)(RdCs(0x41DD) - s0)} dBloques={Heap.NUsed - u0}");
        }
        Run("no letal +20=2", Mk(2, 0x7800));           // esperado: ax=-1 +20=1 dScore=0 dBloques=+2 (objetivo + hijo 9608)
        Run("letal +20=1", Mk(1, 0x7800));              // esperado: ax=-1 dScore=0, objetivo liberado, 5 esquirlas + hijo
        Run("flag 8000", Mk(1, 0xF800));                // esperado: +20 sin cambio, dScore=0
    }

    // FUNC_Hit_Type86_AB82 (cs:AB82-AC07; COMPLETA observed; bytes b8 01 00 26 39 45 20 74 18 ... 33 c0 48 c3).
    // di = entidad golpeada. Devuelve ax: 1 = absorbe el golpe (vida--), 0xFFFF = muere (el disparo se libera en 90DF).
    short Hit_Type86_AB82(ushort di)
    {
        var t = new Entity(Heap, di);
        if (t.W20 != 1)                                                 // AB82-AB89 cmp [di+20],1; je ABA3
        {
            t.W20 = (ushort)(t.W20 - 1);                                // AB8B
            if (t.B(0x30) == 0)                                         // AB91-AB95 (cmp byte [di+30],0; jne ABA3)
            {
                Heap.SetAnimClear(di, 0x5EC2);                          // AB97-AB9A
                return 1;                                               // AB9D-ABA2
            }
        }
        Heap.SetAnimClear(di, 0x5E8A);                                  // ABA3-ABA6 (761C)
        SoundBank.Play(6);                                              // ABA9-ABAC PlaySound(6) (ax de salida = 6 conservado)
        ushort s2EA = G2EA, s2EC = G2EC;                                // ABAD-ABB3 push 2EA/2EC
        ushort c = Heap.Spawn9608(6, 0x5E4E, 0x78EC, t.X, t.Y);         // ABB4-ABCA (2EA/2EC = +E/+10 del padre)
        Heap.Wr16(c + 0x06, 0x954E);                                    // ABCD-ABD1
        G2EC = s2EC; G2EA = s2EA;                                       // ABD3-ABDB
        Heap.WrB(c + 0x2E, t.Flip);                                     // ABDD-ABE3
        t.Handler0A = 0x915B; t.Handler08 = 0x9620; t.W20 = 1;          // ABE4-ABFA
        return -1;                                                      // ABFD-AC07 xor ax,ax; dec ax; ret
    }

    // FUNC_Random_F56D_CF (cs:F56D-F5A7). cf = acarreo de entrada.
    public ushort Random_F56D_CF(bool cf)
    {
        ushort dx = (ushort)((G22E << 8) | (G22E >> 8));                // F573 xchg dl,dh
        uint t = (uint)dx + 0x593Fu + (cf ? 1u : 0u);                   // F575 adc dx,593Fh
        bool cf1 = t > 0xFFFF; dx = (ushort)t;
        t = (uint)G230 + 0x4621u + (cf1 ? 1u : 0u);                     // F579 adc [230],4621h
        G230 = (ushort)t;
        dx = (ushort)(dx + G230);                                       // F580
        G22E = dx;                                                      // F585
        ushort ax = (ushort)(dx + Rd16(0x176) + Rd16(0x178));           // F58A-F591
        if (G22C != 0) ax = (ushort)(((uint)ax * G22C) >> 16);          // F596-F5A5 mul; xchg ax,dx
        return ax;
    }

    // Lectura/escritura de variables cs: de 16 bits. Las globales con campo propio se desvían a él; el resto va a la imagen zx.
    public ushort RdCs(ushort w)
    {
        switch (w)
        {
            case 0x2EA: return G2EA;
            case 0x2EC: return G2EC;
            case 0x24A: return G24A;
            case 0x22C: return G22C;
            case 0x22E: return G22E;
            case 0x230: return G230;
            case 0x4203: return Step4203;
            case 0x41C5: return G41C5;
            case 0x41C7: return G41C7;
            case 0x744: return Cam744;
            case 0x746: return Cam746;
            case 0x758: return Heap.NUsed;
            case 0x75A: return Heap.EndOff;
        }
        return Rd16(w);
    }
    public void WrCs(ushort w, ushort v) => WrCs16(w, v);
    public List<Entity> SpawnList(ushort ptrAddr) => Entities.SpawnEntityList(zx, Heap, ptrAddr);   // FUNC_Script_SpawnEntityList (9972) con ax=ptrAddr
    public byte RdCsB(ushort w) => zx[w + Entities.CsToFile];
    public void WrCsB(ushort w, byte v) => zx[w + Entities.CsToFile] = v;

    // Escritura a cs:[w] (cmd 19). Estado global mapeado a campos; resto a la imagen zx en memoria.
    void WrCs16(ushort w, ushort v)
    {
        switch (w)
        {
            case 0x2EA: G2EA = v; return;
            case 0x2EC: G2EC = v; return;
            case 0x24A: G24A = v; return;
            case 0x22C: G22C = v; return;
            case 0x22E: G22E = v; return;
            case 0x230: G230 = v; return;
            case 0x4203: Step4203 = v; return;
            case 0x41C5: G41C5 = v; return;
            case 0x41C7: G41C7 = v; return;
            case 0x744: Cam744 = v; return;
            case 0x746: Cam746 = v; return;
            case 0x758: Heap.NUsed = v; return;
            case 0x75A: Heap.EndOff = v; return;
        }
        int f = w + Entities.CsToFile;
        zx[f] = (byte)v; zx[f + 1] = (byte)(v >> 8);
    }

    // es:[bp+off] de la entidad: acceso directo al heap (offsets >= Entity.Size caen en bloques vecinos, como en el original).
    static byte RdB(Entity e, int o) => e.B(o & 0xFFFF);
    static void WrB(Entity e, int o, byte v) => e.SetB(o & 0xFFFF, v);
    static void WrW(Entity e, int o, ushort v) { WrB(e, o, (byte)v); WrB(e, o + 1, (byte)(v >> 8)); }
}
