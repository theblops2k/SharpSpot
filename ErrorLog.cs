namespace CoolSpotPort;

/// <summary>Log de errores junto al exe (CoolSpotPort_error.log). Solo se escribe ante excepciones o salidas forzadas.</summary>
public static class ErrorLog
{
    static readonly string PathLog = System.IO.Path.Combine(AppContext.BaseDirectory, "CoolSpotPort_error.log");
    static readonly object Lock = new();
    static bool cleanExit;

    public static void Install()
    {
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Write("Excepcion no controlada" + (e.IsTerminating ? " (fatal)" : ""), e.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, e) => Write("Excepcion de tarea no observada", e.Exception);
        AppDomain.CurrentDomain.ProcessExit += (_, _) =>
        {
            int code = Environment.ExitCode;
            if (!cleanExit && code != 0) Write($"Salida forzada con codigo {code}", null);
        };
    }

    /// <summary>Marca que la salida actual es normal (fin de Main sin error).</summary>
    public static void MarkCleanExit() => cleanExit = true;

    public static void Write(string what, Exception? ex)
    {
        try
        {
            lock (Lock)
            {
                var sb = new System.Text.StringBuilder();
                sb.AppendLine($"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] {what}");
                sb.AppendLine($"  args: {string.Join(' ', Environment.GetCommandLineArgs().Skip(1))}");
                sb.AppendLine($"  OS: {Environment.OSVersion}  runtime: {Environment.Version}  64bit: {Environment.Is64BitProcess}");
                if (ex != null) sb.AppendLine(ex.ToString());
                sb.AppendLine();
                File.AppendAllText(PathLog, sb.ToString());
            }
        }
        catch { }   // el log nunca debe provocar otro fallo
    }
}
