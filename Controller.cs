using Raylib_cs;
namespace CoolSpotPort;

public enum PadType { Compatible, Sony, Microsoft }

// Configuracion de controles (Controller.cfg junto al ejecutable). Teclado: 6 teclas redefinibles; joystick: solo Disparo y Salto (el direccional es el analogico izquierdo).
// Nombre mostrado: fabricante + tipo + numero de ranura raylib (indice + 1): "Sony Joy #1", "Microsoft Joy #3", "Compatible Joy #2".
public sealed class ControllerConfig
{
    // Orden = KeyRedefiner.Prompts / ControlMap.Primary: izquierda, derecha, arriba, abajo, disparo, salto.
    public readonly KeyboardKey[] Keys = Defaults();
    public bool UseJoystick;
    public int JoystickIndex;                                   // indice raylib del mando elegido
    public GamepadButton PadFire = GamepadButton.RightFaceLeft; // PS: cuadrado, Xbox: X (raylib-cs XML: "PS3: Square, Xbox: X")
    public GamepadButton PadJump = GamepadButton.RightFaceDown; // PS: cruz, Xbox: A
    public string Path = "";

    static KeyboardKey[] Defaults() => new[] { KeyboardKey.Left, KeyboardKey.Right, KeyboardKey.Up, KeyboardKey.Down, KeyboardKey.LeftControl, KeyboardKey.LeftAlt };
    static readonly string[] KeyNames = { "Left", "Right", "Up", "Down", "Fire", "Jump" };

    public void ResetPadButtons() { PadFire = GamepadButton.RightFaceLeft; PadJump = GamepadButton.RightFaceDown; }   // mismas posiciones fisicas en las 3 clases

    // ---- clasificacion ----
    static readonly string[] SonyIds = { "wireless controller", "playstation", "dualshock", "dualsense", "ps3", "ps4", "ps5", "054c" };
    static readonly string[] MsIds = { "xbox", "x-box", "xinput", "045e" };
    public static PadType Detect(string? name)
    {
        string n = (name ?? "").ToLowerInvariant();
        foreach (var s in SonyIds) if (n.Contains(s)) return PadType.Sony;
        foreach (var s in MsIds) if (n.Contains(s)) return PadType.Microsoft;
        return PadType.Compatible;
    }
    public static string Label(PadType t) => t switch { PadType.Sony => "SONY", PadType.Microsoft => "MICROSOFT", _ => "COMPATIBLE" };

    public static string ButtonName(PadType t, GamepadButton b)
    {
        if (t == PadType.Sony)
            switch (b) { case GamepadButton.RightFaceDown: return "CROSS"; case GamepadButton.RightFaceRight: return "CIRCLE"; case GamepadButton.RightFaceLeft: return "SQUARE"; case GamepadButton.RightFaceUp: return "TRIANGLE"; }
        else if (t == PadType.Microsoft)
            switch (b) { case GamepadButton.RightFaceDown: return "A"; case GamepadButton.RightFaceRight: return "B"; case GamepadButton.RightFaceLeft: return "X"; case GamepadButton.RightFaceUp: return "Y"; }
        return "BTN " + (int)b;
    }

    // Lista de mandos conectados: (indice raylib, texto "Sony Joy #1").
    public static List<(int Index, PadType Type, string Text)> DetectPads()
    {
        var l = new List<(int, PadType, string)>();
        for (int i = 0; i < 4; i++)
            if (Raylib.IsGamepadAvailable(i))
            {
                var t = Detect(Raylib.GetGamepadName_(i));
                string lab = Label(t); lab = lab[0] + lab.Substring(1).ToLowerInvariant();
                l.Add((i, t, $"{lab} Joy #{i + 1}"));
            }
        return l;
    }

    public PadType CurrentType => Raylib.IsGamepadAvailable(JoystickIndex) ? Detect(Raylib.GetGamepadName_(JoystickIndex)) : PadType.Compatible;
    public bool JoystickActive => UseJoystick && Raylib.IsGamepadAvailable(JoystickIndex);
    public string ModeText()
    {
        if (!UseJoystick) return "keyboard";
        foreach (var p in DetectPads()) if (p.Index == JoystickIndex) return p.Text;
        return "no joystick";
    }

    // Row "controls:": teclado -> mando 1 -> mando 2 ... -> teclado. Al elegir un mando se restauran los botones por defecto.
    public void CycleMode()
    {
        var pads = DetectPads();
        int pos = UseJoystick ? pads.FindIndex(p => p.Index == JoystickIndex) : -1;
        if (pos + 1 < pads.Count) { UseJoystick = true; JoystickIndex = pads[pos + 1].Index; ResetPadButtons(); }
        else UseJoystick = false;
    }

    // ---- archivo ----
    public static ControllerConfig LoadOrCreate(string path)
    {
        var c = new ControllerConfig { Path = path };
        if (!File.Exists(path)) { c.Save(); return c; }
        foreach (string raw in File.ReadAllLines(path))
        {
            int eq = raw.IndexOf('='); if (eq < 0 || raw.TrimStart().StartsWith("#")) continue;
            string k = raw.Substring(0, eq).Trim(), v = raw.Substring(eq + 1).Trim();
            int ki = Array.FindIndex(KeyNames, x => x.Equals(k, StringComparison.OrdinalIgnoreCase));
            if (ki >= 0) { if (Enum.TryParse(v, true, out KeyboardKey kk) && kk != KeyboardKey.Null) c.Keys[ki] = kk; }
            else if (k.Equals("Mode", StringComparison.OrdinalIgnoreCase)) c.UseJoystick = v.Equals("Joystick", StringComparison.OrdinalIgnoreCase);
            else if (k.Equals("Joystick", StringComparison.OrdinalIgnoreCase)) { if (int.TryParse(v, out int j) && j >= 0 && j < 4) c.JoystickIndex = j; }
            else if (k.Equals("PadFire", StringComparison.OrdinalIgnoreCase)) { if (Enum.TryParse(v, true, out GamepadButton b)) c.PadFire = b; }
            else if (k.Equals("PadJump", StringComparison.OrdinalIgnoreCase)) { if (Enum.TryParse(v, true, out GamepadButton b)) c.PadJump = b; }
        }
        return c;
    }

    public void Save()
    {
        var sb = new System.Text.StringBuilder();
        sb.AppendLine("# CoolSpot controller configuration. Mode = Keyboard | Joystick");
        sb.AppendLine("Mode=" + (UseJoystick ? "Joystick" : "Keyboard"));
        for (int i = 0; i < 6; i++) sb.AppendLine($"{KeyNames[i]}={Keys[i]}");
        sb.AppendLine("Joystick=" + JoystickIndex);
        sb.AppendLine("PadFire=" + PadFire);
        sb.AppendLine("PadJump=" + PadJump);
        File.WriteAllText(Path, sb.ToString());
    }

    // ---- entrada en juego ----
    public bool KeyDown(int i) => Raylib.IsKeyDown(Keys[i]);

    // Hook para ControlMap (F044): port201 activo en bajo (bit4 = boton1/disparo, bit5 = boton2/salto); ejes escalados con centro 128
    // (izq si ax < 64, der si ax > 192; mismo criterio de umbral 0.5 del analogico izquierdo).
    public (byte port201, bool axesValid, ushort ax, ushort ay, ushort cx, ushort cy) PollHook()
    {
        int g = JoystickIndex;
        byte p = 0xFF;
        if (Raylib.IsGamepadButtonDown(g, PadFire)) p &= 0xEF;
        if (Raylib.IsGamepadButtonDown(g, PadJump)) p &= 0xDF;
        ushort ax = (ushort)(128 + Math.Clamp(Raylib.GetGamepadAxisMovement(g, GamepadAxis.LeftX), -1f, 1f) * 128);
        ushort ay = (ushort)(128 + Math.Clamp(Raylib.GetGamepadAxisMovement(g, GamepadAxis.LeftY), -1f, 1f) * 128);
        return (p, true, ax, ay, 128, 128);
    }

    // ---- navegacion de menus con joystick (solo si el control por defecto es joystick) ----
    bool pu, pd;
    public (bool up, bool down, bool activate) NavPoll()
    {
        if (!JoystickActive) return (false, false, false);
        int g = JoystickIndex;
        float y = Raylib.GetGamepadAxisMovement(g, GamepadAxis.LeftY);
        bool u = y < -0.5f || Raylib.IsGamepadButtonDown(g, GamepadButton.LeftFaceUp), d = y > 0.5f || Raylib.IsGamepadButtonDown(g, GamepadButton.LeftFaceDown);
        var r = (u && !pu, d && !pd, Raylib.IsGamepadButtonPressed(g, PadFire) || Raylib.IsGamepadButtonPressed(g, PadJump));
        pu = u; pd = d;
        return r;
    }
    public bool AnyPadPressed() => JoystickActive && Raylib.GetGamepadButtonPressed() != 0;
}

// Pantalla "redefine keys" en modo joystick: solo Disparo y Salto. Captura el primer boton pulsado del mando elegido.
public sealed class JoyRedefiner
{
    public static readonly (string Label, int Col, int Y)[] Prompts = { ("fire:", 0x0D, 0x6C), ("jump:", 0x0D, 0x78) };
    public int Index;
    public bool Fresh = true;
    public bool Done => Index >= Prompts.Length;
    public readonly string[] Shown = new string[2];
    readonly ControllerConfig cfg;
    readonly GamepadButton oldFire, oldJump;
    public JoyRedefiner(ControllerConfig cfg) { this.cfg = cfg; oldFire = cfg.PadFire; oldJump = cfg.PadJump; }
    public void Cancel() { cfg.PadFire = oldFire; cfg.PadJump = oldJump; }   // Esc: restaura sin guardar

    bool waitRelease;
    // Un paso por fotograma. anyDown: algun boton del mando sigue pulsado. b: boton pulsado este fotograma (0 = ninguno).
    // El primer fotograma (el de la pulsacion que abrio la pantalla) se consume y se ignora todo hasta soltar todos los botones.
    public bool Tick(bool anyDown, int b)
    {
        if (Fresh) { Fresh = false; waitRelease = true; return false; }
        if (waitRelease) { if (!anyDown) waitRelease = false; return false; }
        return b != 0 && Press((GamepadButton)b);
    }
    public static bool AnyButtonDown(int g)
    {
        for (int i = 1; i <= 17; i++) if (Raylib.IsGamepadButtonDown(g, (GamepadButton)i)) return true;
        return false;
    }

    public bool Press(GamepadButton b)
    {
        if (Done || b == GamepadButton.Unknown) return false;
        if (Index == 1 && b == cfg.PadFire) return false;     // no repetir entre Disparo y Salto
        if (Index == 0) cfg.PadFire = b; else cfg.PadJump = b;
        Shown[Index] = ControllerConfig.ButtonName(cfg.CurrentType, b);
        Index++;
        return true;
    }
}
