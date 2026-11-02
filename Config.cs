namespace CoolSpotPort;

// Pantalla completa (menu Tab > Graphics): NO = ventana; ORIGINAL = ventana sin bordes a pantalla completa conservando la proporcion de la ventana (franjas negras);
// WIDESCREEN = ventana sin bordes que llena todo el monitor (imagen estirada).
public enum FullscreenMode { No, Original, Widescreen }

// Filtros de imagen (menu Tab > Graphics > Filters): un filtro por grupo (o Off). Config.cfg: FilterScaling, FilterPixelArt, FilterEffects.
// Implementados todos: Bilinear, SharpBilinear, FSR (EASU+RCAS), XBR, Scale3x, Vibrance, Scanlines (shaders en Program.cs: PostFs y ScalerFs).
public enum FilterScaling { Off, Bilinear, SharpBilinear, FSR }
public enum FilterPixelArt { Off, XBR, Scale3x }
public enum FilterEffects { Off, Vibrance, Scanlines }

// Configuracion general (Config.cfg junto al ejecutable). Formato clave=valor, una por linea.
public sealed class GameConfig
{
    public const int DefaultMaxFps = 60;
    public int MaxFps = DefaultMaxFps;
    public bool RemoveBorders = false;   // T: ventana = viewport + cabecera (x=16, y=0, 288x192 de la pantalla 320x200)
    public int StartLevel = 1;           // nivel en que empieza la partida al apretar Start (1 = primer nivel)
    public bool Invincible = true;       // T: el personaje no recibe dano (no baja la energia al ser tocado)
    public int SpotPorcent = 70;         // porcentaje de items (spots) que hay que juntar para superar el nivel
    public const int MaxLives = 6;
    public int LivesAtStart = 3;         // vidas al empezar partida nueva (1..6; [41F9] en Hud 13A4)
    public FullscreenMode Fullscreen = FullscreenMode.Original;
    public bool ShowFps = false;         // T: muestra los fps en una esquina
    public int SoundVolume = 80;         // 0..100: volumen maestro (SoundBank.Volume)
    public FilterScaling FilterScaling = FilterScaling.Off;
    public FilterPixelArt FilterPixelArt = FilterPixelArt.Off;
    public FilterEffects FilterEffects = FilterEffects.Off;
    public string FilePath = "";         // Config.cfg del que se leyo (lo usa Set)

    // Instancia activa (la lee el juego: arranque, dano y umbral de spots).
    public static GameConfig Current = new GameConfig();

    // Rectangulo de contenido en pixeles virtuales (320x200): sin bordes laterales negros ni franja inferior.
    public static (int X, int Y, int W, int H) ContentRect(bool removeBorders) => removeBorders ? (16, 0, 288, 192) : (0, 0, 320, 200);

    // Lee Config.cfg; lo crea si no existe y anade las claves que falten (con su valor por defecto). Valor invalido -> defecto (sin tocar el archivo).
    public static GameConfig LoadOrCreate(string path)
    {
        var c = new GameConfig { FilePath = path };
        var defaults = new (string Key, string Value)[]
        {
            ("MaxFps", DefaultMaxFps.ToString()),
            ("RemoveBorders", "F"),
            ("Invincible", "T"),
            ("LivesAtStart", "3"),
            ("ShowFps", "F"),
            ("SoundVolume", "80"),
            ("Fullscreen", "ORIGINAL"),
        };
        if (!File.Exists(path))
        {
            File.WriteAllText(path, string.Concat(defaults.Select(d => d.Key + "=" + d.Value + Environment.NewLine)));
            return c;
        }
        string[] lines = File.ReadAllLines(path);
        var present = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string raw in lines)
        {
            int eq = raw.IndexOf('='); if (eq < 0 || raw.TrimStart().StartsWith("#")) continue;
            string k = raw.Substring(0, eq).Trim(), v = raw.Substring(eq + 1).Trim();
            present.Add(k);
            if (k.Equals("MaxFps", StringComparison.OrdinalIgnoreCase))
            {
                if (int.TryParse(v, out int f) && f > 0) c.MaxFps = f;
            }
            else if (k.Equals("RemoveBorders", StringComparison.OrdinalIgnoreCase))
            {
                c.RemoveBorders = v.Equals("T", StringComparison.OrdinalIgnoreCase) || v.Equals("true", StringComparison.OrdinalIgnoreCase);
            }
            else if (k.Equals("StartLevel", StringComparison.OrdinalIgnoreCase))
            {
                if (int.TryParse(v, out int sl) && sl >= 1) c.StartLevel = sl;
            }
            else if (k.Equals("Invincible", StringComparison.OrdinalIgnoreCase))
            {
                c.Invincible = v.Equals("T", StringComparison.OrdinalIgnoreCase) || v.Equals("true", StringComparison.OrdinalIgnoreCase);
            }
            else if (k.Equals("SpotPorcent", StringComparison.OrdinalIgnoreCase))
            {
                if (int.TryParse(v, out int sp) && sp >= 0 && sp <= 100) c.SpotPorcent = sp;
            }
            else if (k.Equals("LivesAtStart", StringComparison.OrdinalIgnoreCase))
            {
                if (int.TryParse(v, out int lv)) c.LivesAtStart = Math.Clamp(lv, 1, MaxLives);   // fuera de 1..6 se ajusta al limite
            }
            else if (k.Equals("Fullscreen", StringComparison.OrdinalIgnoreCase))
            {
                c.Fullscreen = v.ToUpperInvariant() switch { "ORIGINAL" => FullscreenMode.Original, "WIDESCREEN" => FullscreenMode.Widescreen, _ => FullscreenMode.No };
            }
            else if (k.Equals("ShowFps", StringComparison.OrdinalIgnoreCase))
            {
                c.ShowFps = v.Equals("T", StringComparison.OrdinalIgnoreCase) || v.Equals("true", StringComparison.OrdinalIgnoreCase);
            }
            else if (k.Equals("SoundVolume", StringComparison.OrdinalIgnoreCase))
            {
                if (int.TryParse(v, out int vol)) c.SoundVolume = Math.Clamp(vol, 0, 100);
            }
            else if (k.Equals("FilterScaling", StringComparison.OrdinalIgnoreCase)) c.FilterScaling = ParseEnum(v, FilterScaling.Off);
            else if (k.Equals("FilterPixelArt", StringComparison.OrdinalIgnoreCase)) c.FilterPixelArt = ParseEnum(v, FilterPixelArt.Off);
            else if (k.Equals("FilterEffects", StringComparison.OrdinalIgnoreCase)) c.FilterEffects = ParseEnum(v, FilterEffects.Off);
        }
        var missing = defaults.Where(d => !present.Contains(d.Key)).ToArray();
        if (missing.Length > 0)
        {
            string text = File.ReadAllText(path);
            if (text.Length > 0 && !text.EndsWith("\n")) text += Environment.NewLine;
            text += string.Concat(missing.Select(d => d.Key + "=" + d.Value + Environment.NewLine));
            File.WriteAllText(path, text);
        }
        return c;
    }

    static T ParseEnum<T>(string v, T def) where T : struct, Enum => Enum.TryParse<T>(v.Replace(" ", ""), true, out var r) && Enum.IsDefined(r) ? r : def;

    // Cambia (o anade) una clave en Config.cfg conservando el resto de lineas y comentarios.
    public void Set(string key, string value)
    {
        if (FilePath.Length == 0) return;
        var lines = File.Exists(FilePath) ? File.ReadAllLines(FilePath).ToList() : new List<string>();
        int i = lines.FindIndex(l => { int eq = l.IndexOf('='); return eq >= 0 && !l.TrimStart().StartsWith("#") && l.Substring(0, eq).Trim().Equals(key, StringComparison.OrdinalIgnoreCase); });
        string nl = key + "=" + value;
        if (i >= 0) lines[i] = nl; else lines.Add(nl);
        File.WriteAllText(FilePath, string.Join(Environment.NewLine, lines) + Environment.NewLine);
    }
    public static string FullscreenText(FullscreenMode m) => m switch { FullscreenMode.Original => "ORIGINAL", FullscreenMode.Widescreen => "WIDESCREEN", _ => "NO" };
    public void SaveOverlayKeys()   // claves del menu Tab
    {
        Set("LivesAtStart", LivesAtStart.ToString()); Set("Fullscreen", FullscreenText(Fullscreen));
        Set("ShowFps", ShowFps ? "T" : "F"); Set("SoundVolume", SoundVolume.ToString());
        Set("MaxFps", MaxFps.ToString()); Set("RemoveBorders", RemoveBorders ? "T" : "F");
        Set("FilterScaling", FilterScaling.ToString()); Set("FilterPixelArt", FilterPixelArt.ToString()); Set("FilterEffects", FilterEffects.ToString());
    }

    // Prueba: borra, crea (60), cambia a 30, relee. Devuelve 0 si OK.
    public static int SelfTest(string path)
    {
        if (File.Exists(path)) File.Delete(path);
        int a = LoadOrCreate(path).MaxFps;
        bool created = File.Exists(path) && File.ReadAllText(path).Contains("MaxFps=60");
        File.WriteAllText(path, "MaxFps=30" + Environment.NewLine);
        int b = LoadOrCreate(path).MaxFps;
        var rF = LoadOrCreate(path);   // RemoveBorders anadido como F
        bool addedF = !rF.RemoveBorders && File.ReadAllText(path).Contains("RemoveBorders=F");
        File.WriteAllText(path, "MaxFps=30" + Environment.NewLine + "RemoveBorders=T" + Environment.NewLine);
        var rT = LoadOrCreate(path);
        var cF = ContentRect(rF.RemoveBorders); var cT = ContentRect(rT.RemoveBorders);
        Console.WriteLine($"config: creado={created} default={a} tras_cambio={b} RemoveBorders F={rF.RemoveBorders} anadida={addedF} T={rT.RemoveBorders}; ventana F={cF.W * Program.DisplayScale}x{cF.H * Program.DisplayScale} T={cT.W * Program.DisplayScale}x{cT.H * Program.DisplayScale}");
        // Claves del menu Tab: valores por defecto anadidos, validacion (vidas 1..6, volumen 0..100, Fullscreen) y Set conserva el resto.
        File.WriteAllText(path, "StartLevel=2" + Environment.NewLine + "LivesAtStart=9" + Environment.NewLine + "Fullscreen=widescreen" + Environment.NewLine + "SoundVolume=250" + Environment.NewLine);
        var rN = LoadOrCreate(path);
        bool newOk = rN.LivesAtStart == 6 && rN.Fullscreen == FullscreenMode.Widescreen && rN.SoundVolume == 100 && rN.StartLevel == 2 && !rN.ShowFps;
        string txt = File.ReadAllText(path);
        bool addedNew = txt.Contains("ShowFps=F") && txt.Contains("MaxFps=60");
        File.WriteAllText(path, "MaxFps=30" + Environment.NewLine);
        var rD = LoadOrCreate(path);
        bool defOk = rD.LivesAtStart == 3 && rD.Fullscreen == FullscreenMode.Original && !rD.ShowFps && rD.SoundVolume == 80 && File.ReadAllText(path).Contains("LivesAtStart=3") && File.ReadAllText(path).Contains("Fullscreen=ORIGINAL") && File.ReadAllText(path).Contains("SoundVolume=80");
        rD.LivesAtStart = 5; rD.Fullscreen = FullscreenMode.Widescreen; rD.ShowFps = true; rD.SoundVolume = 35; rD.SaveOverlayKeys();
        var rS = LoadOrCreate(path);
        bool setOk = rS.LivesAtStart == 5 && rS.Fullscreen == FullscreenMode.Widescreen && rS.ShowFps && rS.SoundVolume == 35 && rS.MaxFps == 30 && File.ReadAllLines(path).Count(l => l.StartsWith("LivesAtStart")) == 1;
        Console.WriteLine($"config tab: clamp/parse={newOk} anadidas={addedNew} defectos={defOk} guardar/releer={setOk}");
        File.WriteAllText(path, "MaxFps=60" + Environment.NewLine + "RemoveBorders=F" + Environment.NewLine);
        return (newOk && addedNew && defOk && setOk && created && a == 60 && b == 30 && addedF && rT.RemoveBorders && cT.W * Program.DisplayScale == 864 && cF.W * Program.DisplayScale == 960) ? 0 : 1;
    }
}
