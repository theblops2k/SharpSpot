namespace CoolSpotPort;

// Heap de entidades: segmento cs:[718], 0x1000 bytes. nUsed = cs:[758], endOff = cs:[75A].
// Cabecera word por bloque: bit15=1 usado (tamano &0x7FF), bit15=0 libre. Acceso fuera de 0x1000: lectura 0 / escritura ignorada
// (TODO: el original no comprueba limites; el tamano real del segmento no esta verificado).
public sealed class EntityHeap
{
    public const int Size = 0x1000;
    public readonly byte[] Data = new byte[Size];
    public ushort NUsed;       // cs:[758]
    public ushort EndOff;      // cs:[75A]

    public byte RdB(int o) { o &= 0xFFFF; return o < Size ? Data[o] : (byte)0; }
    public void WrB(int o, byte v) { o &= 0xFFFF; if (o < Size) Data[o] = v; }
    public ushort Rd16(int o) => (ushort)(RdB(o) | (RdB(o + 1) << 8));
    public void Wr16(int o, ushort v) { WrB(o, (byte)v); WrB(o + 1, (byte)(v >> 8)); }

    // FUNC_HeapAllocBlock (cs:20CE-213E). Devuelve di = offset del bloque.
    public ushort AllocBlock(ushort cx)
    {
        ushort di = 0, bx = NUsed, bp, ax;
        if (bx != 0)
        {
            bp = 0xFFFF;
            for (;;)
            {
                ax = Rd16(di);
                if ((short)ax < 0)
                {
                    bp = ax;
                    di = (ushort)(di + (ax & 0x7FF));
                    if (--bx == 0) break;
                    continue;
                }
                if (ax == cx) goto mark;
                if ((short)ax > (short)cx) { Wr16((ushort)(di + cx), (ushort)(ax - cx)); goto mark; }
                if ((short)bp < 0) { bp = di; di = (ushort)(di + ax); }
                else { di = bp; Wr16(di, (ushort)(Rd16(di) + ax)); bp = 0xFFFF; }
            }
        }
        di = (ushort)(di + cx);
        Wr16(di, (ushort)(0x1000 - di));
        EndOff = di;
        di = (ushort)(di - cx);
    mark:
        Wr16(di, (ushort)(cx | 0x8000));
        NUsed++;
        return di;
    }

    // FUNC_EntityFree_213F (cs:213F-215F). Ruta de error 2161 (cs:[2C7]=0, EA43, F523) no portada.
    public void Free(ushort bp)
    {
        ushort ax = Rd16(bp);
        if ((short)ax < 0)
        {
            ax &= 0x7FF;
            if (ax != 0) { Wr16(bp, ax); NUsed--; return; }
        }
        // TODO 2161: cs:[2C7]=0, FUNC_ClearVideoRegion_EA43, FUNC_SetBorderColor (bloque ya libre / tamano 0).
    }

    // FUNC_EntityInitDefaults (cs:220A-224D). g2EA/g2EC = cs:[2EA]/[2EC].
    public void InitDefaults(ushort di, ushort ax, ushort g2EA, ushort g2EC)
    {
        Wr16(di + 2, ax); Wr16(di + 4, 0); Wr16(di + 0xC, 0); Wr16(di + 0x34, 0); Wr16(di + 0x1E, 0);
        WrB(di + 0x2E, 0); Wr16(di + 0x20, 1);
        Wr16(di + 6, 0x2268); Wr16(di + 8, 0x2268); Wr16(di + 0xA, 0x2265);
        Wr16(di + 0xE, g2EA); Wr16(di + 0x10, g2EC);
    }

    // FUNC_EntitySetAnimClear (cs:761C-7650).
    public void SetAnimClear(ushort di, ushort bx)
    {
        Wr16(di + 0x28, 0); Wr16(di + 0x2A, 0); Wr16(di + 0x2C, 0); Wr16(di + 0x38, 0); Wr16(di + 0x36, 0);
        WrB(di + 0x2F, 0); WrB(di + 0x30, 0); WrB(di + 0x31, 0); WrB(di + 0x32, 0);
        Wr16(di + 0x24, bx); Wr16(di + 0x26, bx);
    }

    // FUNC_EntitySetField34 (cs:767E-768E).
    public void SetField34(ushort di, ushort bx) { Wr16(di + 0x34, bx); Wr16(di + 0x38, 0); Wr16(di + 0x36, 0); }

    // FUNC_SpawnEntity_9608 (cs:9608-961D).
    public ushort Spawn9608(ushort ax, ushort bx, ushort dx, ushort g2EA, ushort g2EC)
    {
        ushort di = AllocBlock(0x3A);
        InitDefaults(di, ax, g2EA, g2EC);
        Wr16(di + 6, 0x950C);
        SetAnimClear(di, bx);
        SetField34(di, dx);
        return di;
    }

    // FUNC_SpawnEntity_CC5A (cs:CC5A-CC6E).
    public ushort SpawnCC5A(ushort ax, ushort g2EA, ushort g2EC)
    {
        ushort di = AllocBlock(0x3C);
        InitDefaults(di, ax, g2EA, g2EC);
        Wr16(di + 0x3A, ax);
        Wr16(di + 6, 0xCC6F);
        return di;
    }
}

// Entidad = vista sobre el bloque del heap en Off. Solo offsets escritos en decompiladofinal.c; el resto: W()/B() directos
// (campos sin nombre bp+00, +3A, +51, +53, +59, +5A, +62; semantica no verificada).
public sealed class Entity
{
    public const int Size = 0x3A;
    public readonly EntityHeap Heap;
    public readonly ushort Off;
    public Entity(EntityHeap heap, ushort off) { Heap = heap; Off = off; }

    public ushort W(int o) => Heap.Rd16((ushort)(Off + o));
    public void SetW(int o, ushort v) => Heap.Wr16((ushort)(Off + o), v);
    public byte B(int o) => Heap.RdB((ushort)(Off + o));
    public void SetB(int o, byte v) => Heap.WrB((ushort)(Off + o), v);

    public ushort Data02 { get => W(0x02); set => SetW(0x02, value); }   // ax de 220A (en SpawnEntityList = y)
    public ushort W04 { get => W(0x04); set => SetW(0x04, value); }
    public ushort W0C { get => W(0x0C); set => SetW(0x0C, value); }
    public ushort W1E { get => W(0x1E); set => SetW(0x1E, value); }
    public ushort W20 { get => W(0x20); set => SetW(0x20, value); }
    public ushort Handler { get => W(0x06); set => SetW(0x06, value); }      // SpawnEntityList: 0x99E7
    public ushort Handler08 { get => W(0x08); set => SetW(0x08, value); }
    public ushort Handler0A { get => W(0x0A); set => SetW(0x0A, value); }
    public ushort X { get => W(0x0E); set => SetW(0x0E, value); }
    public ushort Y { get => W(0x10); set => SetW(0x10, value); }
    public ushort Anim24 { get => W(0x24); set => SetW(0x24, value); }
    public ushort Anim26 { get => W(0x26); set => SetW(0x26, value); }
    public ushort Frame28 { get => W(0x28); set => SetW(0x28, value); }
    public ushort W2A { get => W(0x2A); set => SetW(0x2A, value); }
    public ushort W2C { get => W(0x2C); set => SetW(0x2C, value); }
    public byte Flip { get => B(0x2E); set => SetB(0x2E, value); }
    public ushort Field34 { get => W(0x34); set => SetW(0x34, value); }
    public ushort W36 { get => W(0x36); set => SetW(0x36, value); }
    public ushort Counter38 { get => W(0x38); set => SetW(0x38, value); }
    public bool Freed => (W(0) & 0x8000) == 0;   // cabecera de heap: bit15=0 libre

    public override string ToString() =>
        $"off=0x{Off:X4} x={(short)X} y={(short)Y} flip={Flip} handler=0x{Handler:X4} anim=0x{Anim24:X4} field34=0x{Field34:X4} data02=0x{Data02:X4}";
}

public static class Entities
{
    // Tabla de registros: cs:85D2 -> archivo zx.bum 0x87D2 (cs + 0x200).
    public const int CsToFile = 0x200;
    public const ushort SpawnListPtrAddr = 0x7C86;   // cs:[7C86] = 0x85D2 (observed)
    public const ushort SpawnHandler = 0x99E7;

    static ushort Rd16(byte[] zx, int csOff) => (ushort)(zx[csOff + CsToFile] | (zx[csOff + CsToFile + 1] << 8));

    // FUNC_Script_SpawnEntityList (cs:9972). Registro: anim, dx, x, y, flip (words); anim 0xFFFF = fin.
    // Cada entidad se reserva en el heap con FUNC_HeapAllocBlock; List<Entity> son vistas sobre el heap.
    // Se omiten los guardados de cs:[2EA]/[2EC] (se restauran al salir).
    public static List<Entity> SpawnEntityList(byte[] zx, EntityHeap heap, ushort ptrAddr = SpawnListPtrAddr)
    {
        var list = new List<Entity>();
        int bp = Rd16(zx, ptrAddr);
        for (;;)
        {
            ushort anim = Rd16(zx, bp); bp += 2;
            if (anim == 0xFFFF) break;
            ushort dx = Rd16(zx, bp); bp += 2;
            ushort x = Rd16(zx, bp); bp += 2;
            ushort y = Rd16(zx, bp); bp += 2;
            ushort flip = Rd16(zx, bp); bp += 2;
            ushort di = heap.AllocBlock(Entity.Size);                    // 9994
            ushort g2EA = (ushort)(x - 0x10);
            heap.InitDefaults(di, y, g2EA, y);                           // 99BA (ax=y)
            var e = new Entity(heap, di);
            e.Flip = (byte)flip;                                         // 99C4
            e.Handler = SpawnHandler;                                    // 99C8
            heap.SetAnimClear(di, anim);                                 // 99CF
            heap.SetField34(di, dx);                                     // 99D2
            list.Add(e);
            // handler 0x99E7: ver EntityUpdater.CameraSprite_99E7 (completo, bytes 26 8B 46 0E .. verificados); prueba: --test-cam99e7
        }
        return list;
    }

    // Prueba: imprime las entidades de la lista cs:[7C86].
    public static void RunTest(string zxPath)
    {
        byte[] zx = File.ReadAllBytes(zxPath);
        Console.WriteLine($"cs:[7C86] = 0x{Rd16(zx, SpawnListPtrAddr):X4} (esperado 0x85D2)");
        var heap = new EntityHeap();
        var list = SpawnEntityList(zx, heap);
        Console.WriteLine($"Heap: nUsed={heap.NUsed} endOff=0x{heap.EndOff:X4}");
        Console.WriteLine($"Entidades creadas: {list.Count}");
        for (int i = 0; i < list.Count; i++) Console.WriteLine($"[{i}] {list[i]}");
    }

    // Prueba: n pasos de FUNC_EntityCameraSprite_99E7 sobre la lista, cámara 744/746 = 0 (parámetros).
    // Prueba del handler 950C (9812 / 9880 / liberación). Cámara 0: ventana X [-120,408], Y [-64,224].
    public static void RunScrollTest(string zxPath)
    {
        byte[] zx = File.ReadAllBytes(zxPath);
        var heap = new EntityHeap();
        var upd = new EntityUpdater(zx, heap);
        var a = new Entity(heap, heap.Spawn9608(0, 0x592C, 0x7878, 100, 100));                 // dentro
        var b = new Entity(heap, heap.Spawn9608(0, 0x592C, 0x7878, 600, 100));                 // fuera, flag 0x200
        b.SetW(0x0C, 0x200); b.SetW(0x12, 50); b.SetW(0x14, 60);
        var c = new Entity(heap, heap.Spawn9608(0, 0x592C, 0x7878, 600, 100));                 // fuera, sin flag
        var d = new Entity(heap, heap.Spawn9608(0, 0x592C, 0x7878, 100, 100));                 // dentro, Anim24=0
        d.Anim24 = 0;
        string[] names = { "A dentro", "B fuera+flag", "C fuera", "D sin anim" };
        var all = new[] { a, b, c, d };
        for (int s = 1; s <= 2; s++)
        {
            upd.DispatchAll_2172();
            Console.WriteLine($"paso {s}:");
            for (int i = 0; i < all.Length; i++)
                Console.WriteLine($"  {names[i]}: " + (all[i].Freed ? "liberada" : $"X={(short)all[i].X} Y={(short)all[i].Y} handler=0x{all[i].Handler:X4}"));
        }
        foreach (var h in upd.Unported) Console.WriteLine($"  handler sin portar: 0x{h:X4}");
    }

    // Prueba sintetica 99E7: --test-cam99e7. Esperado (a mano desde los bytes 99E7-9A4D): con cam=(10,20) y entidad en (100,50),
    // la cola recibe el sprite en (110,70+dyPath+1) [9A05-9A12 suman la camara antes de 72DD/7512/9A7F, 9A8D-9A9A usan 2EA y 2EC+1];
    // tras el paso es:[+0E]/[+10] se restauran restando la camara (9A24-9A31) => X,Y = posicion de path (7512 puede moverla);
    // Observed con path 7878: dyPath=-6 => cola (110,65), X=100 Y=44, A viva; el movimiento de 7512 ocurre con coords ya desplazadas.
    // con +34==0 o +24==0 -> 9A47 libera (213F).
    public static void RunCam99E7Test(string zxPath)
    {
        byte[] zx = File.ReadAllBytes(zxPath);
        var heap = new EntityHeap();
        var upd = new EntityUpdater(zx, heap) { Cam744 = 10, Cam746 = 20 };
        var a = new Entity(heap, heap.Spawn9608(0, 0x592C, 0x7878, 100, 50));
        a.Handler = 0x99E7;
        var b = new Entity(heap, heap.Spawn9608(0, 0x592C, 0x7878, 100, 50)); b.Handler = 0x99E7; b.Field34 = 0;
        var c = new Entity(heap, heap.Spawn9608(0, 0x592C, 0x7878, 100, 50)); c.Handler = 0x99E7; c.Anim24 = 0;
        Console.WriteLine($"antes: A=({a.X},{a.Y}) +34={a.Field34:X4} +24={a.Anim24:X4}");
        upd.SpriteQueue.Clear();
        bool ra = upd.CameraSprite_99E7(a), rb = upd.CameraSprite_99E7(b), rc = upd.CameraSprite_99E7(c);
        Console.WriteLine($"A vive={ra} X={(short)a.X} Y={(short)a.Y} cola={upd.SpriteQueue.Count}" +
            (upd.SpriteQueue.Count > 0 ? $" q0=(x={upd.SpriteQueue[0].X},y={upd.SpriteQueue[0].Y})" : ""));
        Console.WriteLine($"B(+34=0) vive={rb} libre={b.Freed}; C(+24=0) vive={rc} libre={c.Freed}");
    }

    // Prueba de 6F5E (rafaga de escombros): crea 7 entidades (3E bytes, handler 9246) y 9972 al final.
    public static void RunDebrisTest(string zxPath)
    {
        byte[] zx = File.ReadAllBytes(zxPath);
        var heap = new EntityHeap();
        var upd = new EntityUpdater(zx, heap) { G2EA = 0x0100, G2EC = 0x0080 };
        int before = heap.NUsed;
        upd.SpawnDebrisBurst_6F5E(false);
        Console.WriteLine($"bloques antes={before} despues={heap.NUsed} (delta={heap.NUsed - before})");
        ushort off = 0;
        for (int i = 0; i < heap.NUsed; i++)
        {
            ushort hdr = heap.Rd16(off);
            var e = new Entity(heap, off);
            if ((hdr & 0x8000) != 0)
                Console.WriteLine($"  [{i}] off=0x{off:X4} handler=0x{e.Handler:X4} x={(short)e.X} y={(short)e.Y} w3A={(short)e.W(0x3A)} w3C={(short)e.W(0x3C)}");
            off = (ushort)(off + (hdr & 0x7FF));
        }
        foreach (var h in upd.Unported) Console.WriteLine($"  handler sin portar: 0x{h:X4}");
    }

    public static void RunUpdateTest(string zxPath, int steps, ushort cam744 = 0, ushort cam746 = 0)
    {
        byte[] zx = File.ReadAllBytes(zxPath);
        var heap = new EntityHeap();
        var list = SpawnEntityList(zx, heap);
        var upd = new EntityUpdater(zx, heap) { Cam744 = cam744, Cam746 = cam746 };
        Console.WriteLine($"Entidades: {list.Count}  cam=({cam744},{cam746})  cs:[4203]={upd.Step4203}");
        for (int s = 0; s < steps; s++)
        {
            upd.SpriteQueue.Clear();
            upd.DispatchAll_2172();                                    // recorrido del heap (2172), incluye spawns de cmd 7
            foreach (var h in upd.Unported) Console.WriteLine($"  handler sin portar: 0x{h:X4}");
            Console.WriteLine($"paso {s + 1}: " + string.Join(" ", list.Select((e, i) =>
                e.Freed ? $"[{i}]free" : $"[{i}]({(short)e.X},{(short)e.Y})")) + $" cola={upd.SpriteQueue.Count}");
        }
    }
}
