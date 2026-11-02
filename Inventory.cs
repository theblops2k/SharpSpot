namespace CoolSpotPort;

// Inventario de tipos de objeto de nivel (--inventory-handlers): por nivel 0..10, tipos del .obt (cs:[714]), palabra A1C8+tipo (spawn),
// update (+6) y golpe (+A) de la entidad generada, y si cae en Unported al despachar. Diagnostico; no modifica el juego.
public static class Inventory
{
    public sealed record Row(int Level, int Type, int Count, ushort SpawnWord, bool SpawnPorted, ushort Update, ushort Hit, List<ushort> UnportedUpd, int Blocks, ushort Hook08 = 0, bool Hook08Ok = true, List<ushort>? UnportedHit = null, string? Error = null);

    public static List<Row> Collect(string zx, int level, int difficulty = 2)
    {
        var rows = new List<Row>();
        var g0 = new GameState(zx, 0, level);
        var t0 = g0.Logic.Seg714; var cnt = new SortedDictionary<int, (int n, int entry, int px, int row)>();
        int si = 0; int Rd(int o) => o + 1 < t0.Length ? t0[o] | (t0[o + 1] << 8) : 0xFFFF;
        while (true)
        {
            int cx = Rd(si); si += 2; if (cx == 0xFFFF) break;
            while (true)
            {
                int w = Rd(si); si += 2; if (w == 0xFFFF) break;
                int ty = Rd(si); si += 2;
                cnt.TryGetValue(ty, out var c);
                cnt[ty] = c.n == 0 ? (1, si - 4, cx * 16, w & 0xFF) : (c.n + 1, c.entry, c.px, c.row);
            }
        }
        foreach (var kv in cnt)
        {
            int ty = kv.Key; var (n, entry, px, row) = kv.Value;
            var g = new GameState(zx, 0, level); var u = g.Updater; var h = g.Heap; u.Difficulty41D7 = difficulty;
            ushort word = ty < 0x132 ? u.RdCs((ushort)(0xA1C8 + ty)) : (ushort)0;
            ushort nb = h.NUsed; var found = new List<ushort>(); ushort upd = 0, hit = 0, hook = 0; var unp = new List<ushort>(); var unpHit = new List<ushort>(); bool hookOk = true; string? err = null;
            bool ported = false;
            try
            {
                u.UnportedTypes.Clear();
                u.SpawnObjectEntry(g.Logic.Seg714, entry, ty, px, row * 16);
                ported = !u.UnportedTypes.Contains(ty);
                for (int o = 0; o < EntityHeap.Size;)
                {
                    ushort hd = h.Rd16(o); int sz = hd & 0x7FF; if (sz == 0) break;
                    if ((hd & 0x8000) != 0 && h.Rd16(o + 4) == entry && entry != 0) { found.Add((ushort)o); if (upd == 0) { upd = h.Rd16(o + 6); hit = h.Rd16(o + 0x0A); hook = h.Rd16(o + 8); } }
                    o += sz;
                }
                if (found.Count > 0)
                {
                    u.Cam744 = (ushort)Math.Max(0, px - 32); u.Cam746 = (ushort)Math.Max(0, row * 16 - 32);
                    if (hook != 0 && g.PlayerOff is ushort pl)         // +8: contacto/recogida (PlayerLogic.HitDispatch); no debe caer en "hit:... no catalogado"
                    {
                        var before = new HashSet<string>(g.Logic.Stubs);
                        g.Logic.HitHookForTest(pl, found[0], hook);
                        hookOk = !g.Logic.Stubs.Any(x => !before.Contains(x) && x.StartsWith("hit:"));
                    }
                    u.Unported.Clear();
                    for (int k = 0; k < 3; k++) { u.SpriteQueue.Clear(); u.SpriteQueueBack.Clear(); u.DispatchAll_2172(); }   // 3 pasos: tiradores disparan, caminantes giran
                    unp.AddRange(u.Unported);
                    if (hit != 0 && hit != 0x2265)                     // +A: golpe (CallHitHandler)
                    {
                        u.Unported.Clear();
                        for (int o = 0; o < EntityHeap.Size;)
                        {
                            ushort hd = h.Rd16(o); int sz = hd & 0x7FF; if (sz == 0) break;
                            if ((hd & 0x8000) != 0 && h.Rd16(o + 4) == entry && entry != 0 && h.Rd16(o + 0x0A) == hit) { u.CallHitHandlerForTest((ushort)o); break; }
                            o += sz;
                        }
                        unpHit.AddRange(u.Unported);
                    }
                }
            }
            catch (Exception ex) { err = $"{ex.GetType().Name} {ex.Message}"; Console.WriteLine($"  EXC nivel {level} tipo {ty}: {err}"); }
            rows.Add(new Row(level, ty, n, word, ported, upd, hit, unp, found.Count, hook, hookOk, unpHit, err));
        }
        return rows;
    }

    public static bool Done(Row r) => r.SpawnPorted && r.Blocks > 0 && r.UnportedUpd.Count == 0 && (r.UnportedHit?.Count ?? 0) == 0 && r.Hook08Ok && r.Error == null;

    public static void Run(string zx)
    {
        var all = new List<Row>();
        for (int L = 0; L <= 10; L++)
        {
            var g = new GameState(zx, 0, L);
            Console.WriteLine($"== nivel {L}: [760]={g.Updater.RdCs(0x760)} tipos distintos:");
            foreach (var r in Collect(zx, L))
            {
                all.Add(r);
                string st = !r.SpawnPorted ? "SPAWN-PENDIENTE" : r.Blocks == 0 ? "anulado/sin bloque" : r.UnportedUpd.Count > 0 ? "update-pendiente " + string.Join(",", r.UnportedUpd.Select(x => x.ToString("X4"))) : r.UnportedHit?.Count > 0 ? "golpe-pendiente " + string.Join(",", r.UnportedHit.Select(x => x.ToString("X4"))) : !r.Hook08Ok ? "contacto(+8)-pendiente " + r.Hook08.ToString("X4") : r.Error != null ? "EXC" : "portado";
                Console.WriteLine($"  t={r.Type,3} n={r.Count,3} A1C8+t=0x{r.SpawnWord:X4} upd=0x{r.Update:X4} hit=0x{r.Hit:X4} {st}");
            }
        }
        Console.WriteLine("== resumen por tipo (niveles 1..10 / total niveles 0..10) ==");
        foreach (var grp in all.Where(r => r.Level >= 1).GroupBy(r => r.Type).OrderByDescending(x => x.Sum(r => r.Count)))
        {
            var lv = grp.Select(r => r.Level).Distinct().ToList();
            var r0 = grp.First();
            string st = grp.All(Done) ? "portado" : "PENDIENTE";
            Console.WriteLine($"  t={grp.Key,3} niveles1-10={lv.Count} ({string.Join(' ', lv)}) entradas={grp.Sum(r => r.Count)} A1C8=0x{r0.SpawnWord:X4} upd=0x{r0.Update:X4} hit=0x{r0.Hit:X4} {st}");
        }
    }
}
