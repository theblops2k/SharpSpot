// Secuenciador de mus.bum (handler INT 88h, modo OPL2). Port de decompiladofinal.c:979-1396 (FUNC_Mus_*), cs cargado desde mus.bum+0x200.
// Un tick = INT 88h BX=3 (OplSequencerStep cs:0221 + OplEffectStep cs:33EC, observed en bytes 2026-10-23).
// Canal 0: con [3558]==FF (efecto sonando) el secuenciador no lo toca (cs:0746/062C); con 7F (inactivo) la musica lo usa. BX=2 (cs:014B->33E7) solo hace [3558]=al.
// Reloj: 70 Hz exactos medidos en muestras de audio (acumulador), independiente del paso logico del juego.
public sealed class MusDriver
{
    readonly byte[] m = new byte[65536];
    public readonly Opl2 Opl = new Opl2();
    public bool Loaded { get; private set; }
    public bool TickEnabled;                                   // cs:[152] (se pone a 1 al pedir musica, 246F)
    public long OplWrites;                                     // escrituras de registro generadas por el secuenciador
    public Action<byte, byte>? Trace;                          // traza opcional de (reg,val)
    double toNextTick;                                         // muestras restantes hasta el siguiente tick de 70 Hz
    const double SamplesPerTick = Opl2.Rate / 70.0;

    public int Song => m[0x89E];
    public bool Silent => m[0x89E] == 0x7F;

    public bool Load(string musPath)
    {
        if (!File.Exists(musPath)) return false;
        var f = CoolSpotPort.GameVersion.LoadMus(musPath);
        if (f.Length <= 0x200) return false;
        Array.Clear(m); Array.Copy(f, 0x200, m, 0, Math.Min(f.Length - 0x200, m.Length));
        Loaded = true; toNextTick = 0; SetDriver(0);
        return true;
    }

    // ---- puertos / OPL ----
    byte OplWrite(byte reg, byte val)
    {
        OplWrites++; Trace?.Invoke(reg, val); Opl.Write(reg, val);
        return 0;                                              // AL real = estado leido del puerto 388h (no modelado)
    }

    ushort Rd16(int off) => (ushort)(m[off & 0xFFFF] | (m[(off + 1) & 0xFFFF] << 8));
    static ushort Ix(int b, int di) => (ushort)(b + di);

    // ---- INT 88h ----
    public void SetDriver(byte al)                              // BX=0 cs:0163
    {
        m[0x198] = al;
        if (m[0x198] == 0) OplInit();
    }

    public void PlayMusic(byte al)                              // BX=1 cs:00FE (solo modo 0)
    {
        if (!Loaded || m[0x198] != 0) return;
        if ((al & 0x80) != 0x80) m[0xFB] = 0;
        else if (m[0xFB] != 1) { m[0xFB] = 1; m[0xFC] = m[0xFD]; }
        StartOpl((byte)(al & 0x7F));
        TickEnabled = true;                                    // 246F: cs:[152]=1
    }

    public void PlayEffect(byte al)                             // BX=2 cs:014B -> 33E7: mov cs:[3558],al (solo modo 0)
    {
        if (!Loaded || m[0x198] != 0) return;
        m[0x3558] = al;
    }

    public long EffectWrites;                                   // escrituras OPL generadas por OplEffectStep
    public int EffectState => m[0x3558];                        // FF = efecto activo/arranque, 7F = inactivo

    // cs:33EC OplEffectStep (di=0). Estado en cs:3559+7k (k=0..15), plantilla de 16 bytes en cs:35C9+16*id.
    // observed (bytes 33EC-3522, 3523-3545, 38E9-39CD, 3473-3522).
    void EffW(byte reg, byte val) { OplWrite(reg, val); EffectWrites++; }

    void OplEffectStep()
    {
        byte e = m[0x3558];
        if (e != 0xFF)
        {
            if (e == 0x7F) return;                              // 33F7-33FD
            EffW(0xB0, 0);                                      // 33FF-3411 key off
            int bx = (e << 4) & 0xFFFF;                         // 3414-341D
            for (int k = 0; k < 16; k++) m[0x3559 + 7 * k] = m[(0x35C9 + bx + k) & 0xFFFF];   // 3473-3522
            m[0x3558] = 0xFF;                                   // 3422
            EffectProgram();                                    // 38E9
        }
        if ((m[0x35BB] & 1) != 0) m[0x359F] += m[0x35C2];       // 342B-343F (el ror dl se descarta con pop dx: bit0 fijo)
        if (m[0x35B4] == 0) { m[0x3558] = 0x7F; EffW(0xB0, 0); }// 3445-3465 fin: key off
        else m[0x35B4]--;                                       // 346A
        if (m[0x3558] == 0xFF) EffW(0xA0, m[0x359F]);           // 3523-3542
    }

    void EffectProgram()                                        // cs:38E9-39CD
    {
        byte o1 = m[0x3546], o2 = m[0x354F];
        for (int k = 0; k < 5; k++) EffW((byte)(o1 + Grp[k]), m[0x3559 + 7 * k]);
        for (int k = 0; k < 5; k++) EffW((byte)(o2 + Grp[k]), m[0x357C + 7 * k]);
        EffW(0xA0, m[0x359F]);
        EffW(0xC0, m[0x35AD]);
        EffW(0xB0, (byte)(m[0x35A6] | 0x20));
    }

    public void Tick() { SequencerStep(); OplEffectStep(); }    // INT 88h BX=3 modo 0: 00E5 + 00E8

    void OplInit()                                              // cs:0199
    {
        OplWrite(0x01, 0x20); OplWrite(0x08, 0x00); OplClearRegs();
        m[0xA31] = 0x60; OplWrite(0xBD, 0x60);
    }

    void OplClearRegs()                                         // cs:01B3 (AL de OplWrite = estado del puerto: se usa 0 -> hypothesis, ver nota)
    {
        // En el original AL tras la primera escritura es el ultimo byte leido de 388h (estado del chip, tipicamente 0 o 6/0xC0); el valor
        // exacto no cambia el audio porque 80h..94h solo fijan SL/RR y B0h..B8h con bit5 0 es key-off. observed (codigo), valor hypothesis.
        byte al = 0x0F;
        for (byte ah = 0x80; ah != 0x95; ah++) { OplWrite(ah, al); al = 0; }
        al = 0;
        for (byte ah = 0xB0; ah != 0xB9; ah++) OplWrite(ah, al);
    }

    void StartOpl(byte id)                                      // cs:01CE
    {
        m[0x89E] = id; m[0xFD] = id;
        byte t = (byte)((id << 3) | (id >> 5));
        t = (byte)(t + id + id + id);
        m[0xA30] = t;
        m[0x89F] = m[0x17F + id];
        m[0x8A0] = 1;
        for (int i = 0; i < 9; i++) { m[0x968 + i] = 0; m[0x973 + i] = 0; m[0x97E + i] = 0; }
    }

    // ---- reloj ----
    // Genera 'frames' muestras mono; ejecuta el tick de 70 Hz cuando corresponde.
    public void Render(short[] buf, int frames)
    {
        for (int i = 0; i < frames; i++)
        {
            if (Loaded && TickEnabled)
            {
                toNextTick -= 1.0;
                if (toNextTick <= 0) { toNextTick += SamplesPerTick; Tick(); }
            }
            buf[i] = Opl.Sample();
        }
    }

    // ---- secuenciador (decompiladofinal.c:1131-1396) ----
    void OplKeyOff(int di)                                      // 0745
    {
        if (di == 0 && m[0x3558] == 0xFF) return;
        OplWrite((byte)(0xB0 + di), 0);
    }

    void LoadInstrument(int di)                                 // 0568
    {
        int bx = m[Ix(0x989, di)] << 4;
        int[] dst = { 0x8B7, 0x8C2, 0x8CD, 0x8D8, 0x8E3, 0x8EE, 0x8F9, 0x904, 0x90F, 0x91A };
        for (int k = 0; k < 10; k++) m[Ix(dst[k], di)] = m[bx + 0x2D82 + k];
        byte v = m[bx + 0x2D8C]; m[Ix(0x93B, di)] = v; m[Ix(0x9E1, di)] = v;
        v = m[bx + 0x2D8D]; m[Ix(0x946, di)] = v; m[Ix(0x9D6, di)] = v;
        m[Ix(0x925, di)] = m[bx + 0x2D8E];
        v = m[bx + 0x2D8F]; m[Ix(0x951, di)] = v; m[Ix(0x9F7, di)] = v; m[Ix(0xA02, di)] = v;
        m[Ix(0x930, di)] = m[bx + 0x2D90];
        m[Ix(0x95C, di)] = m[bx + 0x2D91];
    }

    static readonly byte[] Grp = { 0x20, 0x40, 0x60, 0x80, 0xE0 };
    static readonly int[] Op1 = { 0x8B7, 0x8C2, 0x8CD, 0x8D8, 0x8E3 };
    static readonly int[] Op2 = { 0x8EE, 0x8F9, 0x904, 0x90F, 0x91A };

    void UpdateVoice(int di)                                    // 062A
    {
        if (di == 0 && m[0x3558] == 0xFF) return;
        if (m[Ix(0x989, di)] == 0x10) return;
        byte off = m[Ix(0x8A1, di)];
        if (off != 0xFF) for (int k = 0; k < 5; k++) OplWrite((byte)(off + Grp[k]), m[Ix(Op1[k], di)]);
        off = m[Ix(0x8AC, di)];
        if (off != 0xFF) for (int k = 0; k < 5; k++) OplWrite((byte)(off + Grp[k]), m[Ix(Op2[k], di)]);
        if (di >= 6) return;
        OplWrite((byte)(0xA0 + di), m[Ix(0x9B5, di)]);
        OplWrite((byte)(0xC0 + di), m[Ix(0x925, di)]);
        OplWrite((byte)(0xB0 + di), (byte)(m[Ix(0x9C0, di)] | m[Ix(0x9CB, di)] | 0x20));
    }

    static readonly byte[] RhOr = { 0, 0, 0, 0, 0, 0, 0x10, 0x08, 0x01, 0x04, 0x02 };    // cs:2ED8
    static readonly byte[] RhAnd = { 0, 0, 0, 0, 0, 0, 0xEF, 0xF7, 0xFE, 0xFB, 0xFD };   // cs:2EE3

    void RhythmTrigger(int di)                                  // 2EAx-2F5x
    {
        m[0xA31] = (byte)(m[0xA31] & RhAnd[di]);
        OplWrite(0xBD, m[0xA31]);
        if (m[Ix(0x989, di)] == 0x10) return;
        byte ch = (byte)(di == 6 ? 0xA6 : di == 9 ? 0xA8 : 0xA7);
        byte b = (byte)(di == 6 ? 0x09 : di == 9 ? 0x02 : 0x01);
        byte c = (byte)(di == 6 ? 0x06 : 0x00);
        OplWrite(ch, 0x80); OplWrite((byte)(ch + 0x10), b); OplWrite((byte)(ch + 0x20), c);
        m[0xA31] = (byte)(m[0xA31] | RhOr[di]);
        OplWrite(0xBD, m[0xA31]);
    }

    void SetNoteFreq(int di, byte idx)                          // 0387 / 0440
    {
        byte blk = m[0x083E + idx];
        ushort f = Rd16(0x077E + 2 * idx);
        m[Ix(0x9CB, di)] = (byte)((blk << 2) | (blk >> 6));
        m[Ix(0x9B5, di)] = (byte)f;
        m[Ix(0x9C0, di)] = (byte)(f >> 8);
    }

    bool ReadChannel(int di)                                    // 0242-03AF; true = terminar el paso
    {
        byte cnt = (byte)(m[Ix(0xA02, di)] - 1);
        m[Ix(0xA02, di)] = cnt;
        if (cnt == 0) m[Ix(0x9EC, di)] = 1;
        for (; ; )
        {
            if (m[Ix(0x973, di)] == 0)
            {
                int ord = Rd16(0x0A43 + ((di + m[0xA30]) << 1) & 0xFFFF);
                int si = m[Ix(0x968, di)];
                byte al = m[(ord + si) & 0xFFFF];
                m[Ix(0x97E, di)] = al;
                if (al == 0xFC) { PlayMusic(m[(ord + si + 1) & 0xFFFF]); return true; }
                if (al == 0xFF) { m[Ix(0x973, di)] = 0; m[Ix(0x968, di)] = 0; continue; }
                if (al == 0xFE)
                {
                    if (m[0xFB] != 1) { m[0x89E] = 0x7F; return true; }
                    StartOpl(m[0xFC]); m[0xFB] = 0; return true;
                }
            }
            else if (m[Ix(0x99F, di)] != 0)
            {
                m[Ix(0x99F, di)]--; return false;
            }
            int bx = Rd16(0x0C3D + 2 * m[Ix(0x97E, di)]);
            for (; ; )
            {
                byte pos = m[Ix(0x973, di)];
                byte al = m[(bx + pos) & 0xFFFF];
                if (al == 0xFF) { m[Ix(0x968, di)]++; m[Ix(0x973, di)] = 0; break; }
                if (al >= 0x90) { m[Ix(0x989, di)] = (byte)(al - 0x90); m[Ix(0x973, di)] = (byte)(pos + 1); LoadInstrument(di); continue; }
                if (al >= 0x50) { al = (byte)(al - 0x50); m[Ix(0x994, di)] = al; m[Ix(0x99F, di)] = al; m[Ix(0x973, di)] = (byte)(pos + 1); continue; }
                m[Ix(0x9AA, di)] = al;
                m[Ix(0x99F, di)] = m[Ix(0x994, di)];
                m[Ix(0x973, di)] = (byte)(pos + 1);
                m[Ix(0x9EC, di)] = 0;
                m[Ix(0xA02, di)] = m[Ix(0x9F7, di)];
                if (di >= 6 && di <= 9) RhythmTrigger(di);
                else { SetNoteFreq(di, al); OplKeyOff(di); }
                return false;
            }
        }
    }

    public void SequencerStep()                                 // cs:0221 (INT 88h BX=3, parte OPL; OplEffectStep omitido)
    {
        if (m[0x89E] == 0x7F) { OplClearRegs(); return; }
        for (int di = 0; di != 9; di++)
        {
            if (m[0x8A0] == 0 && ReadChannel(di)) return;
            byte flags = m[Ix(0x930, di)];
            if ((flags & 0x01) != 0)
            {
                byte c = m[Ix(0x9D6, di)];
                if (c != 0) m[Ix(0x9D6, di)] = (byte)(c - 1);
                else { m[Ix(0x9D6, di)] = m[Ix(0x946, di)]; if (m[Ix(0x8C2, di)] != 0x3F) m[Ix(0x8C2, di)]++; }
            }
            if ((flags & 0x02) != 0)
            {
                byte c = m[Ix(0x9D6, di)];
                if (c != 0) m[Ix(0x9D6, di)] = (byte)(c - 1);
                else { m[Ix(0x9D6, di)] = m[Ix(0x946, di)]; if (m[Ix(0x8C2, di)] != 0) m[Ix(0x8C2, di)]--; }
            }
            if ((flags & 0x04) != 0)
            {
                byte t;
                for (; ; )
                {
                    t = m[0x0A32 + m[Ix(0x9E1, di)]];
                    if (t != 0xFF) break;
                    m[Ix(0x9E1, di)] = m[Ix(0x93B, di)];
                }
                t = (byte)(t + m[Ix(0x9AA, di)]);
                SetNoteFreq(di, t);
                m[Ix(0x9E1, di)]++;
            }
            if ((flags & 0x08) != 0 && m[Ix(0x9EC, di)] == 1)
            {
                for (; ; )
                {
                    byte step = m[0x0A2E];
                    byte lo = m[Ix(0x9B5, di)];
                    if (m[Ix(0xA0D, di)] != 0)
                    {
                        int s = lo + step;
                        m[Ix(0x9B5, di)] = (byte)s;
                        if (s > 0xFF)
                        {
                            byte hi = (byte)(m[Ix(0x9C0, di)] + 1);
                            if (hi == 4) { hi = 0; m[Ix(0x9CB, di)]++; }
                            m[Ix(0x9C0, di)] = hi;
                        }
                        m[Ix(0xA23, di)]++;
                        if ((sbyte)m[Ix(0xA23, di)] >= (sbyte)m[0x0A2F])
                        {
                            m[Ix(0xA0D, di)] ^= 1; m[Ix(0xA23, di)] = 0;
                        }
                        break;
                    }
                    else
                    {
                        m[Ix(0x9B5, di)] = (byte)(lo - step);
                        if (lo < step)
                        {
                            byte hi = (byte)(m[Ix(0x9C0, di)] - 1);
                            if (hi == 0xFF) { hi = 3; m[Ix(0x9CB, di)]--; }
                            m[Ix(0x9C0, di)] = hi;
                        }
                        m[Ix(0xA23, di)]++;
                        if ((sbyte)m[Ix(0xA23, di)] < (sbyte)m[0x0A2F]) break;
                        m[Ix(0xA0D, di)] ^= 1; m[Ix(0xA23, di)] = 0;
                    }
                }
            }
            if ((flags & 0x10) != 0)
            {
                byte c = m[Ix(0x9D6, di)];
                if (c != 0) m[Ix(0x9D6, di)] = (byte)(c - 1);
                else { m[Ix(0x9D6, di)] = m[Ix(0x946, di)]; if (m[Ix(0x8F9, di)] != 0x3F) m[Ix(0x8F9, di)]++; }
            }
            UpdateVoice(di);
        }
        if (m[0x8A0] == 0) m[0x8A0] = m[0x89F];
        m[0x8A0]--;
    }
}
