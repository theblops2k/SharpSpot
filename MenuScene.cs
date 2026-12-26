using Raylib_cs;
using System.Numerics;
namespace CoolSpotPort;

// Entidades del menu principal (2C93; zx.bum file = cs+0x200; docs/13 "Entidades del menu, 2026-10-23").
// 2C93 (observed): 2B8A(ax=2D38, bx=6C6E) = 20A1 (heap vacio) + BE5E (bloque 0 de 0x66 B = "jugador") con handler 2D38 y anim 6C6E (botella, se dibuja con 226B via [4233]/att.dat);
//   bloque 0x3A: handler 2D6F, anim 6918, ruta 798A, +30=0, X=Y=0x9BBE (rotulo de creditos: sprite + texto de janet.dat con la ola 2E63);
//   bloque 0x3A: handler 2CF9, anim 7051, ruta 7B1A, X=0xFFA8, Y=0x96, [D96]=di (Spot).
// Paso logico = bucle 9F59 (3 ticks): [41E7]++, 9A4E (cola vacia), 2172 (despacho; bloque 0 al final), 9AFA (cola), 226B (botella), 1F0C (copia 288x160 a (16,32)).
public sealed class MenuScene
{
    const ushort HBottle = 0x2D38, HSpot = 0x2CF9, HCredits = 0x2D6F, HCursor = 0x2BFB;
    public const int OffX = MenuBackground.OffsetX, OffY = MenuBackground.OffsetY, BufW = 0x120, BufH = 0xC0;   // BufH 0xC0: capturas del original muestran sprites hasta la fila ~190 (docs/13, 2026-10-23)
    static readonly sbyte[] Wave2E63 = { 0, 1, 1, 2, 2, 2, 1, 1, 0, -1, -1, -2, -2, -2, -1, -1 };   // cs:2E63 (16 bytes)

    readonly byte[] zx;
    readonly EntityHeap heap = new();
    readonly EntityUpdater up;
    readonly SpriteBank bank;
    readonly string text;          // [734] = janet.dat (1017: 10DA; pugsley.dat si [4251]!=0)
    readonly int lineCount;        // [77C] (2E73)
    ushort spotOff, g27A, g27C, g41E7, g4233;
    public Func<int> Row774 = () => 0;   // cs:[774] (fila activa del menu); lo usa el cursor de opciones (2BFB)
    readonly bool optionsScene;    // true = escena de opciones (2BC7: bloque 0 con handler 9FE2/anim 72D5 + cursor 2BFB), sin textos de creditos
    public ushort G41D5;           // 0 = sigue; 0xFFFF = fin de creditos (2E4E-2E53; 9F99 sale del bucle)
    public ushort[] LastBottleAnim = Array.Empty<ushort>();
    List<QueuedSprite> prevQ = new(), curQ = new();
    float prevBx, prevBy, curBx, curBy;

    readonly bool mapIntro;        // true = escena 29A8 (pantalla de mapa previa a la partida), false = menu principal (2C93)
    // 2ADB (docs/13, 2026-10-23): pantalla de carpeta del nivel, entre la carga del nivel y el juego. FolderLevel = [41D9]; -1 = no es 2ADB.
    public int FolderLevel { get; } = -1;

    public MenuScene(string originalDir, bool mapIntro = false, int folderLevel = -1, bool options = false)
    {
        this.mapIntro = mapIntro; optionsScene = options;
        zx = GameVersion.LoadZx(Path.Combine(originalDir, "zx.bum"));
        bank = new SpriteBank(originalDir, menu: true);
        up = new EntityUpdater(zx, heap) { Step4203 = 3 };   // 9F5F: [4203]=3
        up.ExtHandler = Handler;
        if (mapIntro)
        {
            text = ""; lineCount = 0;
            bank.Frames.RemoveRange(bank.CommonCount, bank.Frames.Count - bank.CommonCount);   // 29AB 0FF8: E5E2 descarta el banco del menu
            bank.Frames.AddRange(XunSprite.Load(Path.Combine(originalDir, "sprba.xun")));      // 0FF8: registra sprba.xun en 571..
            Build29A8();
            return;
        }
        if (folderLevel >= 0) { text = ""; lineCount = 0; FolderLevel = folderLevel; BuildFolder2ADB(folderLevel); return; }
        if (options) { text = ""; lineCount = 0; BuildOptions2BC7(); return; }
        text = System.Text.Encoding.Latin1.GetString(File.ReadAllBytes(Path.Combine(originalDir, "janet.dat")));
        lineCount = CountLines2E73();
        Build2C93();
    }

    // Pantalla de mapa (29A8-2A35, observed; se muestra UNA vez, entre el menu (04FE/2659) y la carga del nivel (0505 -> 050A/1386); NO se llama entre niveles:
    // 0685 -> 42DB -> 4A6D -> jmp 0510 salta 29A8). [708]/[70A] = li_newa (fondo 29BF, [70C]=0: sin cielo), camara [744]=0, [746]=0 en la 1a pasada y 0x20 en el bucle.
    // Jugador: BE5E (bloque 0, X/Y = [41E3]/[41E5] = 0 hypothesis) con handler 9FE2 y anim 6BE4; 8 entidades 9608 (handler 950C) con anim/ruta: ver tabla.
    static readonly (ushort Anim, ushort Path, ushort X, ushort Y)[] MapEntities2A36 =
    {
        (0x68CE, 0x0000, 0xBC, 0x52), (0x5BB0, 0x0000, 0x44, 0x42), (0x5C04, 0x781E, 0x78, 0x98), (0x5B4C, 0x0000, 0x60, 0x90),
        (0x5BB6, 0x79C6, 0x38, 0x88), (0x5A3C, 0x0000, 0xA3, 0xA9), (0x59EA, 0x0000, 0xCF, 0xB5), (0x6C62, 0x0000, 0xCF, 0xB5),   // 2A36-2AD7 (la ultima conserva [2EA]/[2EC] de la anterior)
    };

    readonly List<ushort> dbgOffs = new();   // depuracion: offsets de las 8 entidades de 2A36
    void Build29A8()
    {
        up.PlayerOff = 0;                                                      // BE7E: [41DF]=di (bloque 0; 72DD conserva +16..+1C, 7332)
        Build2B8A(0x9FE2, 0x6BE4);                                              // 29E1 20A1, 29E4 BE5E, 29E7-29EA handler 9FE2, 29EE-29F1 761C(6BE4)
        foreach (var m in MapEntities2A36)                                      // 29F4 -> 2A36
        {
            dbgOffs.Add(heap.Spawn9608(0x9FE2, m.Anim, m.Path, m.X, m.Y));           // ax = 0x9FE2 (restaurado por 761C; solo se guarda en +2, hypothesis irrelevante)
        }
        up.Cam744 = 0; up.Cam746 = 0;                                           // 29F7-29FD: [746]=[782]=0
        PreStep();                                                              // 2A01: 9FB8 (una pasada de dispatch con camara 0)
        topQ = new List<QueuedSprite>(curQ);                                    // 2A04: 1F0C con [782]=0 deja las filas VRAM 0..31 congeladas (el bucle copia a partir de la fila 32)
        up.Cam746 = 0x20;                                                       // 2A07-2A0F: [746]+=0x20 ([782] tambien)
    }

    // 2A04 (observed): 1a pasada (746=782=0) -> filas VRAM 0..31 = fondo + sprites de esa pasada; despues 782=0x20 y el bucle 9F59 solo reescribe filas 32..191.
    List<QueuedSprite> topQ = new();

    // 2ADB (decompiladofinal.c:4695-4719, observed en bytes): 2B8A(9FE2, 6ACE) + 9972(7C64+2*[41D9]) = entidades de la carpeta
    // (registros de 99E7 con camara); luego bucle 9F59 hasta el fin natural de la anim del bloque 0 (como 29A8).
    void BuildFolder2ADB(int level)
    {
        up.PlayerOff = 0;                                                       // BE7E (via 2B8A -> BE5E): [41DF]=di (bloque 0); 7332 (cmp bp,[41DF]) evita 9BD3 y conserva +16..+1C (+1C=0x20)
        Build2B8A(0x9FE2, 0x6ACE);                                              // 2B39-2B3F
        up.Cam744 = 0; up.Cam746 = 0x20;                                        // 2B8A: [744]=0 (2B8E), [746]+=0x20 (2BAE-2BB3, observed); 2B4E-2B58 no los toca
        Entities.SpawnEntityList(zx, heap, (ushort)(0x7C64 + 2 * level));       // 2B42-2B4B (9972)
        // Sin PreStep: 2ADB no llama a 9FB8 (la 1a pasada, en 2B8A, ocurre antes de crear las entidades); la 1a dispatch es la del bucle 9F59.
    }

    void PreStep()
    {
        up.SpriteQueue.Clear(); up.SpriteQueueBack.Clear(); up.DispatchAll_2172();
        prevQ = curQ; curQ = up.SpriteQueueBack.Concat(up.SpriteQueue).ToList();
    }

    // 27A7 con [424F]==0: espacio/Enter (27CF) -> [41D5]=2; con [424F]!=0 (demo) cualquier tecla -> [41D5]=1 (27C7).
    public void Key(bool confirm, bool anyKeyDemo)
    {
        if (G41D5 != 0) return;
        if (anyKeyDemo) G41D5 = 1; else if (confirm) G41D5 = 2;
    }

    public SpriteBank Bank => bank;
    public Dictionary<(SpriteFrame, byte), Texture2D> Textures { get; } = new();

    // 2E73: cuenta tramos imprimibles hasta 0x1A.
    int CountLines2E73()
    {
        int si = 0, cx = 0;
        byte Rd() => si < text.Length ? (byte)text[si++] : (byte)0x1A;
        for (;;)
        {
            byte al;
            do al = Rd(); while ((sbyte)al >= 0x20);
            cx++;
            for (;;)
            {
                al = Rd();
                if ((sbyte)al >= 0x20) break;       // 2E87 jge 2E7E
                if (al == 0x1A) return cx;          // 2E8B
            }
        }
    }

    // 2E93: si = inicio de la linea ax (0 = 0).
    int LineStart2E93(int ax)
    {
        int si = 0;
        if (ax == 0) return 0;
        byte Rd() => si < text.Length ? (byte)text[si++] : (byte)0x1A;
        for (int cx = ax; cx > 0; cx--)
        {
            byte al;
            do al = Rd(); while ((sbyte)al >= 0x20);       // 2EA0-2EA3
            do al = Rd(); while ((sbyte)al < 0x20 && si < text.Length + 2);   // 2EA5-2EA8
        }
        return si - 1;                                      // 2EAC dec si
    }

    // 2B8A: 20A1 + BE5E (bloque 0, 0x66 B; solo los campos relevantes) + handler (ax) + 761C(bx).
    void Build2B8A(ushort handler, ushort anim)
    {
        heap.NUsed = 0; heap.Wr16(0, 0x1000);                                   // 20A1
        ushort di = heap.AllocBlock(0x66);                                      // BE6E-BE71
        heap.InitDefaults(di, 0, Rd16(0x41E3), Rd16(0x41E5));                   // BE74 (220A)
        heap.Wr16(di + 2, 3); heap.Wr16(di + 0x16, 0xFFF4); heap.Wr16(di + 0x1A, 0x18); heap.Wr16(di + 0x18, 0xFFFF); heap.Wr16(di + 0x1C, 0x20);   // BE77-BEA2
        heap.WrB(di + 0x50, 0xFF); heap.WrB(di + 0x5D, 0xFF);
        heap.Wr16(di + 6, handler);                                             // 2BC0
        heap.SetAnimClear(di, anim);                                            // 2BC4 -> 761C
    }

    ushort Rd16(int cs) => (ushort)(zx[cs + Entities.CsToFile] | (zx[cs + Entities.CsToFile + 1] << 8));

    void Build2C93()
    {
        Build2B8A(HBottle, 0x6C6E);                                             // 2C93-2C99
        up.Cam746 = 0x20;                                                       // 2BAE-2BB3 (dentro de 2B8A, observed): [746]+=0x20
        ushort di = heap.AllocBlock(0x3A);                                      // 2C9C-2C9F
        heap.InitDefaults(di, 0x9BBE, 0x9BBE, 0x9BBE);                          // 2CA2-2CAD (ax=9BBE; X=Y=9BBE)
        heap.SetAnimClear(di, 0x6918); heap.SetField34(di, 0x798A);             // 2CB0-2CB9
        heap.Wr16(di + 6, HCredits); heap.WrB(di + 0x30, 0);                    // 2CBC-2CC5
        di = heap.AllocBlock(0x3A);                                             // 2CC9-2CCC
        heap.InitDefaults(di, 0, 0xFFA8, 0x96);                                 // 2CCF-2CDD (ax=0 hypothesis: solo Data02)
        spotOff = di;                                                           // 2CE0 [D96]
        heap.SetAnimClear(di, 0x7051); heap.SetField34(di, 0x7B1A);             // 2CE5-2CEE
        heap.Wr16(di + 6, HSpot);                                               // 2CF1-2CF4
    }

    // 2BC7-2BFA (observed, bytes verificados): 2B8A(ax=9FE2, bx=72D5) = 20A1 + BE5E (bloque 0, handler 9FE2, anim 72D5 = frame 0 en bucle, [744]=0, [746]=[782]=0x20);
    // cx=3A -> 20CE (bloque 0x3A); [2EA]=0x30, [2EC]=0 -> 220A; 761C(bx=5C04) anim del cursor; 767E(bx=781E) ruta; handler es:[di+6]=2BFB.
    // (220A recibe ax sin inicializar en 2BC7: se usa 0 = hypothesis, solo afecta a +2.) Sin PreStep: la 1a dispatch es la del bucle 9F59.
    void BuildOptions2BC7()
    {
        up.PlayerOff = 0;                                                       // BE7E: [41DF]=di (bloque 0), igual que 29A8/2ADB
        Build2B8A(0x9FE2, 0x72D5);                                              // 2BC7-2BCD
        up.Cam744 = 0; up.Cam746 = 0x20;                                        // 2B8E, 2BAE-2BB3
        ushort di = heap.AllocBlock(0x3A);                                      // 2BD0-2BD3
        heap.InitDefaults(di, 0, 0x30, 0);                                      // 2BD6-2BE4
        heap.SetAnimClear(di, 0x5C04); heap.SetField34(di, 0x781E);             // 2BE7-2BF0
        heap.Wr16(di + 6, HCursor);                                             // 2BF3-2BF6
    }

    // 2BFB-2C5A (bytes verificados): 72DD, 7512 (ruta 781E), objetivo = 12*[774] + cx + 0x48 (cx = contador vivo del despachador 2172, ver EntityUpdater.DispCx).
    // Si y < cx+0x48 (signed) -> y = cx+0x48; si no, y se acerca a obj en pasos de 2 (y>obj: -2; y<obj: +2; igual: 0). Encola +28 con volteo (9A70).
    void Cursor2BFB(Entity e)
    {
        ushort cx = up.DispCx;
        up.G2EA = e.X; up.G2EC = e.Y;                                           // 2BFB-2C07
        up.EntityAdvanceAnim_72DD(e); up.PathMove7512(e);                       // 2C0B, 2C0E
        ushort ax = up.G2EC; ushort t = (ushort)(cx + 0x48);                    // 2C11-2C15
        if ((short)ax < (short)t) ax = t;                                       // 2C18-2C1E
        else
        {
            ushort obj = (ushort)(12 * Row774() + t);                           // 2C20-2C32 (dx = obj)
            if (ax != obj) ax = (ushort)((short)ax > (short)obj ? ax - 2 : ax + 2);   // 2C33-2C3C
        }
        up.G2EC = ax;                                                           // 2C3F
        e.X = up.G2EA; e.Y = up.G2EC;                                           // 2C43-2C53
        ushort f = e.Frame28; if (e.Flip != 0) f ^= 0x8000;                     // 9A70
        up.Queue9A7F(f);
    }

    bool Handler(ushort h, ushort off)
    {
        var e = new Entity(heap, off);
        switch (h)
        {
            case HCursor: Cursor2BFB(e); return true;
            case HBottle: Bottle2D38(e); return true;
            case HSpot: Spot2CF9(e); return true;
            case HCredits: Credits2D6F(e); return true;
        }
        return false;
    }

    // 2D38: sigue a [D96] con (-0x30,-0x5A); 72DD; guarda X/Y; [4233] = +28.
    void Bottle2D38(Entity e)
    {
        var s = new Entity(heap, spotOff);
        up.G2EA = (ushort)(s.X - 0x30); up.G2EC = (ushort)(s.Y - 0x5A);         // 2D38-2D4F
        // 7332: con bp == [41DF] (esta entidad, bloque 0 de BE5E) 72DD NO llama a 9BD3: +16/+18/+1A/+1C/+1E conservan los valores de BE5E (+1C = 0x20).
        ushort w16 = e.W(0x16), w18 = e.W(0x18), w1a = e.W(0x1A), w1c = e.W(0x1C), w1e = e.W1E;
        up.EntityAdvanceAnim_72DD(e);                                           // 2D53
        e.SetW(0x16, w16); e.SetW(0x18, w18); e.SetW(0x1A, w1a); e.SetW(0x1C, w1c); e.W1E = w1e;
        e.X = up.G2EA; e.Y = up.G2EC;                                           // 2D56-2D62
        g4233 = e.Frame28;                                                      // 2D66-2D6A
    }

    // 2CF9: 72DD, 7512, guarda X/Y; encola 0x252 en (X,Y) y +28 en (X-0x14, Y+0xF).
    void Spot2CF9(Entity e)
    {
        up.G2EA = e.X; up.G2EC = e.Y;
        up.EntityAdvanceAnim_72DD(e); up.PathMove7512(e);                       // 2D09, 2D0C
        e.X = up.G2EA; e.Y = up.G2EC;
        up.Queue9A7F(0x252);                                                    // 2D1F-2D22
        up.G2EA = (ushort)(up.G2EA - 0x14); up.G2EC = (ushort)(up.G2EC + 0xF);  // 2D25-2D2B
        up.Queue9A7F(e.Frame28);                                                // 2D31-2D35 (jmp 9A7F)
    }

    // 2D6F: rotulo de creditos.
    void Credits2D6F(Entity e)
    {
        up.G2EA = e.X; up.G2EC = e.Y;                                           // 2D6F-2D7B
        var (wideL, wideR) = WideExtent?.Invoke() ?? (0, 0);                    // WIDESCREEN (no esta en el original): el avion nace wideR px mas a la derecha y su rotulo sigue visible hasta wideL px mas a la izquierda; ORIGINAL: (0,0)
        if ((short)up.G2EA < unchecked((short)0xCDA8))                          // 2D7F jge 2DB5
        {
            up.G22C = 0x80; up.G2EA = (ushort)(up.Random_F56D_CF(true) + 0x150 + wideR);   // 2D88-2D95 (CF=1: cmp sin signo [2EA]<0CDA8h en 2D7F, mov no toca flags)
            up.G22C = 0x14; up.G2EC = (ushort)(up.Random_F56D_CF(false) + 0x3B);    // 2D99-2DA6
            if (G41D5 != 0) return;                                             // 2DAC-2DB1 jne 2E62
        }
        up.EntityAdvanceAnim_72DD(e); up.PathMove7512(e);                       // 2DB5, 2DB8
        e.X = up.G2EA; e.Y = up.G2EC;                                           // 2DBB-2DC7
        ushort ax = e.Frame28; if (e.Flip != 0) ax ^= 0x8000;                   // 9A70
        up.Queue9A7F(ax);                                                       // 9A7F
        up.G2EA = (ushort)(up.G2EA + 0x3C);                                     // 2DCE
        g27A = (ushort)(up.G2EC - 4); g27C = g41E7;                             // 2DD4-2DE3
        int si = LineStart2E93(e.B(0x30));                                      // 2DEC-2DF2
        for (;;)
        {
            int bx = g27C & 0xF; g27C++;                                        // 2DF5-2DFF
            up.G2EC = (ushort)((sbyte)Wave2E63[bx] + g27A);                     // 2E02-2E0D
            byte al = si < text.Length ? (byte)text[si] : (byte)0;              // 2E11-2E13
            if ((sbyte)al < 0x20) break;                                        // 2E18 jl 2E3A
            if (al != 0x20)                                                     // 2E1A je 2E2F
            {
                ushort f = al <= 0x39 ? (ushort)((al & 0xF) + 1) : (ushort)((al & 0x1F) + 0xA);   // 2E1C-2E29
                up.Queue9A7F(f);                                                // 2E2C
            }
            up.G2EA = (ushort)(up.G2EA + 0x10); si++;                           // 2E2F-2E37
        }
        if ((short)up.G2EA > -0x14 - wideL) return;                             // 2E3A-2E40
        int nx = e.B(0x30) + 1;                                                 // 2E42-2E48
        byte nb = (byte)nx;
        if (nx == lineCount) { G41D5 = 0xFFFF; nb = 0xFF; }                     // 2E49-2E53 (al = 0xFF)
        e.SetB(0x30, nb); e.X = 0x8AD0;                                         // 2E57-2E5E
    }

    // Un paso logico (bucle 9F59 sin fondo/entrada).
    public void Step()
    {
        if (mapIntro || FolderLevel >= 0 || optionsScene)
        {
            if (G41D5 != 0) return;
            g41E7++; MenuBackground.AdvanceRipple();                            // 9F70; 2FAC (9FBB)
            up.SpriteQueue.Clear(); up.SpriteQueueBack.Clear();                 // 9FB8 -> 9A4E
            up.DispatchAll_2172();                                              // 2172
            prevQ = curQ; curQ = up.SpriteQueueBack.Concat(up.SpriteQueue).ToList();   // 9AFA
            var pb = new Entity(heap, 0);
            prevBx = curBx; prevBy = curBy;
            curBx = (short)pb.X; curBy = (short)(pb.Y + pb.W(0x1C));            // 226B
            g4233 = up.RdCs(0x4233);
            if (pb.Anim24 == 0) G41D5 = 0xFFFF;                                 // 9F99-9FB0: heap718:[0x24]==0 -> fin natural
            return;
        }
        g41E7++; MenuBackground.AdvanceRipple();                                // 9F70; 2FAC (9FBB)
        up.SpriteQueue.Clear(); up.SpriteQueueBack.Clear();                     // 9A4E
        up.DispatchAll_2172();                                                  // 2172
        prevQ = curQ; curQ = up.SpriteQueueBack.Concat(up.SpriteQueue).ToList();   // 9AFA
        prevBx = curBx; prevBy = curBy;
        var b = new Entity(heap, 0);
        curBx = (short)b.X; curBy = (short)(b.Y + b.W(0x1C));                  // 226B: x=+0E-[744], y=+10+[+1C]
    }

    // Prueba sintetica (--test-menu-interp): la cola del menu se empareja con Interp.QueuePos. Invariantes: alpha=1 -> posicion actual; alpha=0.5 -> dentro del rango [prev,cur] de la pareja, sin NaN.
    public static int SelfTestInterp(string originalDir)
    {
        var s = new MenuScene(originalDir); int bad = 0, steps = 0, resized = 0, withEnt = 0, paired = 0;
        for (int k = 0; k < 120; k++)
        {
            s.Step(); steps++;
            QueuedSprite[] cur = s.curQ.ToArray(), prev = s.prevQ.ToArray();
            if (cur.Length != prev.Length) resized++;
            var used = new bool[prev.Length];
            for (int i = 0; i < cur.Length; i++)
            {
                if (cur[i].Ent != 0) withEnt++;
                var (x1, y1) = Interp.QueuePos(prev, cur, i, 1f);
                var (xh, yh) = Interp.QueuePos(prev, cur, i, 0.5f, used);
                var (x0, y0) = Interp.QueuePos(prev, cur, i, 0f);
                float cx = (short)cur[i].X, cy = (short)cur[i].Y;
                if (x1 != cx || y1 != cy) bad++;
                if (float.IsNaN(xh) || float.IsNaN(yh)) bad++;
                if (xh < Math.Min(x0, cx) - 0.01f || xh > Math.Max(x0, cx) + 0.01f || yh < Math.Min(y0, cy) - 0.01f || yh > Math.Max(y0, cy) + 0.01f) bad++;
                if (x0 != cx || y0 != cy) paired++;
            }
        }
        // Cursor de opciones (2BFB): cx = 1 (nUsed=2 -> dec cx), objetivo = 12*[774] + cx + 0x48; y<t -> y=t; si no pasos de 2.
        {
            int row = 0; var o = new MenuScene(originalDir, options: true) { Row774 = () => row };
            var cur = new Entity(o.heap, 0x66); int cb = 0;
            o.Step(); if ((short)cur.Y != 0x49) { bad++; cb++; }                                  // y=0 < t -> y = t = 0x49 (2C1A-2C1E)
            row = 3; for (int k = 0; k < 18; k++) { o.Step(); if ((short)cur.Y != Math.Min(0x49 + 2 * (k + 1), 0x49 + 36)) { bad++; cb++; } }   // sube de 2 en 2 hasta 0x49+36
            row = 1; for (int k = 0; k < 12; k++) { o.Step(); if ((short)cur.Y != Math.Max(0x49 + 36 - 2 * (k + 1), 0x49 + 12)) { bad++; cb++; } }   // y>obj: -2
            Console.WriteLine($"menu-cursor 2BFB: violaciones={cb} y={(short)cur.Y}");
        }
        Console.WriteLine($"menu-interp: pasos={steps} cambios de tamano de cola={resized} entradas con Ent={withEnt} interpoladas={paired} violaciones={bad}");
        Console.WriteLine(bad == 0 ? "OK" : "FALLO"); return bad == 0 ? 0 : 1;
    }

    public IEnumerable<string> Debug()
    {
        yield return $"menuScene: bloques={heap.NUsed} cola={curQ.Count} G41D5=0x{G41D5:X4} lineas={lineCount} commonN={bank.CommonCount} frames={bank.Frames.Count}";
        foreach (var q in curQ)
        {
            yield return $"  cola sprite=0x{q.Sprite:X4} pos=({(short)q.X},{(short)q.Y})";
            foreach (var (fr, xo, dy) in bank.FramParts(q.Sprite)) yield return $"    parte {(fr == null ? "NULL" : $"{fr.Width}x{fr.Height}")} xo={xo} dy={dy}";
        }
        yield return $"  botella 4233=0x{g4233:X4} pos=({curBx},{curBy})";
        if (bank.Player(g4233, out SpriteFrame dbf, out bool _, out int dxo, out int dyo)) yield return $"  spot frame {dbf.Width}x{dbf.Height} xOff={dxo} yOff={dyo}";
        { var sp = new Entity(heap, 0); yield return $"  spot Y={(short)sp.Y} W1C={(short)sp.W(0x1C)} W16={(short)sp.W(0x16)} W18={(short)sp.W(0x18)} W1A={(short)sp.W(0x1A)}"; }
        foreach (ushort o in dbgOffs) { var e = new Entity(heap, o); yield return $"  ent off={o:X4} anim24={e.Anim24:X4} anim26={e.Anim26:X4} frame28={e.Frame28:X4} X={(short)e.X} Y={(short)e.Y} flip2E={e.W(0x2E):X4} W1C={e.W(0x1C):X4}"; }
        foreach (string s in up.Unported.Select(h => $"  handler sin portar 0x{h:X4}")) yield return s;
    }

    internal static int WideClipL, WideClipR;
    internal static Func<(int L, int R)>? WideExtent;   // WIDESCREEN: columnas de buffer extra a cada lado de 0..BufW hasta los bordes de la ventana (Program.MenuWideExtent); null o (0,0) = ORIGINAL

    static void DrawClipped(Texture2D tex, bool flip, float x, float y, float yMin = 32, float yMax = BufH)
    {
        // Recorte al buffer 288x160 ([2E4]=0x120; DC0D) trasladado a VRAM (16,32) (1F0C). Coordenadas de pantalla visible (VRAM desde x=16): y >= 32.
        // yMin/yMax: banda de filas VRAM que escribe la pasada (la 1a pasada de 29A8, con [782]=0, solo conserva las filas 0..31).
        // WIDESCREEN (no esta en el original): WideClipL/R = columnas de buffer extra a cada lado (0 en ORIGINAL => recorte 0..BufW identico); Program.RenderSceneFrame las fija solo durante la pasada ancha.
        float x0 = MathF.Max(x, -WideClipL), y0 = MathF.Max(y, yMin), x1 = MathF.Min(x + tex.Width, BufW + WideClipR), y1 = MathF.Min(y + tex.Height, yMax);
        if (x1 <= x0 || y1 <= y0) return;
        float sx = x0 - x, sy = y0 - y, w = x1 - x0, h = y1 - y0;
        if (flip) sx = tex.Width - sx - w;
        Raylib.DrawTextureRec(tex, new Rectangle(sx, sy, flip ? -w : w, h), new Vector2(OffX + x0, OffY + y0), Color.White);
    }

    // 9A9A: [30A] = seg720[sprite & 0x7FF]. La tabla cs:4A9C (16C1-16D9) rellena 603 bytes: el ultimo registro (3, 0x253) con siguiente pos 0x25B escribe 0x30 en 595..602,
    // asi que el avion (0x258 = 600) usa 0x30 (observed en bytes; li_rgb[0x31..0x3F] = negro/grises/azules, coherente con la captura). Pal720 (EntityUpdate.BuildPal720) ya lo reproduce.
    static byte QPal(QueuedSprite q) => (byte)q.Seg720Byte;   // 0x252 (botella) = 0x10 verde, 0x24D = 0x20, 0x258 (avion) = 0x30 (observed en tabla cs:4A9C)

    Texture2D Tex(SpriteFrame fr, Color[] pal, byte add = 0)
    {
        var key = (fr, add);
        if (!Textures.TryGetValue(key, out Texture2D t)) Textures[key] = t = BuildTexture(fr, pal, add);
        return t;
    }

    static Texture2D BuildTexture(SpriteFrame frame, Color[] palette, byte add = 0)
    {
        Image image = Raylib.GenImageColor(frame.Width, frame.Height, new Color(0, 0, 0, 0));
        for (int y = 0; y < frame.Height; y++)
            for (int x = 0; x < frame.Width; x++)
            {
                byte index = frame.Pixels[y * frame.Width + x];
                if (index != 0) Raylib.ImageDrawPixel(ref image, x, y, palette[(byte)(index + add)]);   // blitter: nibble + [30A]
            }
        Texture2D texture = Raylib.LoadTextureFromImage(image);
        Raylib.UnloadImage(image);
        return texture;
    }

    // 9AFA/9B34 + 226B. Paleta [30A]: 0 (hypothesis: [720] del menu sin inicializar; la cola guarda seg720 del nivel).
    public void Draw(Color[] pal, float alpha)
    {
        // 29A8: filas VRAM 0..31 congeladas de la 1a pasada (746=782=0: y_vram = y_mundo), debajo de la pasada viva.
        foreach (QueuedSprite q in topQ)
        {
            bool tflip = (q.Sprite & 0x8000) != 0;
            float ty0 = MathF.Round((short)q.Y);
            foreach (var (fr, xOff, dy) in bank.FramParts(q.Sprite))
            {
                float ty = ty0 + dy;                                // 9B97: [2EC] se restaura en cada parte (dy no se acumula)
                if (fr == null) continue;
                float tx = MathF.Round((short)q.X);
                if (xOff != 0) tx += tflip ? -fr.Width + 1 - xOff : xOff;
                DrawClipped(Tex(fr, pal, QPal(q)), tflip, tx, ty, 0, 32);
            }
        }
        QueuedSprite[] cur = curQ.ToArray(), prev = prevQ.ToArray();
        var used = new bool[prev.Length];
        for (int i = 0; i < cur.Length; i++)
        {
            QueuedSprite q = cur[i];
            var (qx, qy) = Interp.QueuePos(prev, cur, i, alpha, used);   // pareja por entidad (QueuedSprite.Ent) o por sprite; mismo mecanismo que Program.DrawQueue
            bool flip = (q.Sprite & 0x8000) != 0;
            float y0 = MathF.Round(qy);
            foreach (var (fr, xOff, dy) in bank.FramParts(q.Sprite))
            {
                float y = y0 + dy;                                  // 9B97: [2EC] se restaura en cada parte (dy no se acumula)
                if (fr == null) continue;
                float x = MathF.Round(qx);
                if (xOff != 0) x += flip ? -fr.Width + 1 - xOff : xOff;
                // 9B80-9B85: y_buffer = y_mundo - [746]; 1F0C copia el buffer a la fila [782]. Con [746]=[782]=0x20 (29A8 tras 2A0F, 2ADB tras 2B8A, menu): y_vram = y_mundo (sin desplazamiento extra).
                DrawClipped(Tex(fr, pal, QPal(q)), flip, x, y);
            }
        }
        if (bank.Player(g4233, out SpriteFrame bf, out bool bflip, out int xOff2, out int yOff))   // 226B -> 22BF
        {
            float bx = prevBx + (curBx - prevBx) * alpha, by = prevBy + (curBy - prevBy) * alpha;
            float left = MathF.Round(bx), top = MathF.Round(by + yOff) + 32;   // 226B: sin resta de [746] (camara 0x20), pero el buffer se copia a y=32: +32
            if (xOff2 != 0) left += bflip ? -bf.Width + 1 - xOff2 : xOff2;
            DrawClipped(Tex(bf, pal), bflip, left, top);   // 22F1: [30A]=0 (Spot rojo)
        }
        if (optionsScene) DrawOptionsTitle2537(pal);   // handler [778]=2751 (despues de 226B, antes de 1F0C)
    }

    // 2751-2765 (bytes verificados): [2EA]=0x52, [2EC]=2, bx=07D1 ("options$") -> 2537. Por letra: sprite relativo (c & 1F) + 155h de ascii.xun (Frames[idx]) con DC0D en (x, y) y de nuevo en (x, y + A0h),
    // [30A]=0 (2537), x += 12h. Coordenadas de buffer 288x160 -> VRAM (16,32) via 1F0C; la 2a pasada (y_buffer = A2h >= [2DF] = A0h) queda fuera del buffer (DrawClipped la descarta).
    void DrawOptionsTitle2537(Color[] pal)
    {
        int x = 0x52;
        foreach (char c in "options")
        {
            int idx = (c & 0x1F) + 0x155;
            if (idx < bank.Frames.Count)
            {
                Texture2D t = Tex(bank.Frames[idx], pal);
                DrawClipped(t, false, x, 2 + 32);
                DrawClipped(t, false, x, 2 + 0xA0 + 32);
            }
            x += 0x12;
        }
    }
}
