using Raylib_cs;

// Efectos digitalizados del original (docs/17-audio.md): Original\nams.dat + <nombre>.xed (Creative Voice File).
// Fiel: PCM 8 bit sin signo, 11111 Hz mono. Musica/jingles (DFA bit7) y IDs sin muestra no suenan.
public static unsafe class SoundBank
{
    public const int SampleRate = 11111;                  // divisor 166 -> 1e6/(256-166)
    public static bool Enabled = true;                    // --nosound lo desactiva
    static bool deviceOk;
    static int volume = 80;
    // Volumen maestro 0..100 (menu Tab > Sound, Config.cfg SoundVolume): afecta a efectos y musica; inmediato si el dispositivo esta listo, si no se aplica en Load.
    public static int Volume
    {
        get => volume;
        set { volume = Math.Clamp(value, 0, 100); if (deviceOk) Raylib.SetMasterVolume(volume / 100f); }
    }
    static Sound[] sounds = Array.Empty<Sound>();
    static bool[] loaded = Array.Empty<bool>();
    public static string[] Names = Array.Empty<string>();
    public static int LoadedCount { get; private set; }

    // E54 (ID -> k), docs/17 "Mapa ID -> muestra"; -1 = sin muestra (FFFF/FFFE o solo musica).
    static readonly sbyte[] E54 = BuildE54();
    static sbyte[] BuildE54()
    {
        var t = new sbyte[0x2D]; Array.Fill(t, (sbyte)-1);
        (int id, int k)[] m = {
            (0x00,3),(0x01,2),(0x02,0),(0x03,14),(0x04,6),(0x05,7),(0x06,8),(0x07,9),(0x08,10),(0x09,4),(0x0A,15),
            (0x0B,17),(0x0C,18),(0x0D,20),(0x0E,21),(0x0F,22),(0x10,23),(0x11,1),(0x12,26),(0x13,24),(0x14,27),
            (0x16,16),(0x17,5),(0x18,28),(0x19,25),(0x23,1),(0x24,14),(0x25,11),(0x26,19),(0x2A,12),(0x2C,29) };
        foreach (var (id, k) in m) t[id] = (sbyte)k;
        return t;
    }
    public static int MapIdToSample(int id) => id >= 0 && id < E54.Length ? E54[id] : -1;

    // Parser Creative Voice File: devuelve PCM u8 o null. Bloque tipo 1: len(3) + divisor + codec + datos (len-2).
    public static byte[]? ParseVoc(byte[] f)
    {
        const string sig = "Creative Voice File\x1A";
        if (f.Length < 0x1A || System.Text.Encoding.Latin1.GetString(f, 0, sig.Length) != sig) return null;
        int p = f[0x14] | (f[0x15] << 8);                 // offset de datos (0x001A)
        while (p < f.Length && f[p] != 0)
        {
            int type = f[p], len = f[p + 1] | (f[p + 2] << 8) | (f[p + 3] << 16);
            int d = p + 4;
            if (type == 1 && len >= 2 && d + len <= f.Length)
            {
                int n = len - 2, s = d + 2;
                if (n >= 0x2C && f[s] == 'R' && f[s + 1] == 'I' && f[s + 2] == 'F' && f[s + 3] == 'F') { s += 0x2C; n -= 0x2C; }   // pickup.xed: cabecera RIFF/WAVE descartada
                var pcm = new byte[n]; Array.Copy(f, s, pcm, 0, n); return pcm;
            }
            p = d + len;
        }
        return null;
    }

    // Lee nams.dat (indice = linea desde 0).
    public static string[] ReadNames(string originalDir)
    {
        var path = Path.Combine(originalDir, "nams.dat");
        if (!File.Exists(path)) return Array.Empty<string>();
        var list = new List<string>();
        foreach (var raw in File.ReadAllText(path, System.Text.Encoding.Latin1).Split('\n'))
        {
            var s = raw.Trim('\r', ' ', '\x1A', '\t');
            if (s.Length > 0) list.Add(s);
        }
        return list.ToArray();
    }

    // Carga las muestras. Requiere InitAudioDevice previo; si falla, queda en silencio.
    public static void Load(string originalDir)
    {
        try
        {
            Names = Enabled ? ReadNames(originalDir) : Array.Empty<string>();
            sounds = new Sound[Names.Length]; loaded = new bool[Names.Length]; LoadedCount = 0;
            Raylib.InitAudioDevice();
            deviceOk = Raylib.IsAudioDeviceReady();
            if (!deviceOk) return;
            Raylib.SetMasterVolume(volume / 100f);
            if (MusicEnabled) LoadMusic(originalDir);
            for (int i = 0; i < Names.Length; i++)
            {
                var file = Path.Combine(originalDir, Names[i] + ".xed");
                if (!File.Exists(file)) continue;
                var pcm = ParseVoc(File.ReadAllBytes(file));
                if (pcm == null || pcm.Length == 0) continue;
                var mem = System.Runtime.InteropServices.Marshal.AllocHGlobal(pcm.Length);
                try
                {
                    System.Runtime.InteropServices.Marshal.Copy(pcm, 0, mem, pcm.Length);
                    var w = new Wave { FrameCount = (uint)pcm.Length, SampleRate = SampleRate, SampleSize = 8, Channels = 1, Data = (void*)mem };
                    sounds[i] = Raylib.LoadSoundFromWave(w);
                    loaded[i] = Raylib.IsSoundValid(sounds[i]);
                    if (loaded[i]) LoadedCount++;
                }
                finally { System.Runtime.InteropServices.Marshal.FreeHGlobal(mem); }
            }
        }
        catch (Exception ex) { Console.WriteLine("audio desactivado: " + ex.Message); deviceOk = false; }
    }

    public static void Unload()
    {
        if (!deviceOk) return;
        try { if (musOk) { Raylib.StopAudioStream(musStream); Raylib.UnloadAudioStream(musStream); musOk = false; } } catch { }
        try { for (int i = 0; i < sounds.Length; i++) if (loaded[i]) Raylib.UnloadSound(sounds[i]); Raylib.CloseAudioDevice(); } catch { }
        deviceOk = false;
    }

    // Una voz: la nueva muestra interrumpe la anterior (hypothesis, docs/17).
    static int current = -1;
    public static void Play(int id)
    {
        if (!Enabled || !deviceOk) return;
        int k = MapIdToSample(id);
        if (k < 0)
        {
            if (JingleDfa.TryGetValue(id, out byte dfa)) PlayMusic(dfa);
            else if (EffectDfa.TryGetValue(id, out byte eff)) PlayEffect(eff);   // sin muestra + DFA bit7 limpio -> BX=2
            return;
        }   // sin muestra + DFA bit7 -> INT 88h BX=1 (docs/17)
        if (k < 0 || k >= loaded.Length || !loaded[k]) return;
        try
        {
            if (current >= 0 && loaded[current]) Raylib.StopSound(sounds[current]);
            Raylib.PlaySound(sounds[k]); current = k;
        }
        catch { }
    }

    // ---- Musica (mus.bum): OPL2 emulado (Opl2.cs) + secuenciador (MusDriver.cs) -> AudioStream raylib, mono 16 bit 49716 Hz ----
    // Ids sin muestra con DFA bit7 (docs/17: 0x15->0x83, 0x1A/0x27-0x29->0x87, 0x1C/0x1D->0x86, 0x1F->0x84, 0x20->0x85).
    static readonly Dictionary<int, byte> JingleDfa = new()
    {
        [0x15] = 0x83, [0x1A] = 0x87, [0x1C] = 0x86, [0x1D] = 0x86, [0x1F] = 0x84, [0x20] = 0x85, [0x27] = 0x87, [0x28] = 0x87, [0x29] = 0x87, [0x2B] = 0x87,
    };
    static readonly Dictionary<int, byte> EffectDfa = new() { [0x1B] = 0x2B, [0x1E] = 0x14 };   // ids sin muestra con DFA bit7 limpio (docs/17)
    public static bool MusicEnabled = true;                  // --nomusic la apaga
    const int MusFrames = 2048;
    static MusDriver? mus;
    static AudioStream musStream;
    static bool musOk;
    static readonly short[] musBuf = new short[MusFrames];
    public static MusDriver? Music => mus;

    static void LoadMusic(string originalDir)
    {
        try
        {
            var d = new MusDriver();
            if (!d.Load(Path.Combine(originalDir, "mus.bum"))) return;
            Raylib.SetAudioStreamBufferSizeDefault(MusFrames);
            musStream = Raylib.LoadAudioStream((uint)Opl2.Rate, 16, 1);
            if (!Raylib.IsAudioStreamValid(musStream)) return;
            mus = d; musOk = true;
            UpdateMusic();
            Raylib.PlayAudioStream(musStream);
        }
        catch (Exception ex) { Console.WriteLine("musica desactivada: " + ex.Message); musOk = false; }
    }

    // INT 88h BX=1 (al, bit7 = jingle temporal).
    public static void PlayMusic(byte al)
    {
        if (!MusicEnabled || !musOk || mus == null) return;
        mus.PlayMusic(al);
    }

    // INT 88h BX=2 (al = DFA bajo, bit7 limpio): efecto OPL, cs:33EC (docs/17).
    public static void PlayEffect(byte al)
    {
        if (!MusicEnabled || !musOk || mus == null) return;
        mus.PlayEffect(al);
    }

    // Llamar una vez por fotograma de render (hilo principal): rellena los sub-buffers libres del stream.
    public static void UpdateMusic()
    {
        if (!musOk || mus == null) return;
        try
        {
            for (int n = 0; n < 4 && Raylib.IsAudioStreamProcessed(musStream); n++)
            {
                mus.Render(musBuf, MusFrames);
                fixed (short* p = musBuf) Raylib.UpdateAudioStream(musStream, p, MusFrames);
            }
        }
        catch { musOk = false; }
    }
}
