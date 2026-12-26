namespace CoolSpotPort;

// Version del juego original, detectada por el tamano de zx.bum (observed). Las direcciones del port son las de V1 (Original); V2 las traslada (docs/zx_alineacion_otra_version.md).
public enum ZxVersion { Unknown, V1, V2 }

public static class GameVersion
{
    public const long SizeV1 = 66016;   // Original (carpeta Original del proyecto)
    public const long SizeV2 = 68976;   // otra version (TMP\Files_otra_version)

    // Solo V1 USA (decision del usuario, 2026-12-26). V2 (UK, otra build) queda con su infraestructura (LoadZx/LoadMus + ZxV2Map/MusV2Map, docs/19) pero el Launcher la rechaza.
    public const long BottleUsSize = 4391;   // bottle.xun de la variante USA (la UK pesa 3284; observed)
    public static bool Supported(ZxVersion v) => v == ZxVersion.V1;

    public static ZxVersion FromSize(long size) => size switch { SizeV1 => ZxVersion.V1, SizeV2 => ZxVersion.V2, _ => ZxVersion.Unknown };
    public static ZxVersion Detect(string dir) => FromSize(new FileInfo(Path.Combine(dir, "zx.bum")).Length);

    // Version de la carpeta de juego en uso (la fija GameFiles al validar/resolver).
    public static ZxVersion Current { get; set; } = ZxVersion.V1;

    // Lee zx.bum y devuelve una imagen con el diseno de direcciones de V1 (el que usa todo el port). V1: identica; V2: se reordena con ZxV2Map
    // (tramos alineados V1->V2 + bytes de operandos corregidos). Cabecera MZ de 0x200 bytes sin cambios.
    public static byte[] LoadZx(string path)
    {
        byte[] raw = File.ReadAllBytes(path);
        if (FromSize(raw.Length) != ZxVersion.V2) return raw;
        Current = ZxVersion.V2;
        return Remap(raw, ZxV2Map.ImageLen, ZxV2Map.Runs, ZxV2Map.Fixups);
    }

    public const long MusSizeV2 = 16423;   // mus.bum de V2 (V1: 16225, observed)

    // mus.bum: mismo esquema que zx.bum (MusDriver usa direcciones de V1).
    public static byte[] LoadMus(string path)
    {
        byte[] raw = File.ReadAllBytes(path);
        return raw.Length == MusSizeV2 ? Remap(raw, MusV2Map.ImageLen, MusV2Map.Runs, MusV2Map.Fixups) : raw;
    }

    static byte[] Remap(byte[] raw, int imageLen, int[] r, int[] f)
    {
        const int H = 0x200;
        byte[] v1 = new byte[H + imageLen];
        Array.Copy(raw, v1, H);
        for (int k = 0; k < r.Length; k += 3)
            for (int p = r[k]; p < r[k + 1]; p++)
            {
                int q = p + r[k + 2];
                if (q >= 0 && q + H < raw.Length) v1[H + p] = raw[H + q];
            }
        for (int k = 0; k < f.Length; k += 2) v1[H + f[k]] = (byte)f[k + 1];
        return v1;
    }
}
