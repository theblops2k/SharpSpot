namespace CoolSpotPort;

// Tabla de sprites comunes (indice relativo = ax de DC0D antes de sumar cs:[316]); orden de carga 0EF4-0F2C (docs/16 sec. 16).
public sealed class SpriteBank
{
    // 20 ficheros comunes (0EF4-0F2C, E5C9 guarda el estado tras ellos). Los de nivel se registran despues (indice 571..) en 117C.
    internal static readonly string[] Files =
    {
        "energy.xun", "panel.xis", "cs1x9.xis", "cs10.xun", "cs11x16.xis", "cs17.xun", "cs18.xis", "cs19x22.xun", "cs28x32.xis",
        "cs33.xun", "cs34x39.xis", "cs40x42.xun", "cs43x46.xis", "cs49.xun", "csxtra.xun",
        "ascii.xun", "comab.xis", "comcde.xun", "comfgh.xis", "comijklm.xun",      // indices 342.. (docs/16 sec. 16, orden 0EF4-0F2C)
    };

    // 117C (observed, zx.bum): bx = word cs:[0D05 + 2*[760]] -> lista de cadenas ASM terminada en cadena vacia; cada una: F0FD (abre) + E621 (registra).
    // [760] = byte cs:[0D37 + [41D9]] (13C8), NO el indice de nivel. [760]=5 -> lista vacia; 7 = bonus; 8 en adelante: sin tabla valida.
    // zxFile = contenido completo de zx.bum (cs = archivo - 0x200). Devuelve nombres sin el prefijo gfx.
    public static string[] LevelFileNames(byte[] zxFile, int mode760)
    {
        var names = new List<string>();
        if (mode760 < 0 || mode760 > 7) return names.ToArray();
        int p = 0x200 + (zxFile[0x200 + 0xD05 + 2 * mode760] | (zxFile[0x200 + 0xD05 + 2 * mode760 + 1] << 8));
        while (zxFile[p] != 0)
        {
            int e = Array.IndexOf(zxFile, (byte)0, p);
            string n = System.Text.Encoding.Latin1.GetString(zxFile, p, e - p);
            names.Add(n.Substring(n.LastIndexOf('\\') + 1));
            p = e + 1;
        }
        return names.ToArray();
    }

    public readonly List<SpriteFrame> Frames = new();
    public readonly byte[] Fram;                        // fram.dat ([706]): entrada f en 4*f: word0 = offset de lista (id, x_off, dy)* FFFF
    public readonly byte[] Att;                         // att.dat ([71A]): 4 bytes por frame (x_off, y_off)

    // Banco del menu (1017, observed): tras los 20 ficheros comunes (0EF4-0F2C) se registran sprta.xis, sprtb.xis, bottle.xun, spr5b.xis (1112-1133, E621);
    // los indices de fram.dat (id + 0x156) son relativos al banco comun, asi que los del menu empiezan en CommonCount.
    public static readonly string[] MenuFiles = { "sprta.xis", "sprtb.xis", "bottle.xun", "spr5b.xis" };
    public const int CommonFileCount = 20;
    public int CommonCount;

    public SpriteBank(string originalDir, bool menu = false)
    {
        for (int i = 0; i < CommonFileCount; i++) Frames.AddRange(XunSprite.Load(Path.Combine(originalDir, Files[i])));
        CommonCount = Frames.Count;   // 571 (20 ficheros comunes)
        if (menu) foreach (string f in MenuFiles) Frames.AddRange(XunSprite.Load(Path.Combine(originalDir, f)));
        else SetLevelSprites(originalDir, 0);   // por defecto nivel 0; el juego llama a SetLevelSprites con [760] tras cada carga de nivel
        Att = File.ReadAllBytes(Path.Combine(originalDir, "att.dat"));
        Fram = File.ReadAllBytes(Path.Combine(originalDir, "fram.dat"));
    }

    // 0FBF: E5E2 restaura el estado tras los comunes y 117C registra los ficheros de [760]; el banco comun no cambia.
    public void SetLevelSprites(string originalDir, int mode760)
    {
        Frames.RemoveRange(CommonCount, Frames.Count - CommonCount);
        foreach (string f in LevelFileNames(GameVersion.LoadZx(Path.Combine(originalDir, "zx.bum")), mode760))
            Frames.AddRange(XunSprite.Load(Path.Combine(originalDir, f)));
    }

    public const int FramIdBase = 0x156;                // 9BBA: indice = id + 0x156 (ascii.xun = 342)

    // 9B95-9BC4: lista de fram.dat para la palabra de frame (bit 15 = volteo [2CD]). Devuelve (frame, x_off [2D9], dy relativo a la base: 9BC4 jmp 9B97 restaura [2EA]/[2EC] en cada parte, NO acumulado).
    public IEnumerable<(SpriteFrame Frame, int XOff, int Dy)> FramParts(ushort word)
    {
        int f = word & 0x1FFF;
        if (4 * f + 1 >= Fram.Length) yield break;
        int si = Fram[4 * f] | (Fram[4 * f + 1] << 8);
        while (si + 5 < Fram.Length)
        {
            int id = Fram[si] | (Fram[si + 1] << 8);
            if (id == 0xFFFF) yield break;
            int xoff = (short)(Fram[si + 2] | (Fram[si + 3] << 8));
            int dy = (short)(Fram[si + 4] | (Fram[si + 5] << 8));
            si += 6;
            int idx = id + FramIdBase;
            yield return (idx < Frames.Count ? Frames[idx] : null!, xoff, dy);   // null = fuera de lo cargado (stub)
        }
    }

    bool attWarned;
    public const int PlayerBase = 9;                   // 22EE: indice = frame + 9 (cs1x9.xis)

    // 22BF-22FF: devuelve el frame y el offset (x_off, y_off+1) de att.dat para el valor [4233].
    public bool Player(ushort v4233, out SpriteFrame frame, out bool flip, out int xOff, out int yOff)
    {
        int f = v4233 & 0x1FFF;
        flip = (v4233 & 0x8000) != 0;
        if (4 * f + 3 >= Att.Length)   // att.dat de otra version/valor fuera de tabla: sin frame (stub), se registra una vez
        {
            if (!attWarned) { attWarned = true; ErrorLog.Write($"SpriteBank.Player: [4233]=0x{v4233:X4} fuera de att.dat (tam {Att.Length}, max frame {Att.Length / 4 - 1})", null); }
            xOff = yOff = 0; frame = null!; return false;
        }
        xOff = (short)(Att[4 * f] | (Att[4 * f + 1] << 8));
        yOff = (short)(Att[4 * f + 2] | (Att[4 * f + 3] << 8)) + 1;
        int idx = f + PlayerBase;
        frame = idx < Frames.Count ? Frames[idx] : null!;
        return frame != null;
    }
}
