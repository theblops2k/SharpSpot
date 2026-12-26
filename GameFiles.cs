namespace CoolSpotPort;

// Ubicacion de los archivos del juego original (zx.bum, *.pac, ...).
// Modo normal: carpeta Files junto al ejecutable (AppContext.BaseDirectory\Files, o --files=ruta para pruebas); si no contiene el juego, Launcher la rellena.
// Respaldo de desarrollo (sin copiar nada): variable COOLSPOT_ROOT (<root>\Original) o, con argumentos de desarrollo/pruebas (--test-*, --snapshot, ...), la carpeta Original del proyecto.
public static class GameFiles
{
    // Archivos imprescindibles (nombres en minuscula) y minimo de .pac: bastan para distinguir el juego completo de una carpeta cualquiera.
    static readonly string[] Required =
    {
        "zx.bum", "mus.bum", "janet.dat", "fram.dat", "clstab.dat", "bbc.chr", "cset.xun", "li_rgb.rgb", "li_nsky.pac", "li_nsky.pam",
        "jamie.jam", "l1_rgb.rgb", "l1a_map.pac", "sprba.xun",
    };
    const int MinPac = 40;
    // Argumentos de jugador que NO activan el respaldo de desarrollo.
    static readonly string[] PlayerArgs = { "--files=", "--launcher-shot=", "--cfg=", "--nosound", "--nomusic", "--nomenu", "--nologo", "--difficulty", "--seed" };

    static string? _dir;

    // Carpeta Files junto al ejecutable (o --files=ruta).
    public static string FilesDir(string[] args)
    {
        string? o = args.FirstOrDefault(a => a.StartsWith("--files=", StringComparison.Ordinal))?.Substring(8);
        return string.IsNullOrEmpty(o) ? Path.Combine(AppContext.BaseDirectory, "Files") : Path.GetFullPath(o);
    }

    // Vacio si la carpeta es un juego valido; si no, descripcion de lo que falta.
    public static string Check(string dir)
    {
        if (!Directory.Exists(dir)) return "La carpeta no existe.";
        foreach (string f in Required)
            if (!File.Exists(Path.Combine(dir, f))) return f == "zx.bum" ? "No contiene zx.bum." : $"Falta el archivo {f}.";
        int pac = Directory.EnumerateFiles(dir, "*.pac").Count();
        if (pac < MinPac) return $"Faltan archivos .pac ({pac} de {MinPac}).";
        // Solo se admite Cool Spot V1 USA (zx.bum de SizeV1 y bottle.xun de la variante USA); V2/UK y otras builds se rechazan.
        long zx = new FileInfo(Path.Combine(dir, "zx.bum")).Length;
        string bottle = Path.Combine(dir, "bottle.xun");
        long bt = File.Exists(bottle) ? new FileInfo(bottle).Length : -1;
        if (GameVersion.FromSize(zx) != ZxVersion.V1 || bt != GameVersion.BottleUsSize)
            return $"Versión no compatible: el port solo admite Cool Spot V1 USA (zx.bum de {GameVersion.SizeV1} bytes y bottle.xun de {GameVersion.BottleUsSize} bytes). Esta carpeta tiene zx.bum de {zx} bytes y bottle.xun de {(bt < 0 ? "0 (falta)" : bt.ToString())} bytes.";
        return "";
    }
    public static bool IsValid(string dir) => Check(dir).Length == 0;

    static bool DevMode(string[] args) =>
        args.Any(a => a.StartsWith("--", StringComparison.Ordinal) && !PlayerArgs.Any(p => a.StartsWith(p, StringComparison.Ordinal)));

    // Resuelve la carpeta del juego sin interfaz. false: no hay juego (el llamante debe mostrar Launcher).
    public static bool TryResolve(string[] args, out string dir)
    {
        string? root = Environment.GetEnvironmentVariable("COOLSPOT_ROOT");
        if (!string.IsNullOrEmpty(root) && Directory.Exists(Path.Combine(root, "Original"))) { dir = Path.Combine(root, "Original"); return true; }
        dir = FilesDir(args);
        if (IsValid(dir)) return true;
        if (DevMode(args))
        {
            string? d = AppContext.BaseDirectory;
            while (d != null && !Directory.Exists(Path.Combine(d, "Original"))) d = Path.GetDirectoryName(d);
            if (d != null) { dir = Path.Combine(d, "Original"); return true; }
        }
        return false;
    }

    public static void Set(string dir) => _dir = dir;

    // Carpeta del juego ya resuelta (Main la fija en juego normal; en pruebas se resuelve al primer uso).
    public static string Dir
    {
        get
        {
            if (_dir == null)
            {
                if (!TryResolve(Environment.GetCommandLineArgs().Skip(1).ToArray(), out string d))
                    throw new DirectoryNotFoundException("No se encontró el juego original (carpeta Files)");
                _dir = d;
            }
            return _dir;
        }
    }
}
