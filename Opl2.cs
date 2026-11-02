// Emulador YM3812 (OPL2) propio, 2 operadores por canal, 9 canales o 6 + ritmo, 49716 Hz mono.
// docs/17-audio.md "Musica (mus.bum)": el driver original solo escribe registros por 388h/389h; aqui Write(reg,val) hace de puerto.
// ESTADO: NO verificado contra DOSBox/hardware (sin traza disponible). Curvas de envolvente (tabla de incrementos tipo MAME fmopl),
// ksl, tremolo/vibrato, ritmo (fases HH/SD/TC y ruido LFSR tipo Nuked) y niveles de mezcla son aproximaciones de memoria (hypothesis).
public sealed class Opl2
{
    public const int Rate = 49716;

    sealed class Op
    {
        public int Am, Vib, Egt, Ksr, Mult, Ksl, Tl, Ar, Dr, Sl, Rr, Ws;
        public double Phase;            // ciclos 0..1
        public int Env = 1023;          // atenuacion en 0.125 dB, 1023 = silencio
        public int State;               // 0 off, 1 attack, 2 decay, 3 sustain, 4 release
        public bool Key;
        public float Out, Prev1, Prev2; // salida actual y anteriores (feedback)
        public Chan Ch = null!;
        public bool Carrier;
    }

    sealed class Chan
    {
        public int Fnum, Block, Fb, Cnt;
        public bool Kon;
        public Op Mod = null!, Car = null!;
    }

    static readonly int[] SlotOfOffset = BuildSlotMap();
    static int[] BuildSlotMap()
    {
        var t = new int[0x20]; Array.Fill(t, -1);
        int[] offs = { 0, 1, 2, 3, 4, 5, 8, 9, 0xA, 0xB, 0xC, 0xD, 0x10, 0x11, 0x12, 0x13, 0x14, 0x15 };
        for (int i = 0; i < offs.Length; i++) t[offs[i]] = i;
        return t;
    }

    static readonly double[] MultTab = { 0.5, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 10, 12, 12, 15, 15 };
    static readonly int[] KslRom = { 0, 32, 40, 45, 48, 51, 53, 55, 56, 58, 59, 60, 61, 62, 63, 64 };
    static readonly int[] KslShift = { 8, 1, 2, 0 };

    // Tabla de incrementos de envolvente (estilo MAME fmopl): 15 filas de 8 pasos.
    static readonly byte[] EgInc = {
        0,1,0,1,0,1,0,1,  0,1,0,1,1,1,0,1,  0,1,1,1,0,1,1,1,  0,1,1,1,1,1,1,1,
        1,1,1,1,1,1,1,1,  1,1,1,2,1,1,1,2,  1,2,1,2,1,2,1,2,  1,2,2,2,1,2,2,2,
        2,2,2,2,2,2,2,2,  2,2,2,4,2,2,2,4,  2,4,2,4,2,4,2,4,  2,4,4,4,2,4,4,4,
        4,4,4,4,4,4,4,4,  8,8,8,8,8,8,8,8,  0,0,0,0,0,0,0,0 };
    static readonly int[] EgSel = new int[64];
    static readonly int[] EgShift = new int[64];
    static readonly float[] ExpTab = new float[1100];
    static readonly float[] SinTab = new float[1024];

    static Opl2()
    {
        for (int r = 0; r < 64; r++)
        {
            if (r < 52) { EgSel[r] = (r & 3) * 8; EgShift[r] = 12 - (r >> 2); }
            else if (r < 56) { EgSel[r] = (4 + (r & 3)) * 8; EgShift[r] = 0; }
            else if (r < 60) { EgSel[r] = (8 + (r & 3)) * 8; EgShift[r] = 0; }
            else { EgSel[r] = 12 * 8; EgShift[r] = 0; }
        }
        for (int i = 0; i < ExpTab.Length; i++) ExpTab[i] = i >= 1023 ? 0f : (float)Math.Pow(2.0, -(i * 0.125) / 6.0206);
        for (int i = 0; i < 1024; i++) SinTab[i] = (float)Math.Sin(2 * Math.PI * (i + 0.5) / 1024.0);
    }

    readonly Op[] ops = new Op[18];
    readonly Chan[] chans = new Chan[9];
    bool wsEnable, nts, amDepth, vibDepth, rhythm;
    int bdKeys;
    uint egCnt, noise = 1;
    double tremPh, vibPh;
    public long WriteCount;

    public Opl2()
    {
        for (int i = 0; i < 18; i++) ops[i] = new Op { Carrier = (i % 6) >= 3 };
        for (int c = 0; c < 9; c++)
        {
            var ch = new Chan();
            // modulador = indice (c/3)*6 + c%3 ; portadora = +3
            ch.Mod = ops[(c / 3) * 6 + c % 3]; ch.Car = ops[(c / 3) * 6 + c % 3 + 3];
            ch.Mod.Ch = ch; ch.Car.Ch = ch; chans[c] = ch;
        }
    }

    public void Write(byte reg, byte v)
    {
        WriteCount++;
        if (reg == 0x01) { wsEnable = (v & 0x20) != 0; return; }
        if (reg == 0x08) { nts = (v & 0x40) != 0; return; }
        if (reg == 0xBD)
        {
            amDepth = (v & 0x80) != 0; vibDepth = (v & 0x40) != 0;
            bool r = (v & 0x20) != 0;
            bool changed = r != rhythm;
            rhythm = r; bdKeys = v & 0x1F;
            if (rhythm || changed) ApplyRhythmKeys();
            return;
        }
        if (reg >= 0xA0 && reg <= 0xA8) { chans[reg - 0xA0].Fnum = (chans[reg - 0xA0].Fnum & 0x300) | v; return; }
        if (reg >= 0xB0 && reg <= 0xB8)
        {
            var ch = chans[reg - 0xB0];
            ch.Fnum = (ch.Fnum & 0xFF) | ((v & 3) << 8); ch.Block = (v >> 2) & 7;
            bool kon = (v & 0x20) != 0; ch.Kon = kon;
            int ci = reg - 0xB0;
            if (!(rhythm && ci >= 6)) { SetKey(ch.Mod, kon); SetKey(ch.Car, kon); }
            return;
        }
        if (reg >= 0xC0 && reg <= 0xC8) { var ch = chans[reg - 0xC0]; ch.Fb = (v >> 1) & 7; ch.Cnt = v & 1; return; }
        if (reg >= 0x20 && reg <= 0xF5)
        {
            int off = reg & 0x1F, grp = reg & 0xE0;
            if (off >= 0x16) return;
            int s = SlotOfOffset[off]; if (s < 0) return;
            var o = ops[s];
            switch (grp)
            {
                case 0x20: o.Am = (v >> 7) & 1; o.Vib = (v >> 6) & 1; o.Egt = (v >> 5) & 1; o.Ksr = (v >> 4) & 1; o.Mult = v & 15; break;
                case 0x40: o.Ksl = v >> 6; o.Tl = v & 63; break;
                case 0x60: o.Ar = v >> 4; o.Dr = v & 15; break;
                case 0x80: o.Sl = v >> 4; o.Rr = v & 15; break;
                case 0xE0: o.Ws = v & 3; break;
            }
        }
    }

    void ApplyRhythmKeys()
    {
        if (rhythm)
        {
            SetKey(ops[12], (bdKeys & 0x10) != 0); SetKey(ops[15], (bdKeys & 0x10) != 0);   // BD
            SetKey(ops[13], (bdKeys & 0x01) != 0);                                           // HH
            SetKey(ops[16], (bdKeys & 0x08) != 0);                                           // SD
            SetKey(ops[14], (bdKeys & 0x04) != 0);                                           // TOM
            SetKey(ops[17], (bdKeys & 0x02) != 0);                                           // TC
        }
        else for (int c = 6; c < 9; c++) { SetKey(chans[c].Mod, chans[c].Kon); SetKey(chans[c].Car, chans[c].Kon); }
    }

    void SetKey(Op o, bool on)
    {
        if (on && !o.Key)
        {
            o.Key = true; o.Phase = 0;
            int r = Rate4(o, o.Ar);
            if (o.Ar == 0) { o.State = 1; }                     // AR=0: nunca sube (rate 0)
            else if (r >= 60) { o.Env = 0; o.State = 2; }
            else o.State = 1;
        }
        else if (!on && o.Key)
        {
            o.Key = false;
            if (o.State != 0) o.State = 4;
        }
    }

    int Rate4(Op o, int r)
    {
        if (r == 0) return 0;
        var ch = o.Ch;
        int ksrv = (ch.Block << 1) | ((ch.Fnum >> (nts ? 8 : 9)) & 1);
        if (o.Ksr == 0) ksrv >>= 2;
        return Math.Min(63, r * 4 + ksrv);
    }

    void StepEnv(Op o)
    {
        if (o.State == 0) return;
        int reg = o.State switch { 1 => o.Ar, 2 => o.Dr, 3 => (o.Egt == 0 ? o.Rr : 0), _ => o.Rr };
        if (reg == 0) return;
        int rate = Rate4(o, reg);
        int shift = EgShift[rate];
        if ((egCnt & ((1u << shift) - 1)) != 0) return;
        int inc = EgInc[EgSel[rate] + (int)((egCnt >> shift) & 7)];
        if (inc == 0) return;
        int sl = o.Sl == 15 ? 744 : o.Sl * 24;
        switch (o.State)
        {
            case 1:
                o.Env += (~o.Env * inc) >> 3;
                if (o.Env <= 0) { o.Env = 0; o.State = 2; }
                break;
            case 2:
                o.Env += inc;
                if (o.Env >= sl) { o.Env = sl; o.State = 3; }
                break;
            case 3:
                o.Env += inc; if (o.Env >= 1023) { o.Env = 1023; o.State = 0; }
                break;
            case 4:
                o.Env += inc; if (o.Env >= 1023) { o.Env = 1023; o.State = 0; }
                break;
        }
    }

    float Level(Op o, int tremU)
    {
        var ch = o.Ch;
        int att = o.Env + o.Tl * 6;
        if (o.Ksl != 0)
        {
            int k = (KslRom[ch.Fnum >> 6] << 2) - ((8 - ch.Block) << 5);
            if (k > 0) att += ((k * 3) >> 1) >> KslShift[o.Ksl];
        }
        if (o.Am != 0) att += tremU;
        return att >= 1023 ? 0f : ExpTab[att];
    }

    static float Wave(int ws, int ph10)
    {
        float s = SinTab[ph10 & 1023];
        switch (ws)
        {
            case 1: return s > 0 ? s : 0;
            case 2: return Math.Abs(s);
            case 3: return (ph10 & 256) != 0 ? 0f : Math.Abs(s);
            default: return s;
        }
    }

    double PhaseInc(Op o, double vibF)
    {
        var ch = o.Ch;
        double f = (double)(ch.Fnum << ch.Block) * MultTab[o.Mult] / 1048576.0;
        return o.Vib != 0 ? f * vibF : f;
    }

    // Una muestra mono (-32768..32767).
    public short Sample()
    {
        egCnt++;
        // LFO
        tremPh += 3.7 / Rate; if (tremPh >= 1) tremPh -= 1;
        vibPh += 6.1 / Rate; if (vibPh >= 1) vibPh -= 1;
        double tri = tremPh < 0.5 ? tremPh * 2 : 2 - tremPh * 2;
        int tremU = (int)(tri * (amDepth ? 4.8 : 1.0) * 8);
        double vibF = Math.Pow(2.0, Math.Sin(2 * Math.PI * vibPh) * (vibDepth ? 14 : 7) / 1200.0);
        int bit = (int)(((noise >> 14) ^ noise) & 1); noise = (noise >> 1) | ((uint)bit << 22);
        for (int i = 0; i < 18; i++) StepEnv(ops[i]);

        float mix = 0;
        // fases rhythm (ciclos -> 10 bits) tomadas ANTES de avanzar (Nuked calcula con la fase actual)
        int hhPh = 0, sdPh = 0, tcPh = 0;
        if (rhythm)
        {
            int p13 = (int)(ops[13].Phase * 1024) & 1023, p17 = (int)(ops[17].Phase * 1024) & 1023;
            int hh2 = (p13 >> 2) & 1, hh3 = (p13 >> 3) & 1, hh7 = (p13 >> 7) & 1, hh8 = (p13 >> 8) & 1;
            int tc3 = (p17 >> 3) & 1, tc5 = (p17 >> 5) & 1;
            int xr = ((hh2 ^ hh7) | (hh3 ^ tc5) | (tc3 ^ tc5)) & 1;
            int nz = (int)(noise & 1);
            hhPh = (xr << 9) | ((xr ^ nz) != 0 ? 0xD0 : 0x34);
            sdPh = (hh8 << 9) | ((hh8 ^ nz) << 8);
            tcPh = (xr << 9) | 0x80;
        }
        for (int c = 0; c < 9; c++)
        {
            var ch = chans[c];
            var m = ch.Mod; var k = ch.Car;
            int wsM = wsEnable ? m.Ws : 0, wsK = wsEnable ? k.Ws : 0;
            if (rhythm && c >= 7)
            {
                if (c == 7)
                {
                    float hh = Wave(wsM, hhPh) * Level(m, tremU);
                    float sd = Wave(wsK, sdPh) * Level(k, tremU);
                    m.Out = hh; k.Out = sd; mix += (hh + sd) * 2f;
                }
                else
                {
                    int tomPh = (int)(m.Phase * 1024) & 1023;
                    float tom = Wave(wsM, tomPh) * Level(m, tremU);
                    float tc = Wave(wsK, tcPh) * Level(k, tremU);
                    m.Out = tom; k.Out = tc; mix += (tom + tc) * 2f;
                }
            }
            else
            {
                double fbm = ch.Fb != 0 ? (m.Prev1 + m.Prev2) * 2.0 / (1 << (9 - ch.Fb)) : 0.0;
                int pm = (int)Math.Floor((m.Phase + fbm) * 1024) & 1023;
                float mo = Wave(wsM, pm) * Level(m, tremU);
                m.Prev2 = m.Prev1; m.Prev1 = mo; m.Out = mo;
                float co;
                if (ch.Cnt == 0)
                {
                    int pk = (int)Math.Floor((k.Phase + mo * 2.0) * 1024) & 1023;
                    co = Wave(wsK, pk) * Level(k, tremU);
                    mix += co * (rhythm && c == 6 ? 2f : 1f);
                }
                else
                {
                    int pk = (int)(k.Phase * 1024) & 1023;
                    co = Wave(wsK, pk) * Level(k, tremU);
                    mix += (mo + co) * (rhythm && c == 6 ? 2f : 1f);
                }
                k.Out = co;
            }
        }
        for (int i = 0; i < 18; i++)
        {
            var o = ops[i];
            o.Phase += PhaseInc(o, vibF); o.Phase -= Math.Floor(o.Phase);
        }
        int s = (int)(mix * 3000f);
        return (short)Math.Clamp(s, -32768, 32767);
    }
}
