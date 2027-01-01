using Raylib_cs;
namespace CoolSpotPort;

// Menu Tab (port, no existe en el original): overlay semitransparente sobre el juego con 4 pestanas (Graphics, Sound, Game, Controller).
// Navegacion: con el foco en la barra de pestanas, izquierda/derecha cambian de pestana y abajo entra en las filas; en las filas, arriba/abajo
// seleccionan, izquierda/derecha cambian el valor (Enter/Espacio lo cicla o inicia la redefinicion), AvPag/RePag (o LB/RB) cambian de pestana, Tab abre; Esc cierra (Tab dentro no hace nada).
// Todo se aplica y se guarda al instante: Config.cfg (LivesAtStart, Fullscreen, ShowFps, MaxFps, RemoveBorders, FilterScaling, FilterPixelArt, FilterEffects, SoundVolume) y Controller.cfg (modo, teclas, botones).
// Texto con fuente TrueType del sistema (segoeui/arial/consola/tahoma, en espacio de ventana); respaldo: MenuFont (cset.xun del juego; solo minusculas, digitos y puntuacion basica).
public sealed class OptionsOverlay
{
    public struct In
    {
        public bool Up, Down, Left, Right, Activate, Close, TabPrev, TabNext;
        public KeyboardKey Key;          // primera tecla pulsada este fotograma (captura de redefinicion)
        public GamepadButton Pad;        // boton del mando pulsado este fotograma (captura de redefinicion)
        public bool PadAnyDown;          // algun boton del mando mantenido
    }

    public static readonly string[] TabNames = { "game", "graphics", "sound", "controller" };
    public const int TabGame = 0, TabGraphics = 1, TabSound = 2, TabController = 3;
    static readonly string[] KeyLabels = { "left", "right", "up", "down", "fire", "jump" };   // = ControllerConfig.Keys (izq, der, arriba, abajo, disparo, salto)
    public const int VolumeStep = 5;

    public int TabIndex = TabGame;
    public int Row = -1;                  // -1 = foco en la barra de pestanas
    public bool Closed;
    // Accion pedida por el overlay al cerrarse (la ejecuta Program en el bucle principal): pestana Game, filas "back to main menu" / "exit game".
    public enum OverlayAction { None, BackToMenu, ExitGame }
    public OverlayAction Action;
    public bool Capturing;               // esperando tecla/boton para la fila Row
    bool waitRelease;                     // captura de mando: espera a soltar el boton que activo la fila

    readonly GameConfig gc;
    readonly ControllerConfig cc;
    public Func<List<(int Index, PadType Type, string Text)>> Pads = ControllerConfig.DetectPads;
    public Action<FullscreenMode>? OnFullscreen;   // aplica la pantalla completa (Program)
    public Action? OnControllerChanged;            // modo/teclas cambiados (Program sincroniza ControlMap/menu)
    public Action<int>? OnMaxFps;                  // aplica el limite de fps (Raylib.SetTargetFPS)
    public Action<bool>? OnRemoveBorders;          // recalcula el rectangulo de contenido (Program)
    public Action<int>? OnSound;                   // efecto de menu (id de SoundBank) al cambiar el volumen

    public OptionsOverlay(GameConfig gc, ControllerConfig cc) { this.gc = gc; this.cc = cc; }

    // ---- estructura de filas ----
    public const int GraphicsFiltersRow = 4;
    public static readonly int[] MaxFpsPresets = { 30, 60, 75, 90, 120, 144, 165, 240 };
    public bool InFilters;                // submenu Filters abierto (pestana Graphics, fila GraphicsFiltersRow)
    public int FRow;                      // fila del submenu (0..6)
    public static readonly string[] FilterNames = { "bilinear", "sharp bilinear", "fsr", "xbr", "scale3x", "vibrance", "scanlines" };
    public static readonly string[] FilterGroups = { "scaling", "pixel art", "effects" };
    public static int FilterGroupOf(int r) => r < 3 ? 0 : r < 5 ? 1 : 2;
    public bool FilterOn(int r) => r switch
    {
        < 3 => (int)gc.FilterScaling == r + 1,
        < 5 => (int)gc.FilterPixelArt == r - 3 + 1,
        _ => (int)gc.FilterEffects == r - 5 + 1,
    };
    // Un filtro por grupo: activar uno desactiva el resto del grupo; desactivar el activo deja el grupo en Off.
    public void SetFilter(int r, bool on)
    {
        if (r < 3) gc.FilterScaling = on ? (FilterScaling)(r + 1) : FilterScaling.Off;
        else if (r < 5) gc.FilterPixelArt = on ? (FilterPixelArt)(r - 3 + 1) : FilterPixelArt.Off;
        else gc.FilterEffects = on ? (FilterEffects)(r - 5 + 1) : FilterEffects.Off;
        gc.SaveOverlayKeys();
    }
    public string FilterValue(int r) => FilterOn(r) ? "on" : "off";
    public int RowCount => TabIndex switch { TabGraphics => 5, TabSound => 1, TabGame => 3, _ => 1 + (cc.UseJoystick ? 2 : 6) };
    // Fila de controller -> indice en cc.Keys (teclado: 0..5) o -1 para el boton de mando (fire/jump = filas 1/2).
    int KeyIndexOfRow(int row) => cc.UseJoystick ? (row == 1 ? 4 : 5) : row - 1;

    public string RowLabel(int row)
    {
        switch (TabIndex)
        {
            case TabGraphics: return row switch { 0 => "fullscreen", 1 => "show fps", 2 => "max fps", 3 => "remove borders", _ => "filters" };
            case TabSound: return "sound volume";
            case TabGame: return row switch { 0 => "lives at start", 1 => "back to main menu", _ => "exit game" };
        }
        if (row == 0) return "device";
        return KeyLabels[KeyIndexOfRow(row)];
    }

    public string RowValue(int row)
    {
        switch (TabIndex)
        {
            case TabGraphics:
                return row switch
                {
                    0 => gc.Fullscreen switch { FullscreenMode.Original => "original", FullscreenMode.Widescreen => "widescreen", _ => "no" },
                    1 => gc.ShowFps ? "on" : "off",
                    2 => gc.MaxFps.ToString(),
                    3 => gc.RemoveBorders ? "on" : "off",
                    _ => "...",
                };
            case TabSound: return gc.SoundVolume.ToString();
            case TabGame: return row == 0 ? gc.LivesAtStart.ToString() : "";
        }
        if (row == 0) return DeviceText();
        if (Capturing && row == Row) return cc.UseJoystick ? "press a button" : "press a key";
        int ki = KeyIndexOfRow(row);
        if (cc.UseJoystick) return ControllerConfig.ButtonName(CurrentPadType(), ki == 4 ? cc.PadFire : cc.PadJump).ToLowerInvariant();
        return KeyName(cc.Keys[ki]);
    }

    PadType CurrentPadType()   // tipo del mando elegido segun la lista de mandos conectados
    {
        foreach (var p in Pads()) if (p.Index == cc.JoystickIndex) return p.Type;
        return PadType.Compatible;
    }

    public string DeviceText()
    {
        if (!cc.UseJoystick) return "keyboard";
        foreach (var p in Pads()) if (p.Index == cc.JoystickIndex) return p.Text;
        return "no joystick";
    }
    // El glifo '#' de cset.xun es un "TM": al dibujar, "Sony Joy #1" se muestra como "sony joy 1".
    static string Show(string v) => v.Replace("#", "");

    public static string KeyName(KeyboardKey k)
    {
        string n = k.ToString();
        switch (k)
        {
            case KeyboardKey.Zero: return "0"; case KeyboardKey.One: return "1"; case KeyboardKey.Two: return "2"; case KeyboardKey.Three: return "3"; case KeyboardKey.Four: return "4";
            case KeyboardKey.Five: return "5"; case KeyboardKey.Six: return "6"; case KeyboardKey.Seven: return "7"; case KeyboardKey.Eight: return "8"; case KeyboardKey.Nine: return "9";
        }
        return System.Text.RegularExpressions.Regex.Replace(n, "(?<!^)([A-Z])", " $1").ToLowerInvariant();
    }

    // ---- logica (un paso por fotograma de render) ----
    public void Step(In i)
    {
        if (Capturing) { StepCapture(i); return; }
        if (InFilters) { StepFilters(i); return; }
        if (i.Close) { Closed = true; return; }
        if (i.TabPrev) ChangeTab(-1);
        if (i.TabNext) ChangeTab(+1);
        if (Row < 0)
        {
            if (i.Left) ChangeTab(-1); else if (i.Right) ChangeTab(+1);
            else if (i.Down || i.Activate) Row = 0;
            return;
        }
        if (i.Up) { Row--; return; }
        if (i.Down) { Row = Math.Min(Row + 1, RowCount - 1); return; }
        if (i.Left) Adjust(-1, false);
        else if (i.Right) Adjust(+1, false);
        else if (i.Activate) Activate();
    }

    void StepFilters(In i)
    {
        if (i.Close) { InFilters = false; return; }
        if (i.Up) FRow = Math.Max(FRow - 1, 0);
        else if (i.Down) FRow = Math.Min(FRow + 1, FilterNames.Length - 1);
        else if (i.Left || i.Right || i.Activate) SetFilter(FRow, !FilterOn(FRow));
    }

    void ChangeTab(int d)
    {
        TabIndex = (TabIndex + d + TabNames.Length) % TabNames.Length;
        Row = Math.Min(Row, RowCount - 1);
    }

    bool IsBindingRow => TabIndex == TabController && Row >= 1;

    bool IsActionRow => TabIndex == TabGame && Row >= 1;   // filas "back to main menu" (1) y "exit game" (2)

    void Activate()
    {
        if (IsActionRow) { Action = Row == 1 ? OverlayAction.BackToMenu : OverlayAction.ExitGame; Closed = true; return; }
        if (IsBindingRow) { Capturing = true; waitRelease = true; return; }
        Adjust(+1, true);
    }

    // Cambia el valor de la fila actual y lo aplica/guarda al instante. wrap: Enter/Espacio dan la vuelta; izquierda/derecha se detienen en los limites.
    void Adjust(int d, bool wrap)
    {
        switch (TabIndex)
        {
            case TabGraphics:
                if (Row == 0)
                {
                    int m = ((int)gc.Fullscreen + d + 3) % 3;
                    gc.Fullscreen = (FullscreenMode)m; gc.SaveOverlayKeys(); OnFullscreen?.Invoke(gc.Fullscreen);
                }
                else if (Row == 1) { gc.ShowFps = !gc.ShowFps; gc.SaveOverlayKeys(); }
                else if (Row == 2)
                {
                    int cur = gc.MaxFps, nv = cur;
                    if (d > 0) { nv = MaxFpsPresets.FirstOrDefault(p => p > cur); if (nv == 0) nv = wrap ? MaxFpsPresets[0] : cur; }
                    else { nv = MaxFpsPresets.LastOrDefault(p => p < cur); if (nv == 0) nv = wrap ? MaxFpsPresets[^1] : cur; }
                    if (nv != cur) { gc.MaxFps = nv; gc.SaveOverlayKeys(); OnMaxFps?.Invoke(nv); }
                }
                else if (Row == 3) { gc.RemoveBorders = !gc.RemoveBorders; gc.SaveOverlayKeys(); OnRemoveBorders?.Invoke(gc.RemoveBorders); }
                else if (d > 0 || wrap) { InFilters = true; FRow = 0; }
                return;
            case TabSound:
            {
                int v = gc.SoundVolume + d * VolumeStep;
                v = wrap && v > 100 ? 0 : Math.Clamp(v, 0, 100);
                if (v != gc.SoundVolume) { gc.SoundVolume = v; SoundBank.Volume = v; gc.SaveOverlayKeys(); OnSound?.Invoke(3); }
                return;
            }
            case TabGame:
            {
                if (Row != 0) return;   // filas de accion: izquierda/derecha no hacen nada
                int v = gc.LivesAtStart + d;
                v = wrap && v > GameConfig.MaxLives ? 1 : Math.Clamp(v, 1, GameConfig.MaxLives);
                if (v != gc.LivesAtStart) { gc.LivesAtStart = v; gc.SaveOverlayKeys(); }
                return;
            }
        }
        if (Row == 0) CycleDevice(d);
    }

    // keyboard -> mando 1 -> mando 2 ... (circular). Al elegir otro mando se restauran los botones por defecto (igual que ControllerConfig.CycleMode).
    void CycleDevice(int d)
    {
        var pads = Pads();
        int cur = !cc.UseJoystick ? 0 : pads.FindIndex(p => p.Index == cc.JoystickIndex) + 1;   // -1 + 1 = 0 si el mando elegido ya no esta conectado
        int n = pads.Count + 1, next = ((cur + d) % n + n) % n;
        if (next == 0) cc.UseJoystick = false;
        else
        {
            if (!cc.UseJoystick || cc.JoystickIndex != pads[next - 1].Index) cc.ResetPadButtons();
            cc.UseJoystick = true; cc.JoystickIndex = pads[next - 1].Index;
        }
        Row = Math.Min(Row, RowCount - 1);
        SaveController();
    }

    void SaveController()
    {
        if (cc.Path.Length > 0) cc.Save();
        OnControllerChanged?.Invoke();
    }

    // Redefinicion: Esc/Tab cancelan. Teclado: acepta cualquier tecla salvo P (pausa), Tab y Esc; si la tecla ya estaba en otra accion, se intercambian.
    // Mando: primer boton pulsado (tras soltar todos); se rechazan las cruces direccionales (definen izquierda/derecha); disparo/salto se intercambian si coinciden.
    void StepCapture(In i)
    {
        if (i.Close) { Capturing = false; return; }
        int ki = KeyIndexOfRow(Row);
        if (cc.UseJoystick)
        {
            if (waitRelease) { if (!i.PadAnyDown) waitRelease = false; return; }
            GamepadButton b = i.Pad;
            if (b == GamepadButton.Unknown || (int)b <= (int)GamepadButton.LeftFaceLeft) return;   // LeftFaceUp..Left = cruz direccional
            if (ki == 4) { if (b == cc.PadJump) cc.PadJump = cc.PadFire; cc.PadFire = b; }
            else { if (b == cc.PadFire) cc.PadFire = cc.PadJump; cc.PadJump = b; }
            Capturing = false; SaveController();
            return;
        }
        KeyboardKey k = i.Key;
        if (k == KeyboardKey.Null || k == KeyboardKey.P || k == KeyboardKey.Tab || k == KeyboardKey.Escape) return;
        int j = Array.IndexOf(cc.Keys, k);
        if (j >= 0 && j != ki) cc.Keys[j] = cc.Keys[ki];
        cc.Keys[ki] = k;
        Capturing = false; SaveController();
    }

    // ---- entrada (raylib) ----
    sealed class Rep
    {
        double next; bool held;
        public bool Fire(bool down, double now)
        {
            if (!down) { held = false; return false; }
            if (!held) { held = true; next = now + 0.4; return true; }
            if (now >= next) { next = now + 0.07; return true; }
            return false;
        }
    }
    readonly Rep rUp = new(), rDown = new(), rLeft = new(), rRight = new();

    public In Poll(double now)
    {
        var i = new In();
        static bool K(KeyboardKey k) => Raylib.IsKeyPressed(k) || Raylib.IsKeyPressedRepeat(k);
        i.Up = K(KeyboardKey.Up) || K(KeyboardKey.Kp8);
        i.Down = K(KeyboardKey.Down) || K(KeyboardKey.Kp2);
        i.Left = K(KeyboardKey.Left) || K(KeyboardKey.Kp4);
        i.Right = K(KeyboardKey.Right) || K(KeyboardKey.Kp6);
        i.Activate = Raylib.IsKeyPressed(KeyboardKey.Enter) || Raylib.IsKeyPressed(KeyboardKey.Space) || Raylib.IsKeyPressed(KeyboardKey.KpEnter);
        i.Close = Raylib.IsKeyPressed(KeyboardKey.Escape);   // Tab ya no cierra ni reabre el overlay estando dentro (solo Esc)
        i.TabPrev = Raylib.IsKeyPressed(KeyboardKey.PageUp);
        i.TabNext = Raylib.IsKeyPressed(KeyboardKey.PageDown);
        int k;
        while ((k = Raylib.GetKeyPressed()) != 0) if (i.Key == KeyboardKey.Null) i.Key = (KeyboardKey)k;
        if (cc.JoystickActive)
        {
            int g = cc.JoystickIndex;
            float ax = Raylib.GetGamepadAxisMovement(g, GamepadAxis.LeftX), ay = Raylib.GetGamepadAxisMovement(g, GamepadAxis.LeftY);
            i.Up |= rUp.Fire(ay < -0.5f || Raylib.IsGamepadButtonDown(g, GamepadButton.LeftFaceUp), now);
            i.Down |= rDown.Fire(ay > 0.5f || Raylib.IsGamepadButtonDown(g, GamepadButton.LeftFaceDown), now);
            i.Left |= rLeft.Fire(ax < -0.5f || Raylib.IsGamepadButtonDown(g, GamepadButton.LeftFaceLeft), now);
            i.Right |= rRight.Fire(ax > 0.5f || Raylib.IsGamepadButtonDown(g, GamepadButton.LeftFaceRight), now);
            i.Activate |= Raylib.IsGamepadButtonPressed(g, cc.PadFire) || Raylib.IsGamepadButtonPressed(g, cc.PadJump);
            i.Close |= Raylib.IsGamepadButtonPressed(g, GamepadButton.MiddleRight);
            i.TabPrev |= Raylib.IsGamepadButtonPressed(g, GamepadButton.LeftTrigger1);
            i.TabNext |= Raylib.IsGamepadButtonPressed(g, GamepadButton.RightTrigger1);
            i.Pad = (GamepadButton)Raylib.GetGamepadButtonPressed();
            i.PadAnyDown = JoyRedefiner.AnyButtonDown(g);
        }
        return i;
    }

    // ---- dibujo (coordenadas virtuales 320x200 dentro del rectangulo de contenido c) ----
    static readonly Color ScrimTop = new(2, 5, 14, 150), ScrimBot = new(0, 0, 8, 220), PanelTop = new(15, 26, 56, 255), PanelBot = new(5, 9, 22, 255), PanelLine = new(74, 100, 158, 255),
        Accent = new(214, 32, 48, 255), AccentHi = new(244, 72, 84, 255), DarkRed = new(56, 8, 22, 255), Green = new(40, 190, 95, 255), GreenDark = new(10, 70, 40, 255),   // Green = verde 7UP
        Amber = new(255, 190, 60, 255), Cyan = new(80, 195, 240, 255), Violet = new(175, 140, 255, 255), LimeEnd = new(175, 242, 100, 255),
        TextOn = new(255, 255, 255, 255), TextOff = new(176, 190, 220, 255), TextDim = new(125, 140, 175, 255), TextDark = new(4, 36, 18, 255),
        CardBg = new(20, 31, 62, 235), CardLine = new(46, 64, 112, 190), CardSel = new(66, 22, 46, 255), CardDanger = new(44, 16, 32, 235), CardDangerLine = new(120, 30, 50, 200),
        KeyCap = new(30, 45, 88, 255), KeyShadow = new(8, 13, 30, 255), SwOff = new(52, 64, 98, 255), CapBg = new(9, 15, 34, 255), SegOff = new(34, 46, 78, 255);

    // ---- fuente TrueType del sistema (solo el texto del overlay; el resto del juego sigue con MenuFont) ----
    // Orden de preferencia; si ninguna existe (o no carga) se usa MenuFont como respaldo. El texto se dibuja en espacio de ventana (DrawText) para que se vea nitido.
    static readonly string[] FontFiles = { "segoeui.ttf", "arial.ttf", "consola.ttf", "tahoma.ttf" };
    public static string? FontPath;                       // ruta elegida (null = respaldo MenuFont)
    static bool _fontSearched;
    static readonly Dictionary<int, Font> Fonts = new();  // por tamano en pixeles de ventana
    const float TS = 9f, TitleSize = 14f, Spc = 0.3f;    // tamanos en pixeles virtuales (320x200)
    // Escala virtual -> ventana: _sx horizontal, _sy vertical (en ORIGINAL a pantalla completa el pixel DOS no es cuadrado: _sy > _sx). _scale = escala de la fuente = min(_sx,_sy).
    float _sx = 3f, _sy = 3f, _scale = 3f;
    readonly List<(float X, float CY, string T, Color C, float Size)> q = new();

    static void FindFont()
    {
        if (_fontSearched) return;
        _fontSearched = true;
        string dir = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
        foreach (var n in FontFiles) { string pth = Path.Combine(dir, n); if (File.Exists(pth)) { FontPath = pth; break; } }
    }
    static bool TryFont(int px, out Font font)
    {
        font = default;
        FindFont();
        if (FontPath == null) return false;
        if (Fonts.TryGetValue(px, out font)) return true;
        var cps = new int[224]; for (int i = 0; i < cps.Length; i++) cps[i] = 32 + i;   // ASCII + Latin-1
        var fnt = Raylib.LoadFontEx(FontPath, px, cps, cps.Length);
        if (fnt.Texture.Id == 0 || fnt.GlyphCount == 0) { FontPath = null; return false; }
        Raylib.SetTextureFilter(fnt.Texture, TextureFilter.Bilinear);
        Fonts[px] = fnt; font = fnt; return true;
    }
    public static void UnloadFonts() { foreach (var f in Fonts.Values) Raylib.UnloadFont(f); Fonts.Clear(); }

    static readonly System.Text.RegularExpressions.Regex Acronyms = new(@"\b(fps|fsr|xbr)\b", System.Text.RegularExpressions.RegexOptions.Compiled);
    // Presentacion con la fuente TrueType: mayuscula inicial y siglas en mayusculas (los datos internos siguen en minusculas).
    static string Pretty(string s)
    {
        s = Acronyms.Replace(s, m => m.Value.ToUpperInvariant());
        for (int i = 0; i < s.Length; i++) if (char.IsLetter(s[i])) return s.Substring(0, i) + char.ToUpperInvariant(s[i]) + s.Substring(i + 1);
        return s;
    }
    bool Ttf(float size, out Font font) => TryFont((int)Math.Round(size * _scale), out font);
    // Ancho en pixeles virtuales.
    float W(string t, float size = TS)
    {
        if (Ttf(size, out var fo)) return Raylib.MeasureTextEx(fo, Pretty(t), (int)Math.Round(size * _scale), Spc * _scale).X / _sx;
        return MenuFont.Width(t, size >= TitleSize ? 2 : 1);
    }
    string Fit(string t, float maxW)
    {
        if (W(t) <= maxW) return t;
        while (t.Length > 1 && W(t + "...") > maxW) t = t.Substring(0, t.Length - 1);
        return t + "...";
    }
    // Altura de mayuscula (H) de la fuente en pixeles de ventana: (distancia del origen de DrawTextEx al borde superior de la H, alto de la H). Se mide del propio glifo.
    static readonly Dictionary<int, (float Top, float H)> CapCache = new();
    static (float Top, float H) Cap(int px, Font fo)
    {
        if (CapCache.TryGetValue(px, out var v)) return v;
        var gi = Raylib.GetGlyphInfo(fo, 'H');
        v = (gi.OffsetY, gi.Image.Height > 0 ? gi.Image.Height : px * 0.7f);
        CapCache[px] = v; return v;
    }
    // Semialtura de la linea de texto en pixeles virtuales: centro vertical del texto = y + HalfH. Los rectangulos de seleccion (fila/pestana) se centran en ry+4 = y + HalfH(TS).
    static float HalfH(float size) => size >= TitleSize ? 7f : 4f;
    // Con TrueType encola el texto (se dibuja en DrawText, en espacio de ventana); si no, MenuFont directo sobre la textura virtual.
    // y = borde superior de la linea (como el MenuFont); en TrueType la linea se centra verticalmente (centro de la H) en y + HalfH.
    void Txt(MenuFont f, float x, float y, string t, Color c, float size = TS)
    {
        if (Ttf(size, out _)) q.Add((x, y + HalfH(size), Pretty(t), A(c), size));
        else f.PrintPx((int)x, (int)y, t, 0, A(c), size >= TitleSize ? 2 : 1);
    }
    // Texto TrueType encolado por Draw -> ventana. dst = destino del contenido en la ventana; c = rectangulo de contenido (virtual).
    // Cada entrada q lleva el centro vertical (virtual); el origen de DrawTextEx se calcula con la misma fuente/tamano usados en MeasureTextEx (W).
    public void DrawText(Rectangle dst, (int X, int Y, int W, int H) c)
    {
        foreach (var (x, cy, t, col, size) in q)
        {
            int px = (int)Math.Round(size * _scale);
            if (!TryFont(px, out var fo)) continue;
            var cap = Cap(px, fo);
            float wy = dst.Y + (cy - c.Y) * _sy - (cap.Top + cap.H / 2f);
            Raylib.DrawTextEx(fo, t, new System.Numerics.Vector2(dst.X + (x - c.X) * _sx, wy), px, Spc * _scale, col);
        }
        q.Clear();
    }

    // ---- diseno "Cool Spot neon": scrim degradado, panel central con cabecera de marca (spot + gafas), pestanas-tarjeta, filas-tarjeta con icono por tipo,
    //      controles propios (interruptor deslizante, capsula con flechas, barra de volumen por segmentos, tecla 3D) y pie con chips de tecla/mando.
    // Entrada animada (fade + deslizamiento, 150 ms) segun el tiempo real 'now'; solo afecta al dibujo. Todo en coordenadas virtuales (320x200, dentro de c);
    // el texto va encolado (Txt) y se dibuja luego en espacio de ventana. Toda primitiva pasa por A() (alfa de la animacion de entrada).
    const double EnterSecs = 0.15;
    float _fade = 1f, _dt;                // _fade = alfa de entrada, _dt = segundos desde el fotograma anterior (animacion de interruptores)
    int _dy;                              // desplazamiento vertical de entrada (px virtuales)
    double _t0 = -1, _lastNow;
    bool _lastFilters;
    public bool NoAnim;                   // depuracion (--overlay-shot): sin animacion de entrada
    readonly Dictionary<int, float> _sw = new();   // posicion (0..1) del mando de cada interruptor

    Color A(Color c) => _fade >= 1f ? c : new Color(c.R, c.G, c.B, (int)(c.A * _fade));
    static Color Mix(Color a, Color b, float t) => new Color((int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t), (int)(a.A + (b.A - a.A) * t));
    void RR(int x, int y, int w, int h, int rad, Color c) => Raylib.DrawRectangleRounded(new Rectangle(x, y, w, h), Math.Min(1f, 2f * rad / Math.Min(w, h)), 8, A(c));
    void RRLine(int x, int y, int w, int h, int rad, Color c) => Raylib.DrawRectangleRoundedLinesEx(new Rectangle(x, y, w, h), Math.Min(1f, 2f * rad / Math.Min(w, h)), 8, 1f, A(c));
    void Rect(int x, int y, int w, int h, Color c) => Raylib.DrawRectangle(x, y, w, h, A(c));
    void Dot(int x, int y, float r, Color c) => Raylib.DrawCircle(x, y, r, A(c));
    // Chevron de 4x7 px; right = apunta a la derecha.
    void Chev(int x, int cy, bool right, Color c)
    {
        for (int i = 0; i < 4; i++) Rect(right ? x + i : x + 3 - i, cy - 3 + i, 1, 7 - 2 * i, c);
    }

    // ---- iconos 7x7 ('#' = color del icono, 'k' = negro, 'w' = blanco) ----
    static readonly string[] BmSpot = { "..###..", ".#####.", "#kk#kk#", "#######", "#######", ".#www#.", "..###.." };
    static readonly string[] BmHome = { "...#...", "..###..", ".#####.", "#######", ".##.##.", ".##.##.", ".##.##." };
    static readonly string[] BmPower = { "...#...", ".#.#.#.", "#..#..#", "#.....#", "#.....#", ".#...#.", "..###.." };
    static readonly string[] BmFull = { "##...##", "#.....#", ".......", ".......", ".......", "#.....#", "##...##" };
    static readonly string[] BmBars = { ".......", "......#", "....#.#", "..#.#.#", "..#.#.#", "#.#.#.#", "#######" };
    static readonly string[] BmClock = { ".#####.", "#..#..#", "#..#..#", "#..####", "#.....#", "#.....#", ".#####." };
    static readonly string[] BmBorder = { "#######", "#.....#", "#.###.#", "#.#.#.#", "#.###.#", "#.....#", "#######" };
    static readonly string[] BmSpark = { "...#...", "...#...", "..###..", "#######", "..###..", "...#...", "...#..." };
    static readonly string[] BmSpeaker = { "...#..#", "..##.#.", "###.#.#", "###.#.#", "###.#.#", "..##.#.", "...#..#" };
    static readonly string[] BmPad = { ".......", ".#####.", "##.#.##", "#.###.#", "##.#.##", ".#####.", "......." };
    static readonly string[] BmArrow = { "...#...", "..##...", ".######", "#######", ".######", "..##...", "...#..." };   // flecha a la izquierda (resto por simetria/transposicion)
    static readonly string[] BmFire = { "..###..", ".#####.", "#######", "#######", "#######", ".#####.", "..###.." };
    static readonly string[] BmJump = { "...#...", "..###..", ".#####.", "...#...", "...#...", ".......", "#######" };
    static readonly string[] BmMonitor = { "#######", "#.....#", "#.....#", "#.....#", "#######", "..###..", ".#####." };

    void Glyph(string[] bm, int x, int y, Color col, bool fx = false, bool fy = false, bool tr = false)
    {
        for (int gy = 0; gy < 7; gy++)
            for (int gx = 0; gx < 7; gx++)
            {
                int ax = fx ? 6 - gx : gx, ay = fy ? 6 - gy : gy;
                char ch = bm[tr ? ax : ay][tr ? ay : ax];
                if (ch == '#') Rect(x + gx, y + gy, 1, 1, col);
                else if (ch == 'k') Rect(x + gx, y + gy, 1, 1, Color.Black);
                else if (ch == 'w') Rect(x + gx, y + gy, 1, 1, TextOn);
            }
    }
    static (string[] Bm, Color Col, bool Fx, bool Fy, bool Tr) Ic(string[] b, Color c, bool fx = false, bool fy = false, bool tr = false) => (b, c, fx, fy, tr);
    // Icono de la fila segun pestana/fila (marcador por tipo de opcion).
    (string[] Bm, Color Col, bool Fx, bool Fy, bool Tr) RowIcon(int r)
    {
        switch (TabIndex)
        {
            case TabGame: return r == 0 ? Ic(BmSpot, AccentHi) : r == 1 ? Ic(BmHome, Cyan) : Ic(BmPower, AccentHi);
            case TabGraphics:
                return r switch { 0 => Ic(BmFull, Amber), 1 => Ic(BmBars, Green), 2 => Ic(BmClock, Cyan), 3 => Ic(BmBorder, Amber), _ => Ic(BmSpark, Violet) };
            case TabSound: return Ic(BmSpeaker, Cyan);
        }
        if (r == 0) return Ic(BmPad, Cyan);
        switch (KeyIndexOfRow(r))
        {
            case 0: return Ic(BmArrow, Violet);
            case 1: return Ic(BmArrow, Violet, fx: true);
            case 2: return Ic(BmArrow, Violet, tr: true);
            case 3: return Ic(BmArrow, Violet, fy: true, tr: true);
            case 4: return Ic(BmFire, AccentHi);
            default: return Ic(BmJump, Green);
        }
    }

    // Posicion del mando del interruptor id hacia su estado (0..1), en ~120 ms; la primera vez aparece ya en su sitio.
    float SwPos(int id, bool on)
    {
        float tgt = on ? 1f : 0f;
        if (!_sw.TryGetValue(id, out float p)) p = tgt;
        p += Math.Sign(tgt - p) * Math.Min(Math.Abs(tgt - p), _dt / 0.12f);
        _sw[id] = p;
        return p;
    }
    // Interruptor deslizante on/off (22x9) con su texto a la izquierda; re = borde derecho del control.
    void Switch(MenuFont f, int id, int re, int cy, bool on, bool sel)
    {
        float p = SwPos(id, on);
        int sx = re - 22, kx = sx + 5 + (int)Math.Round(p * 12);
        if (sel) RRLine(sx - 1, cy - 5, 24, 11, 5, new Color(255, 255, 255, 80));
        RR(sx, cy - 4, 22, 9, 4, Mix(SwOff, Green, p));
        Dot(kx, cy + 1, 3.5f, new Color(0, 0, 0, 70));
        Dot(kx, cy, 3.5f, Mix(TextOff, TextOn, p));
        string v = on ? "on" : "off";
        Txt(f, sx - 5 - W(v), cy - 4, v, on ? Green : (sel ? TextOff : TextDim));
    }
    // Capsula de valor con flechas < > (las flechas "respiran" en la fila seleccionada); devuelve su borde izquierdo.
    int Capsule(MenuFont f, int re, int cy, string v, float maxW, bool sel, double now)
    {
        v = Fit(v, Math.Max(10f, maxW - 22));
        float tw = W(v);
        int cw = Math.Max((int)Math.Ceiling(tw) + 22, 36), x = re - cw, nd = sel && Math.Sin(now * 6.0) > 0 ? 1 : 0;
        RR(x, cy - 4, cw, 9, 4, CapBg);
        RRLine(x, cy - 4, cw, 9, 4, sel ? Accent : PanelLine);
        Color ac = sel ? TextOn : TextDim;
        Chev(x + 4 - nd, cy, false, ac); Chev(x + cw - 8 + nd, cy, true, ac);
        if (v.Length > 0) Txt(f, x + (cw - tw) / 2f, cy - 4, v, sel ? TextOn : TextOff);
        return x;
    }
    // Tarjeta de fila: normal, seleccionada (brillo, degradado, borde y halo pulsante) o peligrosa (exit game).
    void Card(int x, int y, int w, int h, bool sel, bool danger, bool cap, float pulse)
    {
        if (sel)
        {
            RRLine(x - 1, y - 1, w + 2, h + 2, 5, new Color(214, 32, 48, (int)(55 + 70 * pulse)));
            RR(x, y, w, h, 4, cap ? new Color(150, 24, 44, 255) : CardSel);
            Raylib.DrawRectangleGradientH(x + 4, y + 1, w * 2 / 3, h - 2, A(new Color(214, 32, 48, 120)), A(new Color(214, 32, 48, 0)));
            Rect(x + 5, y + 1, w - 10, 1, new Color(255, 255, 255, 50));
            RRLine(x, y, w, h, 4, AccentHi);
            RR(x, y + 2, 3, h - 4, 1, AccentHi);
        }
        else
        {
            RR(x, y, w, h, 4, danger ? CardDanger : CardBg);
            RRLine(x, y, w, h, 4, danger ? CardDangerLine : CardLine);
        }
    }
    // Insignia del tipo de opcion (cuadrado redondeado con el icono dentro); cy = centro vertical.
    void Badge(int x, int cy, (string[] Bm, Color Col, bool Fx, bool Fy, bool Tr) ic, bool sel)
    {
        Color col = sel ? Mix(ic.Col, TextOn, 0.35f) : ic.Col;
        RR(x, cy - 4, 9, 9, 3, new Color(ic.Col.R, ic.Col.G, ic.Col.B, sel ? 90 : 55));
        Glyph(ic.Bm, x + 1, cy - 3, col, ic.Fx, ic.Fy, ic.Tr);
    }

    // Marco: sombra, panel con degradado vertical, marca de agua (spot), cabecera roja con el spot y gafas de sol, filete verde 7UP y etiqueta de seccion.
    void Frame(MenuFont f, int px, int py, int pw, int ph, string tag)
    {
        const int R = 8;
        for (int i = 6; i >= 1; i--) RR(px - i, py - i + 3, pw + 2 * i, ph + 2 * i, R + i, new Color(0, 0, 0, 18));
        RR(px, py, pw, 2 * R, R, PanelTop);
        RR(px, py + ph - 2 * R, pw, 2 * R, R, PanelBot);
        Raylib.DrawRectangleGradientV(px, py + R, pw, ph - 2 * R, A(PanelTop), A(PanelBot));
        Dot(px + pw - 52, py + 122, 42f, new Color(214, 32, 48, 16));
        Dot(px + pw - 52, py + 122, 36f, new Color(15, 26, 56, 30));
        RRLine(px, py, pw, ph, R, PanelLine);
        Rect(px + R, py + 1, pw - 2 * R, 1, new Color(255, 255, 255, 40));
        // cabecera de marca
        RR(px + 4, py + 4, pw - 8, 24, 6, Accent);
        RR(px + pw - 24, py + 4, 20, 24, 6, DarkRed);
        Raylib.DrawRectangleGradientH(px + 10, py + 4, pw - 20, 24, A(Accent), A(DarkRed));
        Rect(px + 10, py + 5, pw - 20, 1, new Color(255, 255, 255, 46));
        Dot(px + 150, py + 21, 3f, new Color(255, 255, 255, 22)); Dot(px + 163, py + 12, 2f, new Color(255, 255, 255, 26));
        Dot(px + 178, py + 22, 2f, new Color(255, 255, 255, 18)); Dot(px + 191, py + 10, 3f, new Color(255, 255, 255, 20));
        Dot(px + 205, py + 19, 1f, new Color(255, 255, 255, 30));
        Raylib.DrawRectangleGradientH(px + 4, py + 29, pw - 8, 2, A(Green), A(new Color(40, 190, 95, 0)));
        // spot: disco rojo con aro blanco, gafas oscuras con brillo y sonrisa
        int cx = px + 19, cy = py + 16;
        Dot(cx + 1, cy + 2, 11f, new Color(0, 0, 0, 90));
        Dot(cx, cy, 11f, TextOn);
        Dot(cx, cy, 10f, Accent); Dot(cx - 2, cy - 3, 6f, new Color(244, 72, 84, 110));
        RR(cx - 9, cy - 4, 8, 5, 2, Color.Black); RR(cx + 1, cy - 4, 8, 5, 2, Color.Black);
        Rect(cx - 1, cy - 4, 2, 1, Color.Black);
        Rect(cx - 7, cy - 3, 2, 1, TextOn); Rect(cx + 3, cy - 3, 2, 1, TextOn);
        Rect(cx - 4, cy + 4, 8, 1, TextOn); Rect(cx - 5, cy + 3, 1, 1, TextOn); Rect(cx + 4, cy + 3, 1, 1, TextOn);
        bool ttf = Ttf(TitleSize, out _);
        Txt(f, px + 36, py + 9, ttf ? "COOL SPOT" : "cool spot", TextOn, TitleSize);
        string tg = Ttf(TS, out _) ? tag.ToUpperInvariant() : tag;
        int tw = (int)Math.Ceiling(W(tg)) + 12;
        RR(px + pw - 12 - tw, py + 10, tw, 11, 5, Green);
        Txt(f, px + pw - 12 - tw + 6, py + 11, tg, TextDark);
    }

    // Chips de teclado/mando: [TECLA] descripcion (tecla 3D; en modo mando, pildora verde); se detiene cuando no cabe mas. d vacio = chip de aviso (acento).
    void Hints(MenuFont f, int x, int y, int maxX, bool pad, params (string K, string D)[] items)
    {
        bool ttf = Ttf(TS, out _);
        foreach (var (k0, d) in items)
        {
            string k = ttf ? k0.ToUpperInvariant() : k0;
            int kw = (int)Math.Ceiling(W(k)) + 8, dw = d.Length > 0 ? (int)Math.Ceiling(W(d)) : 0;
            int iw = kw + (dw > 0 ? 5 + dw : 0), rad = pad ? 4 : 3;
            if (x + iw > maxX) break;
            if (d.Length == 0) RR(x, y - 1, kw, 9, 4, Accent);
            else
            {
                RR(x, y, kw, 9, rad, KeyShadow);
                RR(x, y - 1, kw, 9, rad, pad ? GreenDark : KeyCap);
                RRLine(x, y - 1, kw, 9, rad, pad ? Green : PanelLine);
            }
            Txt(f, x + 4, y - 1, k, TextOn);
            if (dw > 0) Txt(f, x + kw + 5, y - 1, d, TextDim);
            x += iw + 9;
        }
    }
    // Pie: franja oscura con dos lineas de chips (movimiento/cambio y pestanas/cierre).
    void Footer(MenuFont f, int px, int py, int pw, int ph, bool filters)
    {
        RR(px + 4, py + ph - 27, pw - 8, 23, 6, new Color(0, 0, 0, 70));
        int hx = px + 12, hm = px + pw - 10, y1 = py + ph - 23, y2 = py + ph - 12;
        bool pad = cc.JoystickActive;
        string press = cc.UseJoystick ? "press a button" : "press a key";
        if (filters)
        {
            Hints(f, hx, y1, hm, false, ("up/down", "move"), ("left/right", "change"));
            Hints(f, hx, y2, hm, false, ("esc", "back"));
            const string note = "one filter per group";
            Txt(f, hm - W(note), y2 - 1, note, TextDim);
            return;
        }
        if (Capturing) Hints(f, hx, y1, hm, false, (press, ""));
        else if (Row < 0) Hints(f, hx, y1, hm, false, ("left/right", "tabs"), ("down", "options"));
        else if (IsBindingRow) Hints(f, hx, y1, hm, false, ("up/down", "move"), ("enter", "change key"));
        else if (IsActionRow) Hints(f, hx, y1, hm, false, ("up/down", "move"), ("enter", "select"));
        else Hints(f, hx, y1, hm, false, ("up/down", "move"), ("left/right", "change"));
        if (Capturing) Hints(f, hx, y2, hm, false, ("esc", "cancel"));
        else if (pad) Hints(f, hx, y2, hm, true, ("lb/rb", "tabs"), ("start", "close"));
        else Hints(f, hx, y2, hm, false, ("pgup/pgdn", "tabs"), ("tab/esc", "close"));
    }

    public void Draw(MenuFont f, (int X, int Y, int W, int H) c, double now, float scale = 3f, float scaleY = 0f)
    {
        _sx = scale; _sy = scaleY > 0 ? scaleY : scale; _scale = Math.Min(_sx, _sy); q.Clear();
        // entrada: fade + deslizamiento de 150 ms (tiempo real); se reinicia al entrar/salir del submenu Filters
        if (_t0 < 0 || InFilters != _lastFilters) { _t0 = now; _lastNow = now; _lastFilters = InFilters; }
        _dt = (float)Math.Clamp(now - _lastNow, 0.0, 0.1); _lastNow = now;
        float tt = NoAnim ? 1f : (float)Math.Clamp((now - _t0) / EnterSecs, 0.0, 1.0), e = 1f - (1f - tt) * (1f - tt) * (1f - tt);
        _fade = e; _dy = (int)Math.Round((1f - e) * 12f);
        float pulse = 0.5f + 0.5f * (float)Math.Sin(now * 5.0);
        const int PW = 296, PH = 192;
        int px = c.X + (c.W - PW) / 2, py = c.Y + (c.H - PH) / 2 + _dy;
        Raylib.DrawRectangleGradientV(c.X, c.Y, c.W, c.H, A(ScrimTop), A(ScrimBot));
        Frame(f, px, py, PW, PH, InFilters ? "filters" : "options");
        if (InFilters) { DrawFilters(f, px, py, PW, PH, now, pulse); return; }
        const int TabY = 33, TabH = 15, TabGap = 3, RowY0 = 51, RH = 15, CH = 13;
        int cx0 = px + 8, cw = PW - 16, cr = cx0 + cw - 5;                  // cr = borde derecho de los controles
        // pestanas-tarjeta con icono; la activa se ilumina (rojo + halo si tiene el foco) y lleva filete verde
        int tw = (cw - 3 * TabGap) / 4, tx0 = cx0 + (cw - (4 * tw + 3 * TabGap)) / 2;
        string[][] tabIcons = { BmSpot, BmMonitor, BmSpeaker, BmPad };
        for (int t = 0; t < TabNames.Length; t++)
        {
            int x = tx0 + t * (tw + TabGap), y = py + TabY;
            bool sel = t == TabIndex, focus = sel && Row < 0;
            if (focus)
            {
                RRLine(x - 1, y - 1, tw + 2, TabH + 2, 5, new Color(214, 32, 48, (int)(70 + 90 * pulse)));
                RRLine(x - 2, y - 2, tw + 4, TabH + 4, 6, new Color(214, 32, 48, (int)(25 + 35 * pulse)));
            }
            if (sel)
            {
                RR(x, y, tw, TabH, 4, focus ? Accent : CardSel);
                if (focus) RR(x + 1, y + 1, tw - 2, 6, 3, new Color(255, 255, 255, 36));
                RRLine(x, y, tw, TabH, 4, focus ? AccentHi : Accent);
                RR(x + tw / 2 - 10, y + TabH - 3, 20, 2, 1, Green);
            }
            else { RR(x, y, tw, TabH, 4, CardBg); RRLine(x, y, tw, TabH, 4, CardLine); }
            float ix = x + (tw - (12 + W(TabNames[t]))) / 2f;
            Glyph(tabIcons[t], (int)Math.Round(ix), y + 3, sel ? TextOn : TextDim);
            Txt(f, ix + 12, y + 2, TabNames[t], sel ? TextOn : TextOff);
        }
        // filas-tarjeta: insignia del tipo a la izquierda, control a la derecha
        int n = RowCount;
        for (int r = 0; r < n; r++)
        {
            int rt = py + RowY0 + r * RH, cy = rt + 6;
            bool sel = r == Row;
            bool action = TabIndex == TabGame && r >= 1, binding = TabIndex == TabController && r >= 1, open = TabIndex == TabGraphics && r == GraphicsFiltersRow;
            bool toggle = TabIndex == TabGraphics && (r == 1 || r == 3), danger = TabIndex == TabGame && r == 2, bar = TabIndex == TabSound;
            Card(cx0, rt, cw, CH, sel, danger, Capturing && sel, pulse);
            Badge(cx0 + 3, cy, RowIcon(r), sel);
            string lab = RowLabel(r), v = Show(RowValue(r));
            int lx = cx0 + 16;
            Txt(f, lx, cy - 4, lab, sel ? TextOn : TextOff);
            float avail = cr - (lx + W(lab)) - 10;
            if (toggle) Switch(f, TabIndex * 100 + r, cr, cy, v == "on", sel);
            else if (action)
            {
                Dot(cr - 5, cy, 5f, danger ? (sel ? AccentHi : Accent) : (sel ? new Color(60, 130, 190, 255) : new Color(36, 84, 130, 255)));
                Chev(cr - 7, cy, true, TextOn);
            }
            else if (open)
            {
                int ox = cr - 32;
                RR(ox, cy - 4, 32, 9, 4, CapBg);
                RRLine(ox, cy - 4, 32, 9, 4, sel ? Accent : PanelLine);
                for (int d = 0; d < 3; d++) Rect(ox + 6 + d * 4, cy, 2, 2, sel ? TextOn : TextDim);
                Chev(ox + 22, cy, true, sel ? TextOn : TextDim);
            }
            else if (binding)
            {
                v = Fit(v, avail - 10);
                int kw = (int)Math.Ceiling(W(v)) + 10, kx = cr - kw;
                bool cap = Capturing && sel;
                Color face = cap ? Mix(Accent, AccentHi, pulse) : (sel ? new Color(46, 64, 118, 255) : KeyCap);
                RR(kx, cy - 4, kw, 10, 3, KeyShadow);
                RR(kx, cy - 5, kw, 9, 3, face);
                RRLine(kx, cy - 5, kw, 9, 3, cap ? TextOn : (sel ? AccentHi : PanelLine));
                Txt(f, kx + 5, cy - 5, v, cap && ((int)(now * 4) & 1) == 0 ? TextOff : TextOn);
            }
            else if (bar)
            {
                int cl = Capsule(f, cr, cy, v, avail, sel, now), bx = cl - 7 - 79, lit = (int)Math.Round(gc.SoundVolume / 5.0);
                for (int i = 0; i < 20; i++)
                {
                    int sh = 3 + i * 5 / 19;
                    Color sc = i < lit ? Mix(Green, LimeEnd, i / 19f) : SegOff;
                    if (sel && i == lit - 1) sc = Mix(sc, TextOn, 0.35f);
                    Rect(bx + i * 4, cy + 5 - sh, 3, sh, sc);
                }
            }
            else Capsule(f, cr, cy, v, avail, sel, now);
        }
        // notas
        int ny = py + RowY0 + n * RH + 1;
        string? note = TabIndex == TabGame ? "applies to a new game"
            : TabIndex == TabController && cc.UseJoystick ? "d-pad / stick: left, right"
            : TabIndex == TabController && Pads().Count == 0 ? "no joystick detected" : null;
        if (note != null) { Dot(cx0 + 7, ny + 4, 2f, Cyan); Txt(f, cx0 + 14, ny, note, TextDim); }
        Footer(f, px, py, PW, PH, false);
    }

    // Submenu Filters: mismo marco; tres grupos (scaling / pixel art / effects) con cabecera y filas-tarjeta con indicador y interruptor deslizante.
    void DrawFilters(MenuFont f, int px, int py, int pw, int ph, double now, float pulse)
    {
        const int CH = 12, RP = 14, GH = 10;
        int cx0 = px + 8, cw = pw - 16, cr = cx0 + cw - 5, yy = py + 33;
        bool ttf = Ttf(TS, out _);
        for (int r = 0; r < FilterNames.Length; r++)
        {
            if (r == 0 || FilterGroupOf(r) != FilterGroupOf(r - 1))
            {
                string g = FilterGroups[FilterGroupOf(r)];
                if (ttf) g = g.ToUpperInvariant();
                int gw = (int)Math.Ceiling(W(g)), lx = px + 21 + gw + 6;
                Dot(px + 15, yy + 5, 2f, Green);
                Txt(f, px + 21, yy + 1, g, Green);
                Raylib.DrawRectangleGradientH(lx, yy + 5, pw - 12 - (lx - px), 1, A(new Color(40, 190, 95, 150)), A(new Color(40, 190, 95, 0)));
                yy += GH;
            }
            int rt = yy, cy = rt + 6;
            bool sel = r == FRow, on = FilterOn(r);
            Card(cx0, rt, cw, CH, sel, false, false, pulse);
            if (on) Dot(cx0 + 9, cy, 5f, new Color(40, 190, 95, 45));
            Dot(cx0 + 9, cy, 3f, on ? Green : SwOff);
            Txt(f, cx0 + 18, cy - 4, FilterNames[r], sel ? TextOn : TextOff);
            Switch(f, 1000 + r, cr, cy, on, sel);
            yy += RP;
        }
        Footer(f, px, py, pw, ph, true);
    }

    // ---- prueba sintetica (sin ventana): navegacion, aplicacion inmediata y guardado ----
    public static int SelfTest(string dir)
    {
        int fails = 0;
        void Chk(string n, bool ok) { Console.WriteLine((ok ? "OK   " : "FAIL ") + n); if (!ok) fails++; }
        Directory.CreateDirectory(dir);
        string cfgPath = Path.Combine(dir, "Config_overlay.cfg"), ctlPath = Path.Combine(dir, "Controller_overlay.cfg");
        File.Delete(cfgPath); File.Delete(ctlPath);
        File.WriteAllText(cfgPath, "MaxFps=45" + Environment.NewLine + "StartLevel=3" + Environment.NewLine);
        var gc = GameConfig.LoadOrCreate(cfgPath); var cc = ControllerConfig.LoadOrCreate(ctlPath);
        FullscreenMode? fs = null; int ctl = 0, snd = 0;
        var ov = new OptionsOverlay(gc, cc)
        {
            Pads = () => new List<(int, PadType, string)> { (0, PadType.Sony, "Sony Joy #1"), (2, PadType.Microsoft, "Microsoft Joy #3"), (3, PadType.Compatible, "Compatible Joy #4") },
            OnFullscreen = m => fs = m, OnControllerChanged = () => ctl++, OnSound = _ => snd++,
        };
        In R() => new In { Right = true }; In L() => new In { Left = true }; In D() => new In { Down = true }; In U() => new In { Up = true }; In A() => new In { Activate = true };
        Chk("inicio: foco en pestanas, Graphics", ov.TabIndex == TabGraphics && ov.Row == -1);
        ov.Step(R()); Chk("derecha: Sound", ov.TabIndex == TabSound);
        ov.Step(R()); ov.Step(R()); ov.Step(R()); Chk("derecha x3 mas: vuelve a Graphics (circular)", ov.TabIndex == TabGraphics);
        ov.Step(L()); Chk("izquierda desde Graphics: Controller", ov.TabIndex == TabController);
        ov.Step(new In { TabNext = true }); Chk("TabNext: Graphics", ov.TabIndex == TabGraphics);
        ov.Step(D()); Chk("abajo: fila 0", ov.Row == 0);
        ov.Step(R()); Chk("Fullscreen NO -> ORIGINAL (aplicado y guardado)", gc.Fullscreen == FullscreenMode.Original && fs == FullscreenMode.Original && File.ReadAllText(cfgPath).Contains("Fullscreen=ORIGINAL"));
        ov.Step(R()); Chk("-> WIDESCREEN", gc.Fullscreen == FullscreenMode.Widescreen && fs == FullscreenMode.Widescreen && File.ReadAllText(cfgPath).Contains("Fullscreen=WIDESCREEN"));
        ov.Step(A()); Chk("Enter cicla -> NO", gc.Fullscreen == FullscreenMode.No && File.ReadAllText(cfgPath).Contains("Fullscreen=NO"));
        ov.Step(D()); ov.Step(A()); Chk("Show FPS alterna a T", gc.ShowFps && File.ReadAllText(cfgPath).Contains("ShowFps=T"));
        int fpsApplied = 0; bool? rbApplied = null; ov.OnMaxFps = v => fpsApplied = v; ov.OnRemoveBorders = v => rbApplied = v;
        ov.Step(D()); ov.Step(R());
        Chk("Max FPS 45 -> 60 (siguiente preset, aplicado y guardado)", gc.MaxFps == 60 && fpsApplied == 60 && File.ReadAllText(cfgPath).Contains("MaxFps=60") && ov.RowLabel(2) == "max fps" && ov.RowValue(2) == "60");
        ov.Step(L()); ov.Step(L()); Chk("Max FPS 60 -> 30 y se detiene en el piso", gc.MaxFps == 30 && fpsApplied == 30);
        ov.Step(A()); Chk("Enter cicla Max FPS (30 -> 60)", gc.MaxFps == 60);
        ov.Step(D()); ov.Step(A());
        Chk("Remove borders alterna a T (aplicado y guardado)", gc.RemoveBorders && rbApplied == true && File.ReadAllText(cfgPath).Contains("RemoveBorders=T") && ov.RowValue(3) == "on");
        ov.Step(A()); Chk("Remove borders vuelve a F", !gc.RemoveBorders && rbApplied == false && File.ReadAllText(cfgPath).Contains("RemoveBorders=F"));
        ov.Step(D()); Chk("fila 4 = filters", ov.Row == GraphicsFiltersRow && ov.RowLabel(4) == "filters");
        ov.Step(D()); Chk("abajo en la ultima fila se queda", ov.Row == GraphicsFiltersRow);
        ov.Step(A()); Chk("Enter abre el submenu Filters", ov.InFilters && ov.FRow == 0);
        ov.Step(R()); Chk("Bilinear on (FilterScaling=Bilinear guardado)", gc.FilterScaling == FilterScaling.Bilinear && File.ReadAllText(cfgPath).Contains("FilterScaling=Bilinear") && ov.FilterValue(0) == "on");
        ov.Step(D()); ov.Step(R());
        Chk("Sharp Bilinear on desactiva Bilinear (un filtro por grupo)", gc.FilterScaling == FilterScaling.SharpBilinear && !ov.FilterOn(0) && File.ReadAllText(cfgPath).Contains("FilterScaling=SharpBilinear"));
        ov.Step(R()); Chk("Sharp Bilinear off -> Off", gc.FilterScaling == FilterScaling.Off && File.ReadAllText(cfgPath).Contains("FilterScaling=Off"));
        ov.Step(D()); ov.Step(R()); Chk("FSR seleccionable (on)", gc.FilterScaling == FilterScaling.FSR && ov.FilterValue(2) == "on");
        ov.Step(D()); ov.Step(R()); ov.Step(D()); ov.Step(R());
        Chk("pixel art: XBR luego Scale3x (exclusivos)", gc.FilterPixelArt == FilterPixelArt.Scale3x && !ov.FilterOn(3) && File.ReadAllText(cfgPath).Contains("FilterPixelArt=Scale3x"));
        ov.Step(D()); ov.Step(R()); ov.Step(D()); ov.Step(R());
        Chk("effects: Vibrance luego Scanlines (exclusivos)", gc.FilterEffects == FilterEffects.Scanlines && !ov.FilterOn(5) && File.ReadAllText(cfgPath).Contains("FilterEffects=Scanlines"));
        ov.Step(D()); Chk("abajo en la ultima fila del submenu se queda", ov.FRow == 6);
        ov.Step(new In { Close = true }); Chk("Esc vuelve a Graphics sin cerrar el overlay", !ov.InFilters && !ov.Closed && ov.Row == GraphicsFiltersRow);
        gc.FilterScaling = FilterScaling.Off; gc.FilterPixelArt = FilterPixelArt.Off; gc.FilterEffects = FilterEffects.Off; gc.SaveOverlayKeys();
        Chk("Config.cfg releido conserva filtros", GameConfig.LoadOrCreate(cfgPath).FilterScaling == FilterScaling.Off && File.ReadAllText(cfgPath).Contains("FilterEffects=Off"));
        for (int i = 0; i < 5; i++) ov.Step(U());
        Chk("arriba x5: foco en pestanas", ov.Row == -1);
        ov.Step(R()); ov.Step(D()); Chk("Sound fila 0", ov.TabIndex == TabSound && ov.Row == 0);
        ov.Step(R()); Chk("volumen 80 -> 85 (SoundBank.Volume inmediato)", gc.SoundVolume == 85 && SoundBank.Volume == 85 && snd == 1);
        for (int i = 0; i < 10; i++) ov.Step(R());
        Chk("volumen tope 100", gc.SoundVolume == 100 && SoundBank.Volume == 100 && File.ReadAllText(cfgPath).Contains("SoundVolume=100"));
        for (int i = 0; i < 30; i++) ov.Step(L());
        Chk("volumen piso 0", gc.SoundVolume == 0 && SoundBank.Volume == 0);
        ov.Step(U()); ov.Step(R()); ov.Step(D());
        Chk("Game fila 0", ov.TabIndex == TabGame && ov.Row == 0);
        for (int i = 0; i < 9; i++) ov.Step(R());
        Chk("vidas tope 6 (no mayor)", gc.LivesAtStart == 6 && File.ReadAllText(cfgPath).Contains("LivesAtStart=6"));
        for (int i = 0; i < 9; i++) ov.Step(L());
        Chk("vidas piso 1", gc.LivesAtStart == 1);
        Chk("otras claves intactas (MaxFps=60 elegido, StartLevel=3)", File.ReadAllText(cfgPath).Contains("MaxFps=60") && File.ReadAllText(cfgPath).Contains("StartLevel=3"));
        // Game: filas de accion (back to main menu / exit game) en una instancia aparte
        var ovA = new OptionsOverlay(gc, cc) { TabIndex = TabGame, Row = 0 };
        Chk("Game: 3 filas (lives, back to main menu, exit game)", ovA.RowCount == 3 && ovA.RowLabel(1) == "back to main menu" && ovA.RowLabel(2) == "exit game");
        ovA.Step(D()); ovA.Step(R()); ovA.Step(L()); Chk("accion: izquierda/derecha no hacen nada", !ovA.Closed && ovA.Action == OverlayAction.None && ovA.Row == 1);
        ovA.Step(A()); Chk("Enter en back to main menu: cierra con BackToMenu", ovA.Closed && ovA.Action == OverlayAction.BackToMenu);
        var ovB = new OptionsOverlay(gc, cc) { TabIndex = TabGame, Row = 1 };
        ovB.Step(D()); ovB.Step(D()); ovB.Step(A()); Chk("Enter en exit game: cierra con ExitGame", ovB.Closed && ovB.Action == OverlayAction.ExitGame && ovB.Row == 2);
        // Controller
        ov.Step(U()); ov.Step(R()); ov.Step(D());
        Chk("Controller fila 0 = device, teclado: 7 filas", ov.TabIndex == TabController && ov.Row == 0 && ov.RowCount == 7 && ov.RowValue(0) == "keyboard");
        ov.Step(R()); Chk("device -> Sony Joy #1 (joystick, 3 filas)", cc.UseJoystick && cc.JoystickIndex == 0 && ov.RowValue(0) == "Sony Joy #1" && ov.RowCount == 3 && ctl == 1);
        ov.Step(R()); Chk("device -> Microsoft Joy #3 (indice raylib 2)", cc.JoystickIndex == 2 && ov.RowValue(0) == "Microsoft Joy #3");
        ov.Step(R()); Chk("device -> Compatible Joy #4", cc.JoystickIndex == 3 && ov.RowValue(0) == "Compatible Joy #4");
        ov.Step(R()); Chk("device -> vuelve a keyboard", !cc.UseJoystick && ov.RowValue(0) == "keyboard");
        ov.Step(L()); Chk("izquierda desde keyboard -> ultimo mando", cc.UseJoystick && cc.JoystickIndex == 3);
        ov.Step(L()); ov.Step(L()); ov.Step(L()); Chk("izquierda x3 -> keyboard", !cc.UseJoystick);
        // teclado: redefinir Fire (fila 5) con X; Jump (fila 6) con X intercambia
        for (int i = 0; i < 5; i++) ov.Step(D());
        Chk("fila 5 = fire", ov.RowLabel(5) == "fire" && ov.RowValue(5) == "left control");
        ov.Step(A()); Chk("Enter inicia captura", ov.Capturing);
        ov.Step(new In { Key = KeyboardKey.P }); Chk("P rechazada (pausa)", ov.Capturing);
        ov.Step(new In { Key = KeyboardKey.Tab, Close = true }); Chk("Tab/Esc cancelan sin cerrar el overlay", !ov.Capturing && !ov.Closed && cc.Keys[4] == KeyboardKey.LeftControl);
        ov.Step(A()); ov.Step(new In { Key = KeyboardKey.X });
        Chk("Fire = X", !ov.Capturing && cc.Keys[4] == KeyboardKey.X && File.ReadAllText(ctlPath).Contains("Fire=X"));
        ov.Step(D()); ov.Step(A()); ov.Step(new In { Key = KeyboardKey.X });
        Chk("Jump = X intercambia (Fire pasa a la tecla anterior de Jump)", cc.Keys[5] == KeyboardKey.X && cc.Keys[4] == KeyboardKey.LeftAlt);
        // izquierda tambien
        ov.Step(U()); ov.Step(U()); ov.Step(U()); ov.Step(U()); ov.Step(U());   // fila 6 -> 1 (left)
        ov.Step(A()); ov.Step(new In { Key = KeyboardKey.A });
        Chk("Left = A", cc.Keys[0] == KeyboardKey.A && ov.RowLabel(1) == "left");
        // mando: botones
        ov.Step(U()); ov.Step(R());   // device -> Sony
        ov.Step(D()); Chk("joystick: fila 1 = fire, fila 2 = jump", ov.RowLabel(1) == "fire" && ov.RowLabel(2) == "jump" && ov.RowValue(1) == "square");
        ov.Step(A()); ov.Step(new In { Pad = GamepadButton.RightTrigger1, PadAnyDown = true });
        Chk("captura de mando espera a soltar", ov.Capturing);
        ov.Step(new In { PadAnyDown = false }); ov.Step(new In { Pad = GamepadButton.LeftFaceUp }); Chk("cruz direccional rechazada", ov.Capturing);
        ov.Step(new In { Pad = GamepadButton.RightTrigger1 });
        Chk("Fire = boton 10 (RightTrigger1)", !ov.Capturing && cc.PadFire == GamepadButton.RightTrigger1 && File.ReadAllText(ctlPath).Contains("PadFire=RightTrigger1"));
        ov.Step(D()); ov.Step(A()); ov.Step(new In { PadAnyDown = false }); ov.Step(new In { Pad = GamepadButton.RightTrigger1 });
        Chk("Jump = mismo boton: intercambia", cc.PadJump == GamepadButton.RightTrigger1 && cc.PadFire == GamepadButton.RightFaceDown);
        ov.Step(new In { Close = true }); Chk("Tab/Esc cierran", ov.Closed);
        var back = ControllerConfig.LoadOrCreate(ctlPath);
        Chk("Controller.cfg releido", back.Keys[0] == KeyboardKey.A && back.Keys[5] == KeyboardKey.X && back.PadJump == GamepadButton.RightTrigger1);
        SoundBank.Volume = 80;
        Console.WriteLine(fails == 0 ? "OVERLAY PASS" : "OVERLAY FAIL " + fails);
        return fails;
    }
}
