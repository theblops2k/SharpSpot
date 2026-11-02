// Paso logico fijo (3/70 s, 70 Hz PIT / CX=3 ticks; observed). Un paso como maximo por fotograma y el resto se conserva (modulo),
// igual que el bucle original: si un fotograma tarda mas, no se recupera (sin compensacion).
public sealed class FixedStepper
{
    public const double TickStep = 3.0 / 70.0;
    public double Accumulator;
    public long Steps;
    public bool Advance(double dt)
    {
        Accumulator += dt;
        if (Accumulator < TickStep) return false;
        Accumulator %= TickStep;
        Steps++;
        return true;
    }
    public double Alpha => Accumulator / TickStep;

    // Prueba sintetica: pasos por segundo simulado con dt fijo.
    public static int SelfTest()
    {
        int bad = 0;
        foreach (int fps in new[] { 60, 120, 30 })
        {
            var s = new FixedStepper();
            int frames = fps * 60;                       // 60 s simulados
            for (int i = 0; i < frames; i++) s.Advance(1.0 / fps);
            double sps = s.Steps / 60.0, exp = 70.0 / 3.0;
            bool ok = System.Math.Abs(sps - exp) <= 0.1;
            if (!ok) bad++;
            System.Console.WriteLine($"timing {fps} fps: {sps:F3} pasos/s (esperado {exp:F3} +-0.1) {(ok ? "OK" : "FALLO")}");
        }
        return bad;
    }
}
