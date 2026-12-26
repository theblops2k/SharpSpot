using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;
using Raylib_cs;
namespace CoolSpotPort;

// Pantalla de arranque cuando Files (junto al exe) no contiene el juego original: pide la carpeta del juego (selector del sistema, Windows),
// copia TODOS sus archivos a Files con progreso y devuelve true para arrancar el juego normal.
// Dibujo directo a la resolucion de la ventana (sin lienzo virtual ni imagenes): fondo celeste liso, tarjeta central, botones redondeados, tipografia
// Consolas (respaldo: fuente por defecto de raylib). Diseno en unidades 640x400 escaladas a la ventana; todo texto se ajusta al ancho/alto disponible.
public static class Launcher
{
    const float DW = 640f, DH = 400f;   // espacio de diseno (unidades)
    static readonly Color Sky = new(135, 206, 235, 255), CardBg = new(250, 253, 255, 255), Ink = new(22, 50, 84, 255), Muted = new(86, 112, 140, 255),
        Red = new(226, 52, 52, 255), RedHot = new(242, 84, 74, 255), RedDown = new(184, 34, 40, 255), Navy = new(18, 52, 92, 255),
        Soft = new(222, 238, 249, 255), SoftHot = new(200, 226, 244, 255), Off = new(205, 214, 224, 255), OffInk = new(150, 163, 178, 255),
        Track = new(214, 232, 244, 255), Blue = new(38, 130, 200, 255), BlueLite = new(112, 190, 235, 255), Green = new(46, 170, 98, 255), Amber = new(232, 150, 20, 255);

    enum St { Idle, Picking, Copying, Done }

    // ---- Logica sin ventana (probada por --test-launcher) ----

    // ---- Logica sin ventana (probada por --test-launcher) ----

    // Archivos a copiar (recursivo), con zx.bum al final: una copia interrumpida nunca deja una carpeta que parezca valida.
    public static List<string> ListSource(string src, string dest)
    {
        string d = Path.GetFullPath(dest).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var l = Directory.EnumerateFiles(src, "*", SearchOption.AllDirectories)
            .Where(f => !Path.GetFullPath(f).StartsWith(d, StringComparison.OrdinalIgnoreCase)).OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToList();
        int z = l.FindIndex(f => string.Equals(Path.GetFileName(f), "zx.bum", StringComparison.OrdinalIgnoreCase) && Path.GetDirectoryName(f) == src.TrimEnd(Path.DirectorySeparatorChar));
        if (z >= 0) { string f = l[z]; l.RemoveAt(z); l.Add(f); }
        return l;
    }

    // Copia todos los archivos de src a dest (crea dest). onFile(copiados, total, nombre) tras cada archivo. Devuelve el numero copiado.
    public static int CopyAll(string src, string dest, Action<int, int, string>? onFile = null, Func<bool>? cancel = null)
    {
        Directory.CreateDirectory(dest);
        var files = ListSource(src, dest); int n = 0;
        onFile?.Invoke(0, files.Count, "");
        foreach (string f in files)
        {
            if (cancel?.Invoke() == true) break;
            string rel = Path.GetRelativePath(src, f), to = Path.Combine(dest, rel);
            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            File.Copy(f, to, true);
            onFile?.Invoke(++n, files.Count, rel);
        }
        return n;
    }

    public static int SelfTest(string originalDir, string tmpDir)
    {
        int bad = 0;
        void Chk(string n, bool ok) { if (!ok) bad++; Console.WriteLine($"{(ok ? "ok  " : "FAIL")} {n}"); }
        string empty = Path.Combine(tmpDir, "launcher_empty"), dest = Path.Combine(tmpDir, "launcher_files");
        Directory.CreateDirectory(empty); if (Directory.Exists(dest)) Directory.Delete(dest, true);
        Chk("Original es valido", GameFiles.IsValid(originalDir));
        Chk("carpeta vacia no es valida: " + GameFiles.Check(empty), !GameFiles.IsValid(empty));
        Chk("carpeta inexistente no es valida", !GameFiles.IsValid(Path.Combine(tmpDir, "no_existe_xyz")));
        Chk("Files inexistente no es valida (TryResolve sin dev)", !GameFiles.IsValid(dest));
        var order = ListSource(originalDir, dest);
        Chk($"zx.bum es el ultimo de {order.Count}", order.Count > 0 && Path.GetFileName(order[^1]).Equals("zx.bum", StringComparison.OrdinalIgnoreCase));
        int last = -1, total = 0;
        int n = CopyAll(originalDir, dest, (c, t, _) => { last = c; total = t; });
        int expect = Directory.EnumerateFiles(originalDir, "*", SearchOption.AllDirectories).Count();
        Chk($"copiados {n} = {expect} (progreso {last}/{total})", n == expect && last == n && total == n);
        Chk("destino valido tras copiar", GameFiles.IsValid(dest));
        string bt = Path.Combine(dest, "bottle.xun"), zxp = Path.Combine(dest, "zx.bum"); byte[] btB = File.ReadAllBytes(bt), zxB = File.ReadAllBytes(zxp);
        try
        {
            File.WriteAllBytes(bt, File.ReadAllBytes(Path.Combine(originalDir, "ukbot.xun")));   // variante UK
            string m1 = GameFiles.Check(dest); Chk("variante UK (bottle.xun) rechazada: " + m1, m1.Contains("V1 USA"));
            File.WriteAllBytes(bt, btB); File.WriteAllBytes(zxp, zxB.Concat(new byte[100]).ToArray());   // otro zx.bum
            string m2 = GameFiles.Check(dest); Chk("otro zx.bum rechazado: " + m2, m2.Contains("V1 USA") && m2.Contains((zxB.Length + 100).ToString()));
        }
        finally { File.WriteAllBytes(bt, btB); File.WriteAllBytes(zxp, zxB); }
        Chk("restaurado: valido otra vez", GameFiles.IsValid(dest));
        Chk("zx.bum identico", File.ReadAllBytes(Path.Combine(dest, "zx.bum")).AsSpan().SequenceEqual(File.ReadAllBytes(Path.Combine(originalDir, "zx.bum"))));
        // copia cancelada antes de zx.bum: no debe parecer valida
        string d2 = Path.Combine(tmpDir, "launcher_files2"); if (Directory.Exists(d2)) Directory.Delete(d2, true);
        int c2 = 0; CopyAll(originalDir, d2, (c, _, _) => c2 = c, () => c2 >= 10);
        Chk($"copia cancelada ({c2} archivos) no es valida", !GameFiles.IsValid(d2));
        // origen que contiene el destino: no se copia a si mismo
        string d3 = Path.Combine(originalDir, "__launcher_selftest"); Directory.CreateDirectory(d3); File.WriteAllText(Path.Combine(d3, "x.txt"), "x");
        var l3 = ListSource(originalDir, d3); Directory.Delete(d3, true);
        Chk("excluye el subdirectorio destino", !l3.Any(f => f.Contains("__launcher_selftest")));
        Console.WriteLine(bad == 0 ? "TEST OK" : $"TEST FALLO ({bad})");
        return bad == 0 ? 0 : 1;
    }

    // ---- Selector de carpeta (Windows: SHBrowseForFolder en un hilo STA; el bucle de la ventana sigue bombeando mensajes) ----
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct BROWSEINFO { public IntPtr hwndOwner, pidlRoot, pszDisplayName; public string lpszTitle; public uint ulFlags; public IntPtr lpfn, lParam; public int iImage; }
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SHBrowseForFolderW(ref BROWSEINFO bi);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern bool SHGetPathFromIDListW(IntPtr pidl, StringBuilder path);
    [DllImport("ole32.dll")] static extern void CoTaskMemFree(IntPtr p);

    static string? PickFolderWin(IntPtr owner)
    {
        IntPtr name = Marshal.AllocHGlobal(1040);
        try
        {
            var bi = new BROWSEINFO { hwndOwner = owner, pszDisplayName = name, lpszTitle = "Selecciona la carpeta del juego original de Cool Spot (la que contiene zx.bum)", ulFlags = 0x1 | 0x10 | 0x40 };   // solo carpetas | cuadro de edicion | estilo nuevo
            IntPtr pidl = SHBrowseForFolderW(ref bi);
            if (pidl == IntPtr.Zero) return null;
            var sb = new StringBuilder(520);
            bool ok = SHGetPathFromIDListW(pidl, sb);
            CoTaskMemFree(pidl);
            return ok ? sb.ToString() : null;
        }
        finally { Marshal.FreeHGlobal(name); }
    }

    // ---- Texto: Consolas con respaldo; todo se mide en pixeles reales y se ajusta al espacio disponible ----
    static Font _f; static bool _custom;
    static float Sp(float px) => _custom ? 0f : px / 10f;
    static float Mw(string s, float px) => Raylib.MeasureTextEx(_f, s, px, Sp(px)).X;
    static void Txt(string s, float x, float y, float px, Color c) => Raylib.DrawTextEx(_f, s, new Vector2(MathF.Round(x), MathF.Round(y)), px, Sp(px), c);
    static void TxtC(string s, float cx, float y, float px, Color c) => Txt(s, cx - Mw(s, px) / 2, y, px, c);
    // Reduce px hasta que s quepa en maxW.
    static float FitPx(string s, float maxW, float px) { float w = Mw(s, px); return w <= maxW ? px : MathF.Floor(px * maxW / w * 0.98f); }
    // Texto de una linea centrado, ajustado a maxW.
    static void TxtFit(string s, float cx, float y, float maxW, float px, Color c) => TxtC(s, cx, y, FitPx(s, maxW, px), c);
    // Acorta por el medio ("ab...yz") hasta que quepa.
    static string Mid(string s, float maxW, float px)
    {
        if (Mw(s, px) <= maxW) return s;
        int keep = s.Length;
        while (keep > 2) { keep--; int a = keep / 2, b = keep - a; string t = s[..a] + "..." + s[^b..]; if (Mw(t, px) <= maxW) return t; }
        return "...";
    }
    // Ajuste de linea voraz por ancho en pixeles (rompe palabras mas largas que la linea).
    static List<string> WrapPx(string s, float px, float maxW)
    {
        var lines = new List<string>();
        foreach (string para in s.Split('\n'))
        {
            string cur = "";
            foreach (string w0 in para.Split(' '))
            {
                string w = w0;
                while (Mw(w, px) > maxW && w.Length > 1)   // palabra mas ancha que la linea: partirla
                {
                    int k = w.Length - 1; while (k > 1 && Mw(w[..k], px) > maxW) k--;
                    if (cur.Length > 0) { lines.Add(cur); cur = ""; }
                    lines.Add(w[..k]); w = w[k..];
                }
                string t = cur.Length == 0 ? w : cur + " " + w;
                if (cur.Length > 0 && Mw(t, px) > maxW) { lines.Add(cur); cur = w; } else cur = t;
            }
            lines.Add(cur);
        }
        return lines;
    }
    // Parrafo centrado que cabe en (maxW x maxH): reduce px hasta que quepa (minimo minPx). Devuelve la altura usada.
    static float Para(string s, float cx, float y, float maxW, float maxH, float px, float minPx, Color c)
    {
        List<string> l = WrapPx(s, px, maxW);
        while (px > minPx && l.Count * px * 1.3f > maxH) { px -= 0.5f; l = WrapPx(s, px, maxW); }
        int n = Math.Max(1, (int)(maxH / (px * 1.3f))); if (l.Count > n) { l = l.GetRange(0, n); l[n - 1] = Mid(l[n - 1] + "....", maxW, px); }
        float yy = y; foreach (string t in l) { TxtC(t, cx, yy, px, c); yy += px * 1.3f; }
        return yy - y;
    }

    // ---- Formas ----
    static void RRect(float x, float y, float w, float h, float r, Color c)
    {
        float k = Math.Min(w, h) / 2f; Raylib.DrawRectangleRounded(new Rectangle(x, y, w, h), k <= 0 ? 0 : Math.Min(1f, r / k), 12, c);
    }
    static void RFrame(float x, float y, float w, float h, float r, float t, Color border, Color fill) { RRect(x, y, w, h, r, border); RRect(x + t, y + t, w - 2 * t, h - 2 * t, Math.Max(0, r - t), fill); }

    // Mascota: punto rojo con borde blanco, gafas oscuras y sonrisa.
    static void Spot(float cx, float cy, float r, float u)
    {
        Raylib.DrawCircle((int)cx, (int)(cy + 3 * u), r + 3 * u, new Color(18, 52, 92, 70));
        Raylib.DrawCircle((int)cx, (int)cy, r + 3 * u, Color.White);
        Raylib.DrawCircle((int)cx, (int)cy, r, Red);
        Raylib.DrawCircle((int)(cx - r * 0.45f), (int)(cy - r * 0.5f), r * 0.14f, new Color(255, 255, 255, 150));   // brillo
        float gw = r * 0.62f, gh = r * 0.46f, gy = cy - r * 0.22f;
        RRect(cx - r * 0.72f, gy, gw, gh, gh * 0.4f, Navy); RRect(cx + r * 0.10f, gy, gw, gh, gh * 0.4f, Navy);
        Raylib.DrawRectangle((int)(cx - r * 0.10f), (int)(gy + gh * 0.15f), Math.Max(1, (int)(r * 0.2f)), Math.Max(1, (int)(gh * 0.2f)), Navy);
        Raylib.DrawCircle((int)(cx - r * 0.55f), (int)(gy + gh * 0.3f), Math.Max(1f, r * 0.06f), new Color(255, 255, 255, 200));
        Raylib.DrawCircle((int)(cx + r * 0.27f), (int)(gy + gh * 0.3f), Math.Max(1f, r * 0.06f), new Color(255, 255, 255, 200));
        Raylib.DrawRing(new Vector2(cx, cy + r * 0.02f), r * 0.50f, r * 0.50f + Math.Max(2f, r * 0.09f), 30f, 150f, 24, Navy);   // sonrisa
    }

    // Boton redondeado; true si se solto el raton sobre el (habilitado). hand se activa si el cursor esta sobre un boton activo.
    static bool Btn(Rectangle r, string label, bool enabled, bool primary, Vector2 mouse, bool click, float u, ref bool hand)
    {
        bool hot = enabled && Raylib.CheckCollisionPointRec(mouse, r), down = hot && Raylib.IsMouseButtonDown(MouseButton.Left);
        if (hot) hand = true;
        float dy = down ? 2 * u : 0, rad = r.Height / 2;
        Color fill = !enabled ? Off : primary ? (down ? RedDown : hot ? RedHot : Red) : (down ? SoftHot : hot ? SoftHot : Soft), ink = !enabled ? OffInk : primary ? Color.White : Ink;
        if (enabled && !down) RRect(r.X, r.Y + 3 * u, r.Width, r.Height, rad, new Color(18, 52, 92, primary ? 70 : 40));
        if (!primary && enabled) RFrame(r.X, r.Y + dy, r.Width, r.Height, rad, Math.Max(1.5f, 2 * u), hot ? Blue : BlueLite, fill); else RRect(r.X, r.Y + dy, r.Width, r.Height, rad, fill);
        float px = FitPx(label, r.Width - 28 * u, 19 * u);
        TxtC(label, r.X + r.Width / 2, r.Y + dy + (r.Height - px) / 2 - px * 0.04f, px, ink);
        return hot && click;
    }

    // true: Files contiene el juego (arrancar); false: salir.
    public static unsafe bool Run(string filesDir, string[]? args = null)
    {
        bool hidden = true;   // ventana oculta hasta el primer fotograma presentado (evita el parpadeo en blanco)
        Raylib.SetConfigFlags(ConfigFlags.VSyncHint | ConfigFlags.ResizableWindow | ConfigFlags.Msaa4xHint | ConfigFlags.HiddenWindow);
        Raylib.InitWindow(800, 500, "Cool Spot PC");
        Raylib.SetWindowMinSize(480, 300);
        Raylib.SetTargetFPS(60);
        string consola = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Fonts", "consola.ttf");
        _custom = false; _f = Raylib.GetFontDefault();
        if (File.Exists(consola))
        {
            int[] cps = new int[95 + 96]; for (int i = 0; i < 95; i++) cps[i] = 32 + i; for (int i = 0; i < 96; i++) cps[95 + i] = 160 + i;   // ASCII + Latin-1 (acentos, enie, signos)
            Font f = Raylib.LoadFontEx(consola, 64, cps, cps.Length);
            if (f.Texture.Id != 0) { _f = f; _custom = true; Raylib.SetTextureFilter(_f.Texture, TextureFilter.Bilinear); }
        }

        St st = St.Idle; string msg = ""; bool warn = false; string picked = "";
        Counter copied = new(), total = new(); string curFile = ""; bool cancel = false; Task<int>? job = null; string? err = null, pickErr = null;
        Task<string?>? pick = null; double doneAt = 0; bool result = false, quit = false;
        const string DefaultMsg = "Selecciona la carpeta del juego original de Cool Spot (DOS), la que contiene zx.bum. Se copiará a la carpeta Files.";

        while (!quit && !Raylib.WindowShouldClose())
        {
            // --- entrada ---
            int ww = Raylib.GetScreenWidth(), wh = Raylib.GetScreenHeight();
            float u = Math.Min(ww / DW, wh / DH), ox = (ww - DW * u) / 2, oy = (wh - DH * u) / 2;   // unidades de diseno -> pixeles
            Vector2 mouse = Raylib.GetMousePosition(); bool click = Raylib.IsMouseButtonReleased(MouseButton.Left), hand = false;

            // --- transiciones de estado ---
            if (st == St.Picking && pick!.IsCompleted)
            {
                string? p = pick.IsFaulted ? null : pick.Result; pick = null; Raylib.SetWindowFocused();
                if (p == null) { st = St.Idle; if (pickErr != null) { msg = "No se pudo abrir el selector: " + pickErr; warn = true; pickErr = null; } else { msg = ""; warn = false; } }
                else
                {
                    string chk = GameFiles.Check(p);
                    if (chk.Length > 0) { st = St.Idle; msg = "La carpeta no es válida. " + chk + " Elige la carpeta del juego original."; warn = true; }
                    else if (string.Equals(Path.GetFullPath(p).TrimEnd('\\', '/'), Path.GetFullPath(filesDir).TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase)) { copied.V = total.V = Directory.GetFiles(filesDir).Length; st = St.Done; doneAt = Raylib.GetTime(); result = true; msg = ""; }
                    else
                    {
                        picked = p; st = St.Copying; copied.V = 0; total.V = 0; curFile = ""; cancel = false; err = null; msg = ""; warn = false;
                        job = Task.Run(() => { try { return CopyAll(picked, filesDir, (c, t, f) => { copied.V = c; total.V = t; curFile = f; }, () => cancel); } catch (Exception e) { err = e.Message; return -1; } });
                    }
                }
            }
            if (st == St.Copying && job!.IsCompleted)
            {
                if (err != null) { st = St.Idle; msg = "Error al copiar: " + err; warn = true; }
                else if (!GameFiles.IsValid(filesDir)) { st = St.Idle; msg = "La copia no está completa. " + GameFiles.Check(filesDir); warn = true; }
                else { st = St.Done; doneAt = Raylib.GetTime(); result = true; }
            }
            if (st == St.Done && Raylib.GetTime() - doneAt > 1.4) quit = true;

            // --- dibujo ---
            Raylib.BeginDrawing();
            Raylib.ClearBackground(Sky);
            float X(float v) => ox + v * u;
            float Y(float v) => oy + v * u;
            float S(float v) => v * u;

            // titulo: mascota + "COOL SPOT"
            float tpx = FitPx("COOL SPOT", S(DW - 2 * 70 - 56 - 18), S(54)), tw = Mw("COOL SPOT", tpx), spotR = S(26), total0 = spotR * 2 + S(18) + tw, sx = X(DW / 2) - total0 / 2;
            Spot(sx + spotR, Y(54), spotR, u);
            float tx = sx + spotR * 2 + S(18), ty = Y(54) - tpx * 0.5f;
            Txt("COOL SPOT", tx + S(2.5f), ty + S(3), tpx, new Color(18, 52, 92, 110));
            Txt("COOL SPOT", tx, ty, tpx, Color.White);
            TxtFit("Lanzador del juego", X(DW / 2), Y(92), S(400), S(16), Navy);

            // tarjeta central
            float cx = X(DW / 2), cardX = X(60), cardY = Y(120), cardW = S(520), cardH = S(236), padX = S(30), inW = cardW - 2 * padX;
            RRect(cardX, cardY + S(6), cardW, cardH, S(22), new Color(18, 52, 92, 60));
            RRect(cardX, cardY, cardW, cardH, S(22), CardBg);
            Rectangle bBuscar = new(cx - S(208), Y(296), S(250), S(46)), bSalir = new(cx + S(58), Y(296), S(150), S(46));

            switch (st)
            {
                case St.Idle:
                case St.Picking:
                {
                    bool picking = st == St.Picking;
                    string head = picking ? "Buscando..." : "No se encontró el juego original";
                    float hpx = FitPx(head, inW - S(30), S(23)), hw = Mw(head, hpx), hx = cx - (hw + S(26)) / 2;
                    Color hc = picking ? Blue : Red;
                    if (picking)
                    {
                        Vector2 c0 = new(hx + S(10), Y(150) + hpx * 0.55f); float a0 = (float)(Raylib.GetTime() * 360.0);
                        Raylib.DrawRing(c0, S(6), S(10), 0, 360, 32, Track); Raylib.DrawRing(c0, S(6), S(10), a0, a0 + 100, 24, Blue);
                    }
                    else { float dcy = Y(150) + hpx * 0.55f; Raylib.DrawCircle((int)(hx + S(10)), (int)dcy, S(10), Red); TxtC("!", hx + S(10), dcy - S(8), S(16), Color.White); }
                    Txt(head, hx + S(26), Y(150), hpx, Ink);
                    string body = picking ? "Elige la carpeta del juego en la ventana del sistema." : msg.Length > 0 ? msg : DefaultMsg;
                    Para(body, cx, Y(196), inW, S(86), S(16), S(11), warn && !picking ? new Color(176, 98, 8, 255) : Muted);
                    bool en = !picking;
                    bool go = Btn(bBuscar, "Buscar juego original", en, true, mouse, click, u, ref hand) || (en && Raylib.IsKeyPressed(KeyboardKey.Enter));
                    if (Btn(bSalir, "Salir", en, false, mouse, click, u, ref hand)) quit = true;
                    if (go)
                    {
                        if (!OperatingSystem.IsWindows()) { msg = "Selector no disponible en este sistema. Copia el juego en: " + filesDir; warn = true; }
                        else
                        {
                            IntPtr owner = (IntPtr)Raylib.GetWindowHandle(); var tcs = new TaskCompletionSource<string?>(); pick = tcs.Task; st = St.Picking;
                            var th = new Thread(() => { try { tcs.SetResult(PickFolderWin(owner)); } catch (Exception e) { pickErr = e.Message; tcs.SetResult(null); } }); th.SetApartmentState(ApartmentState.STA); th.IsBackground = true; th.Start();
                        }
                    }
                    break;
                }
                case St.Copying:
                {
                    int c = copied.V, tt = Math.Max(total.V, 1); float f = Math.Clamp(c / (float)tt, 0f, 1f);
                    float hpx = FitPx("Copiando archivos del juego", inW, S(23));
                    TxtC("Copiando archivos del juego", cx, Y(150), hpx, Ink);
                    float bx = cardX + padX, by = Y(204), bh = S(26);
                    RRect(bx, by, inW, bh, bh / 2, Track);
                    if (f > 0) { float fw = Math.Max(bh, inW * f); RRect(bx, by, fw, bh, bh / 2, Blue); RRect(bx + S(4), by + S(3), fw - S(8), bh * 0.32f, bh * 0.16f, new Color(255, 255, 255, 70)); }
                    string stat = $"{c} / {total.V} archivos  ·  {(int)(f * 100)}%";
                    TxtFit(stat, cx, Y(244), inW, S(18), Ink);
                    float fpx = S(14); TxtC(Mid(curFile.Length > 0 ? curFile : " ", inW, fpx), cx, Y(272), fpx, Muted);
                    TxtFit("No cierres la ventana mientras se copia", cx, Y(318), inW, S(14), Amber);
                    break;
                }
                case St.Done:
                {
                    float ccy = Y(190);
                    Raylib.DrawCircle((int)cx, (int)ccy, S(34), Green);
                    float th = Math.Max(2f, S(7));
                    Raylib.DrawLineEx(new Vector2(cx - S(16), ccy + S(1)), new Vector2(cx - S(5), ccy + S(13)), th, Color.White);
                    Raylib.DrawLineEx(new Vector2(cx - S(5), ccy + S(13)), new Vector2(cx + S(17), ccy - S(12)), th, Color.White);
                    Raylib.DrawCircle((int)(cx - S(5)), (int)(ccy + S(13)), th / 2, Color.White);
                    TxtC("¡Listo!", cx, Y(238), FitPx("¡Listo!", inW, S(30)), Ink);
                    TxtFit($"Se copiaron {copied.V} archivos", cx, Y(282), inW, S(17), Muted);
                    TxtFit("Iniciando el juego...", cx, Y(308), inW, S(17), Blue);
                    break;
                }
            }
            TxtFit("Enter: buscar   ·   Esc: salir", cx, Y(372), S(520), S(13), Navy);
            Raylib.SetMouseCursor(hand ? MouseCursor.PointingHand : MouseCursor.Default);
            Raylib.EndDrawing();
            if (hidden) { hidden = false; Raylib.ClearWindowState(ConfigFlags.HiddenWindow); }
        }
        if (st == St.Copying) { cancel = true; try { job!.Wait(); } catch { } }   // ventana cerrada durante la copia: se cancela (zx.bum va el ultimo, la carpeta no queda valida)
        if (_custom) Raylib.UnloadFont(_f);
        Raylib.CloseWindow();
        return result;
    }

    sealed class Counter { volatile int _v; public int V { get => _v; set => _v = value; } }
}
