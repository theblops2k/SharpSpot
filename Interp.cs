namespace CoolSpotPort;
// Interpolacion de dibujo entre el paso logico anterior y el actual (docs/13). No altera la logica.
public static class Interp
{
    public const int MaxJump = 64;   // salto mayor (px) entre pasos = teletransporte/reaparicion: no se interpola (hypothesis)

    public static float Lerp(float prev, float cur, float alpha) => prev + (cur - prev) * alpha;

    // Posicion de dibujo de la entrada i de la cola actual. Misma indice y sprite -> pareja directa; si la cola cambio de tamano
    // se busca la entrada previa libre con el mismo sprite mas cercana (<= MaxJump). Sin pareja: posicion actual.
    public static (float X, float Y) QueuePos(QueuedSprite[] prev, QueuedSprite[] cur, int i, float alpha, bool[]? used = null)
    {
        QueuedSprite q = cur[i];
        float cx = (short)q.X, cy = (short)q.Y;
        int j = -1;
        if (q.Ent != 0)
        {   // pareja por entidad del heap (disparos, enemigos...): n-esima entrada de la misma entidad; el sprite (frame de animacion) puede cambiar
            int occ = 0;
            for (int k = 0; k < i; k++) if (cur[k].Ent == q.Ent) occ++;
            for (int k = 0; k < prev.Length; k++)
                if (prev[k].Ent == q.Ent && occ-- == 0) { j = k; break; }
        }
        else if (i < prev.Length && prev.Length == cur.Length && prev[i].Sprite == q.Sprite && prev[i].Ent == 0) j = i;
        else
        {
            int best = int.MaxValue;
            for (int k = 0; k < prev.Length; k++)
            {
                if (prev[k].Ent != 0 || prev[k].Sprite != q.Sprite || (used != null && used[k])) continue;
                int d = Math.Abs((short)prev[k].X - (short)q.X) + Math.Abs((short)prev[k].Y - (short)q.Y);
                if (d < best) { best = d; j = k; }
            }
        }
        if (j < 0) return (cx, cy);
        if (used != null) used[j] = true;
        float px = (short)prev[j].X, py = (short)prev[j].Y;
        if (Math.Abs(cx - px) > MaxJump || Math.Abs(cy - py) > MaxJump) return (cx, cy);
        return (Lerp(px, cx, alpha), Lerp(py, cy, alpha));
    }

    // Prueba sintetica (--test-interp): con alpha=0.5 la posicion dibujada es la media del paso anterior y el actual.
    public static int SelfTest()
    {
        int bad = 0;
        void Check(string n, bool ok) { if (!ok) bad++; Console.WriteLine($"interp {n}: {(ok ? "OK" : "FALLO")}"); }
        var prev = new[] { new QueuedSprite(0x10, 0, 100, 50), new QueuedSprite(0x20, 0, 200, 80) };
        var cur = new[] { new QueuedSprite(0x10, 0, 110, 46), new QueuedSprite(0x20, 0, 196, 80) };
        var (x0, y0) = QueuePos(prev, cur, 0, 0.5f);
        Check("cola alpha=0.5 sprite0 = (105,48)", x0 == 105f && y0 == 48f);
        var (x1, y1) = QueuePos(prev, cur, 1, 0.5f);
        Check("cola alpha=0.5 sprite1 = (198,80)", x1 == 198f && y1 == 80f);
        var (a, b) = QueuePos(prev, cur, 0, 0f); var (c, d) = QueuePos(prev, cur, 0, 1f);
        Check("alpha=0 -> previo, alpha=1 -> actual", a == 100f && b == 50f && c == 110f && d == 46f);
        var cur3 = new[] { cur[0], cur[1], new QueuedSprite(0x30, 0, 5, 5) };
        var used = new bool[prev.Length];
        var (x2, y2) = QueuePos(prev, cur3, 1, 0.5f, used);
        Check("cola con distinto tamano empareja por sprite", x2 == 198f && y2 == 80f);
        var (x3, y3) = QueuePos(prev, cur3, 2, 0.5f, used);
        Check("entrada nueva sin pareja = actual", x3 == 5f && y3 == 5f);
        var far = new[] { new QueuedSprite(0x10, 0, 1000, 50) };
        var (x4, _) = QueuePos(prev, far, 0, 0.5f);
        Check("salto > MaxJump no se interpola", x4 == 1000f);
        // disparo: misma entidad (Ent) con distinto sprite y cola de distinto tamano -> se interpola igualmente
        var pe = new[] { new QueuedSprite(0x10, 0, 100, 50, 0x200), new QueuedSprite(0x20, 0, 10, 10, 0x300) };
        var ce = new[] { new QueuedSprite(0x55, 0, 5, 5, 0x400), new QueuedSprite(0x11, 0, 108, 50, 0x200) };
        var (x5, y5) = QueuePos(pe, ce, 1, 0.5f);
        Check("pareja por entidad con otro sprite y cola reordenada = (104,50)", x5 == 104f && y5 == 50f);
        var (x6, _) = QueuePos(pe, ce, 0, 0.5f);
        Check("entidad nueva sin pareja = actual", x6 == 5f);
        // camara/jugador (misma formula en Program.Render): prev=10, cur=14 -> 12
        Check("Lerp camara alpha=0.5", Lerp(10f, 14f, 0.5f) == 12f);
        return bad;
    }
}
