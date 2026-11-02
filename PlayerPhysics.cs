namespace CoolSpotPort;

// Física del jugador: solo lo verificado en bytes (docs/12). El resto queda marcado.
public sealed class PlayerPhysics
{
    // Tabla de salto: zx.bum archivo 0xD264, 8 bytes por entrada, dy = word con signo en +4.
    public static readonly int[] JumpDy =
    {
        0, 0,                                  // 0..1
        -12, -12, -12, -12, -12, -12, -12, -12, -12, // 2..10
        -9, -6, -4, -2, -1,                    // 11..15
        0,                                     // 16
        1, 2, 4, 6, 8, 10, 12, 14, 14          // 17..25
    };
    public const int JumpTableLength = 26;
    const int JumpTableLength1 = JumpTableLength - 1;
    // Flag (+6, word con signo) < 0, verificado en archivo 0xD264+8*i+6: i=2, 4..11 = 0xFFFF; resto 0.
    static readonly bool[] JumpFlagNeg = BuildFlagNeg();
    static bool[] BuildFlagNeg()
    {
        var f = new bool[JumpTableLength];
        f[2] = true;
        for (int i = 4; i <= 11; i++) f[i] = true;
        return f;
    }

    public const int WalkSpeed = 4;   // px por paso lógico (docs/12 §12)
    public const int RunSpeed = 8;    // no verificado en uso (estado de correr no implementado)

    public const int StartX = 124;    // docs/08, inicio nivel 0
    public const int StartY = 751;
    // Caja del jugador (docs/12 §2): pie = Y + BoxY18 + BoxY1C. Origen de la caja: por verificar.
    public const int BoxY18 = -1;
    public const int BoxY1C = 32;
    public const int FootOffset = BoxY18 + BoxY1C;

    // Colisión vertical del nivel 1 (grafo player.ground_collision; zx_dis.txt:14549 y 17A2).
    static LevelCollision? _level;
    public static LevelCollision Level => _level ??= LevelCollision.LoadLevel1();

    public int X = StartX;
    public int Y = StartY;
    public int JumpIndex;             // 0 = en suelo
    public bool InAir => JumpIndex != 0;

    // Un paso lógico. jumpHeld = botón de salto pulsado; jumpPressed = flanco de pulsación.
    public void Step(int moveDir, bool jumpPressed, bool jumpHeld)
    {
        X += moveDir * WalkSpeed;

        if (JumpIndex == 0)
        {
            // Entrada de salto vertical = índice 1 (docs/12 §3).
            if (jumpPressed) JumpIndex = 1;
            else return;
        }

        // Corte al soltar (cs 0xCF78-0xCF9F, zx_dis.txt:19977-19988): mientras flag(+6)<0 y el
        // botón esté suelto: entrada += 8, JumpIndex++. Se detiene en la primera con flag>=0.
        // La condición es sobre el FLAG, no sobre dy.
        if (!jumpHeld)
        {
            while (JumpIndex < JumpTableLength1 && JumpFlagNeg[JumpIndex]) JumpIndex++;
        }

        int dy = JumpDy[JumpIndex];
        if (JumpIndex < JumpTableLength - 1) JumpIndex++;   // se mantiene en 25 hasta aterrizar (no verificado)

        // Regla verificada: solo se consulta el suelo con dy > 0; con dy <= 0, Y += dy.
        if (dy > 0 && Level.TryLand(X, Y + FootOffset, Y + dy + FootOffset, out int surface, out _, out _))
        {
            Y = surface - FootOffset;
            JumpIndex = 0;
        }
        else Y += dy;
    }

    // Prueba sin ventana.
    public static void RunTest()
    {
        RunLandingTest();
        Console.WriteLine("-- salto con boton mantenido --");
        int apex = Simulate(releaseAtStep: int.MaxValue, print: true);
        Console.WriteLine($"Apogeo (subida total): {apex} px (esperado 130)");
        foreach (int rel in new[] { 2, 4 })
        {
            Console.WriteLine($"-- salto con boton soltado en paso {rel} --");
            int a = Simulate(rel, print: false);
            Console.WriteLine($"Subida con soltado en paso {rel}: {a} px");
            // Índice donde se detiene el corte: el que tenía JumpIndex al inicio del paso 'rel' y su destino.
            var q = new PlayerPhysics();
            for (int s = 1; s < rel; s++) q.Step(0, s == 1, true);
            int before = q.JumpIndex;
            int cut = before;
            while (cut < JumpTableLength - 1 && JumpFlagNeg[cut]) cut++;
            Console.WriteLine($"  corte: JumpIndex {before} -> {cut}");
        }
    }

    // Paso 1 = pulsación (JumpIndex 0->1, aplica entrada 1). El botón queda suelto desde releaseAtStep.
    static int Simulate(int releaseAtStep, bool print)
    {
        var p = new PlayerPhysics();
        int minY = p.Y;
        for (int step = 1; step <= 100; step++)
        {
            p.Step(0, jumpPressed: step == 1, jumpHeld: step < releaseAtStep);
            if (p.Y < minY) minY = p.Y;
            if (print) Console.WriteLine($"paso {step,3}: Y={p.Y} idx={p.JumpIndex}");
        }
        return StartY - minY;
    }

    // Caída desde una columna con suelo real del nivel 1: X=124 (col 7, fila 48), pie inicial en fila 47.
    static void RunLandingTest()
    {
        var lv = Level;
        var p = new PlayerPhysics { X = 124, Y = 700 };
        p.JumpIndex = 17;   // fase de caída de la tabla (dy = 1, 2, 4, ...)
        Console.WriteLine($"-- aterrizaje real: X={p.X} col={p.X >> 4} Y0={p.Y} pie0={p.Y + FootOffset} --");
        for (int step = 1; step <= 60 && p.InAir; step++)
        {
            int y0 = p.Y;
            p.Step(0, false, false);
            int dy = JumpDy[Math.Min(JumpTableLength - 1, 17 + step - 1)];
            if (!p.InAir)
            {
                int pie = p.Y + FootOffset;
                int shape = lv.GetShape(p.X >> 4, pie >> 4);
                int h = shape == 0 ? 0 : lv.Heights[(shape - 1) * 16 + (p.X & 15)];
                Console.WriteLine($"aterriza paso {step}: Y {y0} -> {p.Y} (dy={dy}) pie={pie} fila={pie >> 4} forma={shape} h={h} superficie={(pie & ~0xF) + h - 1}");
            }
        }
        if (p.InAir) Console.WriteLine("no aterrizo en 60 pasos");
    }
}

// Colisión vertical: listas por columna (zx cs 0x1746) y búsqueda de suelo (cs 0x8F23 / 0x17A2).
public sealed class LevelCollision
{
    readonly int _rows;                 // [74A] del original (alto en celdas)
    readonly (int Row, int Shape)[][] _cols;
    public readonly byte[] Heights;     // l1_con.con: 16 bytes por forma, columna x&15

    public LevelCollision(byte[] fmap, int width, int rows, byte[] con)
    {
        _rows = rows;
        Heights = con;
        _cols = new (int, int)[width][];
        for (int c = 0; c < width; c++)
        {
            var list = new List<(int, int)>();
            for (int r = 0; r < rows; r++)
            {
                int v = fmap[r * width + c];   // fmap en orden de filas (stride = ancho, zx 0x1783-0x1789)
                if (v != 0) list.Add((r, v));
            }
            _cols[c] = list.ToArray();
        }
    }

    // Decodificador .pac (zx D86C, docs/09 §1).
    public static byte[] PacDecode(byte[] src) => PlayerLogic.PacDecode(src);

    public static LevelCollision LoadLevel1()
    {
        string dir = GameFiles.Dir;
        var fmap = PacDecode(File.ReadAllBytes(Path.Combine(dir, "l1a_fmap.pac")));
        var con = File.ReadAllBytes(Path.Combine(dir, "l1_con.con"));
        // Ancho 256 y alto 55: cabecera de l1a_map (observado); alto = [74A] no confirmado como origen del límite.
        return new LevelCollision(fmap, 256, 55, con);
    }

    // 17A2: forma de la celda (col, fila); 0 si no hay entrada.
    public int GetShape(int col, int row)
    {
        if (col < 0 || col >= _cols.Length) return 0;
        foreach (var (r, s) in _cols[col])
        {
            if (r == row) return s;
            if (r > row) break;
        }
        return 0;
    }

    int Height(int shape, int x) => shape == 0 ? 0 : Heights[(shape - 1) * 16 + (x & 15)];

    // 8F23: pie actual y destino. true si aterriza; surface = Y de pie de la superficie.
    public bool TryLand(int x, int foot, int dest, out int surface, out int shape, out int h)
    {
        int limit = _rows * 16;   // [41ed] = [74A]*16 (cs 14A3-14B0); alto por verificar
        int col = x >> 4;
        shape = 0; h = 0; surface = 0;
        shape = GetShape(col, foot >> 4);
        h = Height(shape, x);
        if (h != 0)
        {
            surface = (foot & ~0xF) + h - 1;
            if (foot <= surface) return surface <= dest;   // 8F4E/8F55
        }
        int pie = foot;
        while (true)
        {
            pie = (pie & ~0xF) + 0x10;
            if (pie > dest || pie >= limit) return false;
            shape = GetShape(col, pie >> 4);
            h = Height(shape, x);
            if (h == 0) continue;
            surface = pie + h - 1;
            return surface <= dest;
        }
    }
}
