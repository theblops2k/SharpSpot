using CoolSpotPort;
// Menu principal y de opciones del original (docs/13-enemigos-colisiones.md, 2026-10-23).
// Principal: 2659/2670 + 9F59 + 26AA-26D8 (3 filas, [0776]=3). Opciones: 26E0-26EA (6 filas, [0776]=6), despacho 2776 por tabla cs:2706.
// Teclas (27A7/276E, observed): '8' sube (27D7, no baja de 0), '2' baja (27E3, si < [0776]), espacio/Enter activan ([41D5]=2).
// Texto (cs:07C1, 07E7, 0823..): MenuFont.cs + Program.DrawMenu (cset.xun). Titulo "options$" (ascii.xun, 2537): MenuScene.DrawOptionsTitle2537.
public sealed class Menu
{
    public enum Screen { Main, Options }
    public Screen Current = Screen.Main;
    public int Row;                         // cs:[0774]
    // Opciones: filas LOGICAS del original (0 redefine keys, 1 difficulty, 2 controls, 3 music, 4 sfx, 5 exit). Redefine keys y controls (selector de mando)
    // se ocultan (el usuario los mueve al menu Tab, OptionsOverlay): su codigo sigue en Activate/ActivateOption; Row indexa solo las filas VISIBLES.
    public const bool HideRedefineAndControls = true;
    public static readonly int[] VisibleOptionRows = HideRedefineAndControls ? new[] { 1, 3, 4, 5 } : new[] { 0, 1, 2, 3, 4, 5 };
    public int Rows => Current == Screen.Main ? 3 : VisibleOptionRows.Length;   // cs:[0776] (6 en el original; 4 con las filas ocultas)
    public int Difficulty;                  // cs:[41D7]
    public bool MusicOn = true;             // cs:[0D90]
    public bool SfxOn = true;               // cs:[0D92]
    public int Controls075C;                // cs:[075C]
    public bool StartGame, ExitToDos;       // resultado: 2659 ret ZF=1 (start) / ZF=0 y fila 2 (exit to dos)
    public System.Action<int>? OnMusic;     // 246F/2477 con ax = cancion (0x0E al entrar al menu, 2659-266D; 0x0D = parar, 2460). Opciones no cambia de cancion (26D9-2703 sin 246F)
    public System.Action<bool>? OnSfx;
    public System.Action<int>? OnSound;     // 249F con ax = id de efecto (2781-2784: PlaySound(3) al activar una fila de opciones)
    public const int MainSong = 14;

    public ControlMap Keys = new();         // cs:32E/326 (teclas redefinibles)
    public ControllerConfig Cfg = new();    // Controller.cfg
    public JoyRedefiner? JoyRedef;          // redefine keys en modo joystick (solo disparo y salto)
    public KeyRedefiner? Redef;             // pantalla 27F4 -> 2570 activa (captura en C#)

    public int Da2;                         // cs:[0DA2] (inicial 0 en zx.bum): se invierte en cada arranque de demo
    // 26AA-26C6 (observed): [41D5]<1 (fin de creditos 0xFFFF) -> [0DA2]^=1; [424F]=5 si [0DA2]==0, si no 3; [0774]=0 (start game) -> 29A8 -> 1386: [41D9]=[424F] (nivel = 3 o 5).
    public int NextDemoMode() { Da2 ^= 1; Row = 0; return Da2 == 0 ? 5 : 3; }

    public Menu(int difficulty) { Difficulty = difficulty; }

    // 2659-266D: entrada al menu principal (tambien via 04FE tras la demo): 246F(0x0E), gated por [0D90]. Las transiciones principal<->opciones (26D9-2703, 2680) no tocan la musica.
    public void Enter() { Row = 0; if (MusicOn) OnMusic?.Invoke(MainSong); }

    // '8' / '2' / activar
    public void Up() { if (Row > 0) Row--; }
    public void Down() { if (Row + 1 < Rows) Row++; }

    // Un paso de entrada del menu (un pulso por flanco): arriba, abajo, activar (orden de Program.cs).
    // La activacion consume el fotograma: ni up/down ni la pulsacion se propagan a la pantalla/fila siguiente. Devuelve true si activo (Program no lee mas entrada este fotograma).
    public bool Nav(bool up, bool down, bool activate)
    {
        if (activate) { Activate(); return true; }
        if (up) Up(); if (down) Down();
        return false;
    }

    public void Activate()
    {
        if (Current == Screen.Main)
        {
            if (Row == 0) StartGame = true;                       // 26D8: ret ZF=1
            else if (Row == 1) { Current = Screen.Options; Row = 0; }   // 26D9-2703: submenu ([774]=0, sin 246F)
            else ExitToDos = true;                                // ret ZF=0 -> 06E5
            return;
        }
        OnSound?.Invoke(3);                                       // 2781-2784: [41D5]>1 (activar) -> mov ax,3; call 249F, antes del despacho 2795
        ActivateOption(VisibleOptionRows[Row]);
    }

    // Despacho 2795 por fila logica del original (0..5), tambien para las filas ocultas.
    public void ActivateOption(int logicalRow)
    {
        switch (logicalRow)
        {
            case 0: if (Cfg.JoystickActive) JoyRedef = new JoyRedefiner(Cfg); else Redef = new KeyRedefiner(Keys) { Cfg = Cfg }; break;        // 27F4 redefine keys: 6 acciones (2570), captura raylib
            case 1: Difficulty = CycleDifficulty_2841(Difficulty); break;
            case 2: Controls_2876(); break;
            case 3: MusicToggle_2852(); break;
            case 4: SfxOn = !SfxOn; OnSfx?.Invoke(SfxOn); break;  // 286A: [0D92]^=1
            case 5: Current = Screen.Main; Row = 0; break;        // 279F: [41D5]=-1 -> jmp 2680 ([774]=0; sin 246F)
        }
    }

    public static int CycleDifficulty_2841(int v) { v++; return v >= 3 ? 0 : v; }   // 2841-2851: (v+1)%3

    // 2876: [075C]=([075C]+1)&3; ==2 requiere joystick ([020E]!=0, F004); sin joystick en el port -> 0. [4239]=([075C]&1)^1.
    void Controls_2876() { Cfg.CycleMode(); Controls075C = Cfg.UseJoystick ? 2 : 0; Cfg.Save(); }   // port: teclado -> mandos detectados -> teclado (Controller.cfg)
    public byte Flag4239 => (byte)((Controls075C & 1) ^ 1);

    // 2852-2869 (observed): [0D90]^=1; !=0 -> 246F con ax=0x0E; 0 -> 2460 (si [D8E]!=0: 2477 con ax=0x0D = parar)
    void MusicToggle_2852() { MusicOn = !MusicOn; OnMusic?.Invoke(MusicOn ? MainSong : 0x0D); }
}
