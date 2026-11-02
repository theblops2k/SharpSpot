using K = Raylib_cs.KeyboardKey;
// Mapeo de controles del original (F3B1 / F044 / F029 / F476; docs/13-enemigos-colisiones.md, "Mapeo de controles").
// KeyState = cs:18A[scan]: 0x80 pulsada, 0 soltada (ISR de teclado EE18). Redefine keys (27F4): ver KeyRedefiner (captura en C#, no como 2570/F257).
public sealed class ControlMap
{
    // cs:32E (primaria: Izq, Der, Arriba, Abajo, Ctrl, Alt, Ctrl, 0) y cs:326 (alternativa: C, V, Q, A, Espacio, Enter, Ctrl, 0).
    public readonly byte[] Primary = { 0x4B, 0x4D, 0x48, 0x50, 0x1D, 0x38, 0x1D, 0x00 };
    public readonly byte[] Alternate = { 0x2E, 0x2F, 0x10, 0x1E, 0x39, 0x1C, 0x1D, 0x00 };
    public readonly byte[] KeyState = new byte[128];

    // Flags cs:214..227 (20 bytes; offset = addr - 0x214). Par = primaria, impar = alternativa.
    public readonly byte[] Flags = new byte[0x14];
    public byte prevButton1;   // cs:[224]
    public byte Edge;   // cs:[226]

    // ISR de teclado: al = byte de puerto 60h (bit7 = liberación).
    public void OnScanByte(byte al) => KeyState[al & 0x7F] = (byte)((al & 0x80) ^ 0x80);

    // F029: pone a 0 los flags 214,216,218,21A,21C,21E.
    void ClearDirButtons() { for (int i = 0; i < 12; i += 2) Flags[i] = 0; }

    // F044: joystick. port201 activo en bajo (bit4 boton A -> 21C, bit5 boton B -> 21E).
    // Ejes (tras EFB4 sin CF): axisX=[20A], axisY=[20C], centerX=[210], centerY=[212].
    void ReadJoystick(byte port201, bool axesValid, ushort axisX, ushort axisY, ushort centerX, ushort centerY)
    {
        ClearDirButtons();
        if ((port201 & 0x10) == 0) Flags[0x21C - 0x214] = 1;
        if ((port201 & 0x20) == 0) Flags[0x21E - 0x214] = 1;
        if (!axesValid) return;
        int bx = centerY / 2;
        if (axisY < bx) Flags[0x218 - 0x214] = 1;
        else { bx += centerY; if (axisY > bx) Flags[0x21A - 0x214] = 1; }
        bx = centerX / 2;
        if (axisX < bx) Flags[0x214 - 0x214] = 1;
        else if (axisX > bx + centerX) Flags[0x216 - 0x214] = 1;
    }

    // Punto de entrada joystick (PENDIENTE): cuando se implemente, JoystickHook rellena port201/ejes y Step(true,...) usa F044 (ReadJoystick).
    public bool UseJoystick;                                   // cs:[016A] != 0
    public System.Func<(byte port201, bool axesValid, ushort ax, ushort ay, ushort cx, ushort cy)>? JoystickHook;
    public void Step()
    {
        if (UseJoystick && JoystickHook != null) { var j = JoystickHook(); Step(true, j.port201, j.axesValid, j.ax, j.ay, j.cx, j.cy); }
        else Step(false);
    }

    // F3B1 + F476. joystick = (cs:[016A] != 0). Teclado: acciones 0..7; joystick: F044 y solo acciones 6,7 por teclado.
    public void Step(bool joystick, byte port201 = 0xFF, bool axesValid = false,
                     ushort axisX = 0, ushort axisY = 0, ushort centerX = 0, ushort centerY = 0)
    {
        int bp = 0, cx = 8;
        if (joystick)
        {
            ReadJoystick(port201, axesValid, axisX, axisY, centerX, centerY);
            bp = 6; cx = 2;
        }
        for (int i = bp; i < bp + cx; i++)
        {
            Flags[2 * i] = KeyState[Primary[i] & 0x7F];
            Flags[2 * i + 1] = KeyState[Alternate[i] & 0x7F];
        }
        // F476: flanco de subida del boton1 (cs:[21C]).
        byte b1 = Flags[0x21C - 0x214];
        Edge = (byte)((b1 != 0 && prevButton1 == 0) ? 1 : 0);
        prevButton1 = b1;
    }
}

// Pantalla "redefine keys" (27F4 -> 2570, observed). Visual igual al original; la captura NO replica F257: usa KeyboardKey de raylib
// traducido a scancode PC set 1 (decision del usuario 2026-10-23). Escribe ControlMap.Primary[0..5] (cs:32E); Alternate (cs:326) no se toca.
public sealed class KeyRedefiner
{
    // Orden y posiciones (observed, cadena cs:0792, F388: byte>=0x80 -> dh=b&7F (columna), dl=y): izquierda, derecha, arriba, abajo, boton 1, boton 2.
    public static readonly (string Label, int Col, int Y)[] Prompts =
    {
        ("left:", 0x0D, 0x3C), ("right:", 0x0C, 0x48), ("up:", 0x0F, 0x54), ("down:", 0x0D, 0x60), ("fire:", 0x0D, 0x6C), ("jump:", 0x0D, 0x78),
    };
    // Titulo cs:0784 "redefine keys$" via 2537 (ascii.xun, x=0x2C, y=0x0A, paso 0x12): glifos de ascii.xun NO portados (se dibuja con MenuFont, hypothesis).
    public const string Title = "redefine keys";
    // cs:0370 (87 bytes, observed): ascii por scancode; 0x80..0x84 = shift/ctrl/alt/caps/numlock; >=0xC8 teclas F.
    static readonly byte[] Ascii =
    {
        0x00,0x1b,0x31,0x32,0x33,0x34,0x35,0x36,0x37,0x38,0x39,0x30,0x2d,0x3d,0x08,0x09,0x71,0x77,0x65,0x72,0x74,0x79,0x75,0x69,0x6f,0x70,0x5b,0x5d,0x0d,0x81,
        0x61,0x73,0x64,0x66,0x67,0x68,0x6a,0x6b,0x6c,0x3b,0x27,0x60,0x80,0x5c,0x7a,0x78,0x63,0x76,0x62,0x6e,0x6d,0x2c,0x2e,0x2f,0x80,0x2a,0x82,0x20,0x83,
        0xc9,0xca,0xcb,0xcc,0xcd,0xce,0xcf,0xd0,0xd1,0xd2,0x84,0x00,0x37,0x38,0x39,0x2d,0x34,0x35,0x36,0x2b,0x31,0x32,0x33,0x30,0x2e,0x00,0x00,0x5c,
    };
    static readonly string[] ModNames = { "shift", "ctrl", "alt", "caps", "numlock" };   // cs:03E1 (stride 8)

    // KeyboardKey -> scancode PC set 1 (complementa Program.ScanMap).
    static readonly Dictionary<Raylib_cs.KeyboardKey, byte> KeyToScan = BuildKeyMap();
    static Dictionary<Raylib_cs.KeyboardKey, byte> BuildKeyMap()
    {
        var m = new Dictionary<Raylib_cs.KeyboardKey, byte>();
        void Row(int start, params Raylib_cs.KeyboardKey[] ks) { for (int i = 0; i < ks.Length; i++) m[ks[i]] = (byte)(start + i); }
        Row(0x02, K.One, K.Two, K.Three, K.Four, K.Five, K.Six, K.Seven, K.Eight, K.Nine, K.Zero, K.Minus, K.Equal, K.Backspace, K.Tab);
        Row(0x10, K.Q, K.W, K.E, K.R, K.T, K.Y, K.U, K.I, K.O, K.P, K.LeftBracket, K.RightBracket, K.Enter, K.LeftControl);
        Row(0x1E, K.A, K.S, K.D, K.F, K.G, K.H, K.J, K.K, K.L, K.Semicolon, K.Apostrophe, K.Grave, K.LeftShift, K.Backslash);
        Row(0x2C, K.Z, K.X, K.C, K.V, K.B, K.N, K.M, K.Comma, K.Period, K.Slash, K.RightShift);
        m[K.LeftAlt] = 0x38; m[K.Space] = 0x39; m[K.CapsLock] = 0x3A; m[K.NumLock] = 0x45;
        m[K.RightControl] = 0x1D; m[K.RightAlt] = 0x38;
        m[K.Up] = 0x48; m[K.Left] = 0x4B; m[K.Right] = 0x4D; m[K.Down] = 0x50;
        return m;
    }

    public int Index;                 // cs:[027A]
    public bool Fresh = true;         // true hasta vaciar la cola de teclas (la pulsacion que abrio la pantalla)
    public bool Done => Index >= Prompts.Length;
    public static byte ScanOf(Raylib_cs.KeyboardKey k) => KeyToScan.TryGetValue(k, out byte s) ? s : (byte)0;
    public readonly string[] Shown = new string[6];   // texto mostrado tras cada etiqueta (2570: nombre de tecla)
    readonly ControlMap map;
    public CoolSpotPort.ControllerConfig? Cfg;   // Controller.cfg: guarda tambien la KeyboardKey
    public KeyRedefiner(ControlMap map) { this.map = map; }

    // 2638: rechaza scancode 0x19 y repetidos entre las entradas ya fijadas [0..Index-1]. Devuelve true si es valido.
    bool Valid(byte sc)
    {
        if (sc == 0x19) return false;
        for (int i = 0; i < Index; i++) if (map.Primary[i] == sc) return false;
        return true;
    }

    // Nombre mostrado (observed 25B9-2624): modificadores cs:03E1; return/tab/space/delete cs:0409..041A; ascii >= 0x20 como glifo.
    // null = tecla rechazada (ascii < 0x20 como esc, F1-F10 (jl con signo), sin ascii).
    static string? NameOf(byte sc)
    {
        if (sc >= Ascii.Length) return null;
        byte a = Ascii[sc];
        if (a >= 0x80 && a <= 0x84) return ModNames[a & 0x7F];
        return a switch { 0x0D => "return", 0x09 => "tab", 0x20 => "space", 0x08 => "delete", _ => a >= 0x20 && a < 0xC8 ? ((char)a).ToString() : null };
    }

    // Una pulsacion (raylib). Devuelve true si se acepto y se paso a la siguiente accion.
    public bool Press(Raylib_cs.KeyboardKey key)
    {
        if (Done || !KeyToScan.TryGetValue(key, out byte sc)) return false;
        string? name = NameOf(sc);
        if (name == null || !Valid(sc)) return false;
        map.Primary[Index] = sc;      // cs:[32E+i]
        Shown[Index] = name;
        if (Cfg != null) Cfg.Keys[Index] = key;
        Index++;
        return true;
    }
}
