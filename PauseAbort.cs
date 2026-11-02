namespace CoolSpotPort;

// Pausa (2312-2383, llamada en 0569) y dialogo de abandono con Esc (063C-0671). Observed en bytes de zx.bum.
// Ambos bloquean el bucle original; aqui son estados (PausedMsg / AbortAsk) que Program atiende sin llamar a Step.
public sealed partial class GameState
{
    public bool PausePressed;      // [1A3] (scancode 0x19, tecla P) !=0: lo fija Program antes de cada Step
    public bool EscDown;           // [18B] (scancode 1, Esc) !=0: lo fija Program antes de cada Step
    public bool PausedMsg;         // dentro del bucle 235A-2368 ("CoolSpot is paused", cs:0884)
    public bool AbortAsk;          // dentro de 065C-066D ("Abort your quest?", cs:089A)
    public const string PauseText = "CoolSpot is paused";      // cs:0884: 08 8B C0 -> color 8, columna 11 (x=88), y=192
    public const string AbortText = "Abort your quest?";       // cs:089A: igual posicion

    // 2312-2344, 2347-2356: [D80]==0, [424F]==0 y [1A3]!=0. El texto se dibuja directo a VRAM con bbc.chr, color 8 + fila ([241]=1 por fila).
    void Pause_2312()
    {
        Updater.WrCs(0x2C7, 0); Updater.WrCsB(0x241, 1);                        // 232A-2331
        PausedMsg = true; PausePressed = false;                                 // 2337-233A F388 y 2349 ([1A3]=0, [198]=0)
        Updater.WrCs(0xDA0, 0);                                                 // 233D
        Music2460();                                                            // 2344
        Updater.WrCs(0x14C, 0); Updater.WrCs(0xD80, 1);                         // 2351-2356 (el reloj se detiene)
    }

    // 2368-237C: tras nueva pulsacion y soltar P: 19F0 (borra el texto), A01C (musica del nivel, 246F), [14C]=1, [D80]=0.
    public void ResumeFromPause()
    {
        PausedMsg = false;
        Music246F((byte)R((ushort)(0xA02C + 2 * R(0x41D9))));                   // A01C-A02B
        Updater.WrCs(0x14C, 1); Updater.WrCs(0xD80, 0);                         // 2375-2383
    }

    // 063C-0659: [18B]!=0 (y [41FF]==0, [41DB]!=0): F224 (borra la tabla de teclas), [241]=1, [2C7]=0 y texto cs:089A.
    void AbortPrompt_063C()
    {
        Logic.SetKeys(false, false, false, false, false, false);                // F224
        Updater.WrCsB(0x241, 1); Updater.WrCs(0x2C7, 0);                        // 0649-064F
        AbortAsk = true; EscDown = false;
    }

    // 066A-0671: AL = ASCII de la tecla (F257) & 0x5F; 'Y' -> 0674 (E843 y menu 04FE); otra -> 0533 (sigue el juego). 19F0 borra el texto.
    public void AnswerAbort(bool yes)
    {
        AbortAsk = false;
        if (yes) { GameOver = true; FadeOut = true; }
    }
}
