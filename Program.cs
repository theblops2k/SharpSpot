using System.Numerics;
using Raylib_cs;

namespace CoolSpotPort;

public static class Program
{
    public const int ScreenWidth = 320;
    public const int ScreenHeight = 200;
    public const int DisplayScale = 3;
    // Rectangulo de contenido (RemoveBorders): origen/tamano en pixeles virtuales; fuente (textura invertida) y destino en ventana.
    static (int X, int Y, int W, int H) _content = (0, 0, ScreenWidth, ScreenHeight);
    static Rectangle SrcRect => new Rectangle(_content.X, ScreenHeight - _content.Y - _content.H, _content.W, -_content.H);
    // Destino en ventana: NO = ventana de contenido x DisplayScale; ORIGINAL y WIDESCREEN = area 4:3 del monitor DOS original centrada (franjas negras a los lados).
    // WIDESCREEN: el gameplay empieza en x = (x original) - ancho de la franja izquierda (= x 0 de la ventana) y el mundo se extiende a la derecha hasta cubrir el ancho: ver WideExtra / WideDst (sin estirar; mas columnas, mismo alto y misma escala).
    static FullscreenMode _fs = FullscreenMode.No;
    static Rectangle DstRect
    {
        get
        {
            int cw = _content.W * DisplayScale, ch = _content.H * DisplayScale;
            if (_fs == FullscreenMode.No) return new Rectangle(0, 0, cw, ch);
            float sw = Raylib.GetScreenWidth(), sh = Raylib.GetScreenHeight();
            float w = Math.Min(sw, sh * 4f / 3f), h = w * 3f / 4f;
            return new Rectangle((int)((sw - w) / 2), (int)((sh - h) / 2), (int)w, (int)h);
        }
    }
    // WIDESCREEN: pixeles virtuales extra a CADA lado del contenido para cubrir el ancho de la ventana con la misma escala que el area 4:3
    // Formula general (cualquier ancho): barra lateral (px de pantalla) = (anchoPantalla - anchoOriginal) / 2, con anchoPantalla = Raylib.GetScreenWidth() y anchoOriginal = DstRect.Width (area 4:3 en px de pantalla).
    // En px virtuales: e = barra / escala (escala x = DstRect.Width / content.W); extra = ceil(e). 0 fuera de WIDESCREEN o si la ventana es mas estrecha que 4:3.
    static float SideBarScreen() => (Raylib.GetScreenWidth() - DstRect.Width) / 2f;
    static float SideBarVirtual() => SideBarScreen() / (DstRect.Width / _content.W);
    internal static int WideExtra()
    {
        if (_fs != FullscreenMode.Widescreen) return 0;
        return Math.Max(0, (int)Math.Ceiling(SideBarVirtual() - 1e-3f));
    }
    // Textura ancha del juego (320 + 2e) x 200: el area original queda en x = 0..320 y las 2e columnas extra a la derecha; solo el gameplay dibuja en ella (resto de pantallas: 4:3 con franjas).
    static RenderTexture2D _wideTarget; static int _wideE; static bool _lastPresentedWide;
    static bool IsWide(Texture2D tex) => _wideE > 0 && _fs == FullscreenMode.Widescreen && _wideTarget.Texture.Id != 0 && tex.Id == _wideTarget.Texture.Id;
    static void EnsureWideTarget(int e)
    {
        if (_wideTarget.Texture.Id != 0 && _wideE == e) return;
        if (_wideTarget.Texture.Id != 0) Raylib.UnloadRenderTexture(_wideTarget);
        _wideTarget = Raylib.LoadRenderTexture(ScreenWidth + 2 * e, ScreenHeight); _wideE = e;
        Raylib.SetTextureFilter(_wideTarget.Texture, TextureFilter.Point);
    }
    // Origen/destino de la textura ancha: mismo recorte vertical y escala que el 4:3, ensanchado e pixeles virtuales a cada lado.
    // La primera columna de la fuente (_content.X = primera columna que dibuja ORIGINAL) queda EXACTAMENTE en x=0 de la ventana: x_wide = x_original - DstRect.X (ancho de la franja izquierda);
    // el exceso (< 2 px virtuales) se recorta por la derecha.
    static Rectangle WideSrc(int e) => new Rectangle(_content.X, ScreenHeight - _content.Y - _content.H, _content.W + 2 * e, -_content.H);
    static Rectangle WideDst(int e)
    {
        var d = DstRect; float sx = d.Width / _content.W;
        return new Rectangle(0, d.Y, (int)Math.Round((_content.W + 2 * e) * sx), d.Height);
    }
    // Pantalla completa sin bordes (ToggleBorderlessWindowed): no cambia el modo de video y se revierte a la ventana anterior.
    static void ApplyFullscreen(FullscreenMode m)
    {
        bool want = m != FullscreenMode.No, isFs = Raylib.IsWindowState(ConfigFlags.BorderlessWindowMode);
        if (want != isFs) Raylib.ToggleBorderlessWindowed();
        _fs = m;
        if (!want) Raylib.SetWindowSize(_content.W * DisplayScale, _content.H * DisplayScale);
    }
    // Presentacion final (menu Tab > Graphics > Filters): textura del juego -> ventana. Bilinear = filtro de textura de raylib; Sharp Bilinear y Vibrance = shader propio
    // (un solo programa, uniformes sharpScale/vibrance); Scanlines = rectangulos oscuros sobre el resultado. XBR, Scale3x y FSR = shader ScalerFs (ver abajo).
    const string PostFs = @"#version 330
in vec2 fragTexCoord; in vec4 fragColor;
uniform sampler2D texture0; uniform vec4 colDiffuse;
uniform vec2 texSize; uniform float sharpScale; uniform float vibrance;
out vec4 finalColor;
void main()
{
    vec2 uv = fragTexCoord;
    if (sharpScale > 0.0)
    {
        vec2 texel = uv * texSize;
        float s = max(sharpScale, 1.0);
        float rr = 0.5 - 0.5 / s;
        vec2 cd = fract(texel) - 0.5;
        vec2 f = (cd - clamp(cd, -rr, rr)) * s + 0.5;
        uv = (floor(texel) + f) / texSize;
    }
    vec4 c = texture(texture0, uv) * colDiffuse * fragColor;
    if (vibrance > 0.0)
    {
        float mx = max(c.r, max(c.g, c.b)), mn = min(c.r, min(c.g, c.b));
        float l = dot(c.rgb, vec3(0.299, 0.587, 0.114));
        c.rgb = clamp(mix(vec3(l), c.rgb, 1.0 + vibrance * (1.0 - (mx - mn))), 0.0, 1.0);
    }
    finalColor = c;
}";
    // Filtros de escalado/pixel art (XBR, Scale3x, FSR): un segundo programa GLSL 330 (no toca PostFs). Lee la textura con texelFetch (vecinos fijados al rectangulo de contenido,
    // asi RemoveBorders no mezcla el borde recortado) y aplica Vibrance al final (el grupo Effects sigue siendo independiente).
    //  mode 1 = xBR lv2 (Hyllian, 2x: 4 esquinas, 21 vecinos, distancia por luma ponderada 48*(.299,.587,.114), fx/fx_left/fx_up con los coeficientes de xbr-lv2 noblend)
    //  mode 2 = Scale3x (AdvMAME3x, 9 subpixeles por pixel fuente; igualdad exacta de color)
    //  mode 3 = FSR 1.0: EASU (AMD FidelityFX, 12 taps con direccion/lobulo adaptativos y clamp min/max de los 4 vecinos) + RCAS (nitidez, limite 0.1875, 0.2 stops);
    //           RCAS se evalua en linea (EASU en 5 posiciones: centro y +-1 pixel de salida) para quedarse en un solo paso de presentacion.
    // Si el shader no compila (IsShaderValid false) se informa por consola y el filtro queda sin efecto. Prioridad: Pixel art (XBR/Scale3x) sobre FSR si ambos estan activos.
    const string ScalerFs = @"#version 330
in vec2 fragTexCoord; in vec4 fragColor;
uniform sampler2D texture0; uniform vec4 colDiffuse;
uniform vec2 texSize; uniform vec4 bounds; uniform vec2 outScale; uniform int mode; uniform float vibrance;
out vec4 finalColor;
vec3 T(ivec2 q)
{
    q = clamp(q, ivec2(bounds.xy), ivec2(bounds.zw) - 1);
    return texelFetch(texture0, ivec2(q.x, int(texSize.y) - 1 - q.y), 0).rgb;
}
// ---- xBR lv2 ----
float LUM(vec3 c) { return dot(c, vec3(14.352, 28.176, 5.472)); }
ivec2 rot(ivec2 o, int k) { for (int i = 0; i < k; i++) o = ivec2(o.y, -o.x); return o; }
float WD(float a, float b, float c, float d, float e, float f, float g, float h)
{ return abs(a - b) + abs(a - c) + abs(d - e) + abs(d - f) + 4.0 * abs(g - h); }
vec3 xbr(ivec2 ip, vec2 fp)
{
    const vec4 Ao = vec4(1.0, -1.0, -1.0, 1.0), Bo = vec4(1.0, 1.0, -1.0, -1.0), Co = vec4(1.5, 0.5, -0.5, 0.5);
    const vec4 Ax = vec4(1.0, -1.0, -1.0, 1.0), Bx = vec4(0.5, 2.0, -0.5, -2.0), Cx = vec4(1.0, 1.0, -0.5, 0.0);
    const vec4 Ay = vec4(1.0, -1.0, -1.0, 1.0), By = vec4(2.0, 0.5, -2.0, -0.5), Cy = vec4(2.0, 0.0, -1.0, 0.5);
    const float coef = 2.0;
    vec3 E = T(ip); float e = LUM(E);
    vec3 res = E;
    for (int k = 0; k < 4; k++)
    {
        vec3 Fc = T(ip + rot(ivec2(1, 0), k)), Hc = T(ip + rot(ivec2(0, 1), k));
        float b = LUM(T(ip + rot(ivec2(0, -1), k))), c = LUM(T(ip + rot(ivec2(1, -1), k))), d = LUM(T(ip + rot(ivec2(-1, 0), k)));
        float f = LUM(Fc), g = LUM(T(ip + rot(ivec2(-1, 1), k))), h = LUM(Hc), i = LUM(T(ip + rot(ivec2(1, 1), k)));
        float i4 = LUM(T(ip + rot(ivec2(2, 1), k))), i5 = LUM(T(ip + rot(ivec2(1, 2), k)));
        float h5 = LUM(T(ip + rot(ivec2(0, 2), k))), f4 = LUM(T(ip + rot(ivec2(2, 0), k)));
        bool fx      = Ao[k] * fp.y + Bo[k] * fp.x > Co[k];
        bool fx_left = Ax[k] * fp.y + Bx[k] * fp.x > Cx[k];
        bool fx_up   = Ay[k] * fp.y + By[k] * fp.x > Cy[k];
        bool lv1 = (e != f) && (e != h);
        bool lv2l = (e != g) && (d != g);
        bool lv2u = (e != c) && (b != c);
        bool edr = (WD(e, c, g, i, h5, f4, h, f) < WD(h, d, i5, e, i4, b, f, i)) && lv1;
        bool edr_left = (coef * abs(f - g) <= abs(h - c)) && lv2l;
        bool edr_up = (abs(f - g) >= coef * abs(h - c)) && lv2u;
        bool nc = edr && (fx || (edr_left && fx_left) || (edr_up && fx_up));
        bool px = abs(e - f) <= abs(e - h);
        if (nc) res = px ? Fc : Hc;
    }
    return res;
}
// ---- Scale3x (AdvMAME3x) ----
bool eq(vec3 a, vec3 b) { return all(equal(a, b)); }
vec3 scale3x(ivec2 ip, vec2 fp)
{
    vec3 A = T(ip + ivec2(-1, -1)), B = T(ip + ivec2(0, -1)), C = T(ip + ivec2(1, -1));
    vec3 D = T(ip + ivec2(-1, 0)),  E = T(ip),                F = T(ip + ivec2(1, 0));
    vec3 G = T(ip + ivec2(-1, 1)),  H = T(ip + ivec2(0, 1)), I = T(ip + ivec2(1, 1));
    bool bd = eq(B, D), bf = eq(B, F), dh = eq(D, H), hf = eq(H, F);
    bool c0 = bd && !bf && !dh, c2 = bf && !bd && !hf, c6 = dh && !bd && !hf, c8 = hf && !dh && !bf;
    ivec2 s = ivec2(min(floor(fp * 3.0), vec2(2.0)));
    int n = s.y * 3 + s.x;
    if (n == 0) return c0 ? D : E;
    if (n == 1) return ((c0 && !eq(E, C)) || (c2 && !eq(E, A))) ? B : E;
    if (n == 2) return c2 ? F : E;
    if (n == 3) return ((c0 && !eq(E, G)) || (c6 && !eq(E, A))) ? D : E;
    if (n == 4) return E;
    if (n == 5) return ((c2 && !eq(E, I)) || (c8 && !eq(E, C))) ? F : E;
    if (n == 6) return c6 ? D : E;
    if (n == 7) return ((c6 && !eq(E, I)) || (c8 && !eq(E, G))) ? H : E;
    return c8 ? F : E;
}
// ---- FSR 1.0: EASU + RCAS ----
float Lm(vec3 c) { return c.b * 0.5 + (c.r * 0.5 + c.g); }
void easuTap(inout vec3 aC, inout float aW, vec2 off, vec2 dir, vec2 len, float lob, float clp, vec3 c)
{
    vec2 v = vec2(off.x * dir.x + off.y * dir.y, off.x * (-dir.y) + off.y * dir.x) * len;
    float d2 = min(v.x * v.x + v.y * v.y, clp);
    float wB = 0.4 * d2 - 1.0, wA = lob * d2 - 1.0;
    wB *= wB; wA *= wA;
    wB = 1.5625 * wB - 0.5625;
    float w = wB * wA;
    aC += c * w; aW += w;
}
void easuSet(inout vec2 dir, inout float len, float w, float lA, float lB, float lC, float lD, float lE)
{
    float lenX = max(abs(lD - lC), abs(lC - lB)), dirX = lD - lB;
    dir.x += dirX * w;
    lenX = clamp(abs(dirX) / max(lenX, 1e-6), 0.0, 1.0); lenX *= lenX; len += lenX * w;
    float lenY = max(abs(lE - lC), abs(lC - lA)), dirY = lE - lA;
    dir.y += dirY * w;
    lenY = clamp(abs(dirY) / max(lenY, 1e-6), 0.0, 1.0); lenY *= lenY; len += lenY * w;
}
vec3 easu(vec2 p)
{
    vec2 pp = p - 0.5; vec2 fl = floor(pp); pp -= fl; ivec2 q = ivec2(fl);
    vec3 b = T(q + ivec2(0, -1)), c = T(q + ivec2(1, -1)), e = T(q + ivec2(-1, 0)), f = T(q), g = T(q + ivec2(1, 0)), h = T(q + ivec2(2, 0));
    vec3 i = T(q + ivec2(-1, 1)), j = T(q + ivec2(0, 1)), k = T(q + ivec2(1, 1)), l = T(q + ivec2(2, 1)), n = T(q + ivec2(0, 2)), o = T(q + ivec2(1, 2));
    float bL = Lm(b), cL = Lm(c), eL = Lm(e), fL = Lm(f), gL = Lm(g), hL = Lm(h), iL = Lm(i), jL = Lm(j), kL = Lm(k), lL = Lm(l), nL = Lm(n), oL = Lm(o);
    vec2 dir = vec2(0.0); float len = 0.0;
    easuSet(dir, len, (1.0 - pp.x) * (1.0 - pp.y), bL, eL, fL, gL, jL);
    easuSet(dir, len, pp.x * (1.0 - pp.y), cL, fL, gL, hL, kL);
    easuSet(dir, len, (1.0 - pp.x) * pp.y, fL, iL, jL, kL, nL);
    easuSet(dir, len, pp.x * pp.y, gL, jL, kL, lL, oL);
    vec2 dir2 = dir * dir; float dirR = dir2.x + dir2.y;
    bool zro = dirR < (1.0 / 32768.0);
    dirR = inversesqrt(max(dirR, 1e-9)); dirR = zro ? 1.0 : dirR; dir.x = zro ? 1.0 : dir.x; dir *= vec2(dirR);
    len = len * 0.5; len *= len;
    float stretch = (dir.x * dir.x + dir.y * dir.y) / max(abs(dir.x), abs(dir.y));
    vec2 len2 = vec2(1.0 + (stretch - 1.0) * len, 1.0 - 0.5 * len);
    float lob = 0.5 + ((0.25 - 0.04) - 0.5) * len, clp = 1.0 / lob;
    vec3 min4 = min(min(f, g), min(j, k)), max4 = max(max(f, g), max(j, k));
    vec3 aC = vec3(0.0); float aW = 0.0;
    easuTap(aC, aW, vec2( 0.0, -1.0) - pp, dir, len2, lob, clp, b);
    easuTap(aC, aW, vec2( 1.0, -1.0) - pp, dir, len2, lob, clp, c);
    easuTap(aC, aW, vec2(-1.0,  1.0) - pp, dir, len2, lob, clp, i);
    easuTap(aC, aW, vec2( 0.0,  1.0) - pp, dir, len2, lob, clp, j);
    easuTap(aC, aW, vec2( 0.0,  0.0) - pp, dir, len2, lob, clp, f);
    easuTap(aC, aW, vec2(-1.0,  0.0) - pp, dir, len2, lob, clp, e);
    easuTap(aC, aW, vec2( 1.0,  1.0) - pp, dir, len2, lob, clp, k);
    easuTap(aC, aW, vec2( 2.0,  1.0) - pp, dir, len2, lob, clp, l);
    easuTap(aC, aW, vec2( 2.0,  0.0) - pp, dir, len2, lob, clp, h);
    easuTap(aC, aW, vec2( 1.0,  0.0) - pp, dir, len2, lob, clp, g);
    easuTap(aC, aW, vec2( 1.0,  2.0) - pp, dir, len2, lob, clp, o);
    easuTap(aC, aW, vec2( 0.0,  2.0) - pp, dir, len2, lob, clp, n);
    return min(max4, max(min4, aC / aW));
}
vec3 fsr(vec2 p)
{
    vec2 s = 1.0 / outScale;
    vec3 e = easu(p), b = easu(p + vec2(0.0, -s.y)), d = easu(p + vec2(-s.x, 0.0)), f = easu(p + vec2(s.x, 0.0)), h = easu(p + vec2(0.0, s.y));
    vec3 mn4 = min(min(b, d), min(f, h)), mx4 = max(max(b, d), max(f, h));
    vec3 hitMin = min(mn4, e) / (4.0 * max(mx4, vec3(1e-4)));
    vec3 hitMax = (vec3(1.0) - max(mx4, e)) / min(4.0 * mn4 - vec3(4.0), vec3(-1e-4));
    vec3 lobeRGB = max(-hitMin, hitMax);
    float lobe = max(-0.1875, min(min(lobeRGB.r, min(lobeRGB.g, lobeRGB.b)), 0.0)) * exp2(-0.2);
    return clamp((lobe * (b + d + f + h) + e) / (4.0 * lobe + 1.0), 0.0, 1.0);
}
void main()
{
    vec2 p = vec2(fragTexCoord.x * texSize.x, (1.0 - fragTexCoord.y) * texSize.y);
    p = clamp(p, bounds.xy, bounds.zw - 0.001);
    ivec2 ip = ivec2(floor(p)); vec2 fp = p - floor(p);
    vec3 rgb;
    if (mode == 1) rgb = xbr(ip, fp);
    else if (mode == 2) rgb = scale3x(ip, fp);
    else rgb = fsr(p);
    vec4 c = vec4(rgb, 1.0) * colDiffuse * fragColor;
    if (vibrance > 0.0)
    {
        float mx = max(c.r, max(c.g, c.b)), mn = min(c.r, min(c.g, c.b));
        float l = dot(c.rgb, vec3(0.299, 0.587, 0.114));
        c.rgb = clamp(mix(vec3(l), c.rgb, 1.0 + vibrance * (1.0 - (mx - mn))), 0.0, 1.0);
    }
    finalColor = c;
}";
    static Shader _scaler; static bool _scalerTried, _scalerOk; static int _slTexSize, _slBounds, _slOutScale, _slMode, _slVib;
    static Shader _post; static bool _postLoaded; static int _locTexSize, _locSharp, _locVib;
    public const float VibranceAmount = 0.6f;
    static unsafe void Present(Texture2D tex, Color tint)
    {
        var gc = GameConfig.Current;
        bool wide = IsWide(tex); int we = wide ? _wideE : 0; _lastPresentedWide = wide;
        var d = wide ? WideDst(we) : DstRect; var srcR = wide ? WideSrc(we) : SrcRect; int srcW = _content.W + 2 * we;
        bool sharp = gc.FilterScaling == FilterScaling.SharpBilinear, vib = gc.FilterEffects == FilterEffects.Vibrance;
        int pm = gc.FilterPixelArt == FilterPixelArt.XBR ? 1 : gc.FilterPixelArt == FilterPixelArt.Scale3x ? 2 : gc.FilterScaling == FilterScaling.FSR ? 3 : 0;
        if (pm > 0 && !_scalerTried)
        {
            _scalerTried = true; _scaler = Raylib.LoadShaderFromMemory(null, ScalerFs); _scalerOk = Raylib.IsShaderValid(_scaler);
            if (!_scalerOk) Console.WriteLine("ERROR: ScalerFs (XBR/Scale3x/FSR) no compilo; filtros de escalado sin efecto");
            else { _slTexSize = Raylib.GetShaderLocation(_scaler, "texSize"); _slBounds = Raylib.GetShaderLocation(_scaler, "bounds"); _slOutScale = Raylib.GetShaderLocation(_scaler, "outScale"); _slMode = Raylib.GetShaderLocation(_scaler, "mode"); _slVib = Raylib.GetShaderLocation(_scaler, "vibrance"); }
        }
        if (pm > 0 && _scalerOk)
        {
            Raylib.SetTextureFilter(tex, TextureFilter.Point);
            float* ts = stackalloc float[2]; ts[0] = tex.Width; ts[1] = tex.Height;
            float* bd = stackalloc float[4]; bd[0] = _content.X; bd[1] = _content.Y; bd[2] = _content.X + srcW; bd[3] = _content.Y + _content.H;
            float* os = stackalloc float[2]; os[0] = d.Width / srcW; os[1] = d.Height / _content.H;
            int md = pm; float vb2 = vib ? VibranceAmount : 0f;
            Raylib.SetShaderValue(_scaler, _slTexSize, ts, ShaderUniformDataType.Vec2);
            Raylib.SetShaderValue(_scaler, _slBounds, bd, ShaderUniformDataType.Vec4);
            Raylib.SetShaderValue(_scaler, _slOutScale, os, ShaderUniformDataType.Vec2);
            Raylib.SetShaderValue(_scaler, _slMode, &md, ShaderUniformDataType.Int);
            Raylib.SetShaderValue(_scaler, _slVib, &vb2, ShaderUniformDataType.Float);
            Raylib.BeginShaderMode(_scaler);
            Raylib.DrawTexturePro(tex, srcR, d, Vector2.Zero, 0f, tint);
            Raylib.EndShaderMode();
            PresentScanlines(gc, d);
            return;
        }
        Raylib.SetTextureFilter(tex, gc.FilterScaling == FilterScaling.Bilinear || sharp ? TextureFilter.Bilinear : TextureFilter.Point);
        bool useShader = sharp || vib;
        if (useShader && !_postLoaded)
        {
            _post = Raylib.LoadShaderFromMemory(null, PostFs); _postLoaded = true;
            _locTexSize = Raylib.GetShaderLocation(_post, "texSize"); _locSharp = Raylib.GetShaderLocation(_post, "sharpScale"); _locVib = Raylib.GetShaderLocation(_post, "vibrance");
        }
        if (useShader && Raylib.IsShaderValid(_post))
        {
            float* ts = stackalloc float[2]; ts[0] = tex.Width; ts[1] = tex.Height;
            float sc = sharp ? d.Width / srcW : 0f, vb = vib ? VibranceAmount : 0f;
            Raylib.SetShaderValue(_post, _locTexSize, ts, ShaderUniformDataType.Vec2);
            Raylib.SetShaderValue(_post, _locSharp, &sc, ShaderUniformDataType.Float);
            Raylib.SetShaderValue(_post, _locVib, &vb, ShaderUniformDataType.Float);
            Raylib.BeginShaderMode(_post);
            Raylib.DrawTexturePro(tex, srcR, d, Vector2.Zero, 0f, tint);
            Raylib.EndShaderMode();
        }
        else Raylib.DrawTexturePro(tex, srcR, d, Vector2.Zero, 0f, tint);
        PresentScanlines(gc, d);
    }
    static void PresentScanlines(GameConfig gc, Rectangle d)
    {
        if (gc.FilterEffects == FilterEffects.Scanlines)
        {
            float rh = d.Height / _content.H;
            for (int y = 0; y < _content.H; y++)
            {
                int y0 = (int)Math.Round(y * rh + rh * 0.6f), y1 = (int)Math.Round((y + 1) * rh);
                if (y1 > y0) Raylib.DrawRectangle((int)d.X, (int)d.Y + y0, (int)d.Width, y1 - y0, new Color(0, 0, 0, 110));
            }
        }
    }
    // RemoveBorders aplicado al instante (menu Tab): recalcula el rectangulo de contenido y, en ventana, el tamano de la ventana.
    static void ApplyRemoveBorders(bool on)
    {
        _content = GameConfig.ContentRect(on);
        if (_fs == FullscreenMode.No) Raylib.SetWindowSize(_content.W * DisplayScale, _content.H * DisplayScale);
    }
    // Contador de fps (Config.cfg ShowFps): fuente del juego, esquina superior izquierda del contenido, en espacio de ventana.
    static int _fpsShown; static string _originalDir = "";
    static void EnsureMenuFont() { menuBg ??= new MenuBackground(_originalDir); menuFont ??= new MenuFont(_originalDir, menuBg.Palette); }
    static void DrawFpsCounter()
    {
        if (!GameConfig.Current.ShowFps || _fpsShown <= 0) return;
        EnsureMenuFont();
        var d = DstRect; int sc = Math.Max(1, (int)Math.Round(d.Width / (_content.W * 3f) * 2));
        string t = _fpsShown.ToString(); int x = _fs == FullscreenMode.Widescreen ? 0 : (int)d.X, y = (int)d.Y + 4 * sc;
        menuFont!.PrintPx(x + sc, y + sc, t, 0, Color.Black, sc);
        menuFont.PrintPx(x, y, t, 0, Color.White, sc);
    }
    // Captura (ya volteada): recorta al contenido y escala a la ventana.
    static unsafe Color[] ImagePixels(Image img)
    {
        Color* p = Raylib.LoadImageColors(img); var a = new Color[img.Width * img.Height];
        for (int i = 0; i < a.Length; i++) a[i] = p[i];
        Raylib.UnloadImageColors(p); return a;
    }
    static unsafe void UpdateTextureColors(Texture2D tex, Color[] px) { fixed (Color* pp = px) Raylib.UpdateTexture(tex, pp); }

    static string? _presentShot;
    // Arranque con la ventana oculta (FLAG_WINDOW_HIDDEN): se muestra tras el primer EndDrawing con contenido, para evitar el parpadeo en blanco.
    static bool _hiddenPending;
    internal static void RevealWindow() { if (!_hiddenPending) return; _hiddenPending = false; Raylib.ClearWindowState(ConfigFlags.HiddenWindow); }
    static void PresentShot() { if (_presentShot == null) return; Rlgl.DrawRenderBatchActive(); Image sc = Raylib.LoadImageFromScreen(); Raylib.ExportImage(sc, _presentShot); Raylib.UnloadImage(sc); }
    static void FinishCapture(ref Image cap)
    {
        Raylib.ImageCrop(ref cap, new Rectangle(_content.X, _content.Y, _content.W, _content.H));
        Raylib.ImageResizeNN(ref cap, _content.W * DisplayScale, _content.H * DisplayScale);
    }
    public const double TickStep = 3.0 / 70.0;
    // La cadencia de animación del jugador NO es fija: la deriva el script (72DD: W2A -= cs:[4203] por paso; [4203]=2 en juego, 3 en muerte).
    public static bool DumpEntries;
    public static int? CamOverrideX, CamOverrideY;   // --camx/--camy: fija la camara (solo depuracion; no altera la logica de juego)
    public static bool DemoEntities;                 // --demo-entities: spawnea la lista cs:[7C86] (pantalla LEVEL COMPLETED) para verificar la cola de sprites
    // Cámara fija de prueba: deja al jugador (124,751) visible en pantalla.
    public const int CameraX = 0;
    public const int CameraY = 651;

    // Prueba sintetica (sin ventana ni mando): clasificacion de nombres y ciclo crear/leer/guardar de Controller.cfg en TMP\.
    // Prueba sintetica de la maquina de estados del menu (sin teclado): pulsos arriba/abajo/activar -> fila y pantalla.
    static int TestMenuNav()
    {
        int fails = 0;
        void Chk(string n, bool ok) { Console.WriteLine((ok ? "OK   " : "FAIL ") + n); if (!ok) fails++; }
        var m = new Menu(0);
        Chk("inicio Main fila 0", m.Current == Menu.Screen.Main && m.Row == 0);
        m.Nav(false, true, false); Chk("abajo -> fila 1", m.Row == 1);
        m.Nav(false, true, false); Chk("abajo -> fila 2", m.Row == 2);
        m.Nav(false, true, false); Chk("abajo en ultima fila se queda en 2", m.Row == 2);
        m.Nav(true, false, false); Chk("arriba -> fila 1", m.Row == 1);
        m.Nav(false, false, true); Chk("activar fila 1 -> Options fila 0", m.Current == Menu.Screen.Options && m.Row == 0 && !m.StartGame);
        Chk("Options: filas visibles (redefine keys y controls ocultas)", m.Rows == 4 && Menu.VisibleOptionRows.SequenceEqual(new[] { 1, 3, 4, 5 }));
        for (int i = 0; i < 7; i++) m.Nav(false, true, false);
        Chk("abajo x7 en Options -> ultima fila (3 = exit)", m.Row == 3);
        m.Nav(false, false, true); Chk("activar exit -> Main fila 0", m.Current == Menu.Screen.Main && m.Row == 0);
        m.Nav(false, false, true); Chk("activar fila 0 -> StartGame", m.StartGame);
        var m2 = new Menu(0); m2.Nav(false, true, false); m2.Nav(false, true, false); m2.Nav(false, false, true);
        Chk("activar fila 2 -> ExitToDos", m2.ExitToDos);
        var m3 = new Menu(0); m3.Nav(false, true, false); bool c3 = m3.Nav(true, true, true);
        Chk("activar consume up/down del mismo fotograma (Main f1 -> Options f0)", c3 && m3.Current == Menu.Screen.Options && m3.Row == 0);
        bool c4 = m3.Nav(true, false, false); Chk("sin activar no consume", !c4);
        // Options: cada fila activa una sola vez por pulsacion, sin arrastrar a otra
        m3.Row = 0; int d0 = m3.Difficulty; m3.Nav(false, true, true); Chk("difficulty: cambia 1 vez, fila no se mueve", m3.Difficulty == (d0 + 1) % 3 && m3.Row == 0);
        m3.Row = 1; bool mu = m3.MusicOn; m3.Nav(false, true, true); Chk("music: alterna 1 vez, fila no se mueve", m3.MusicOn != mu && m3.Row == 1);
        m3.Row = 2; bool sf = m3.SfxOn; m3.Nav(false, true, true); Chk("sfx: alterna 1 vez, fila no se mueve", m3.SfxOn != sf && m3.Row == 2);
        m3.ActivateOption(0); Chk("redefine keys (oculta; codigo conservado, sin mando): abre Redef", m3.Redef != null && m3.JoyRedef == null);
        // JoyRedefiner (logica pura): boton que llega al abrir se ignora; tras soltar, dos botones distintos completan
        var cf = new ControllerConfig(); var jr = new JoyRedefiner(cf);
        Chk("jr: fotograma de apertura con boton 7 ignorado", !jr.Tick(true, 7) && jr.Index == 0);
        Chk("jr: boton aun mantenido -> ignorado", !jr.Tick(true, 0) && !jr.Tick(true, 7) && jr.Index == 0);
        Chk("jr: soltado (sin boton) no registra", !jr.Tick(false, 0) && jr.Index == 0);
        Chk("jr: boton 7 -> fire", jr.Tick(false, 7) && jr.Index == 1 && (int)cf.PadFire == 7);
        Chk("jr: mismo boton rechazado en jump", !jr.Tick(true, 7) && jr.Index == 1);
        Chk("jr: boton 8 -> jump, Done", jr.Tick(true, 8) && jr.Done && (int)cf.PadJump == 8);
        Console.WriteLine(fails == 0 ? "MENU-NAV PASS" : "MENU-NAV FAIL " + fails);
        return fails;
    }

    static void TestController()
    {
        int bad = 0;
        void Chk(string n, PadType exp) { var g = ControllerConfig.Detect(n); if (g != exp) { bad++; } Console.WriteLine($"{(g == exp ? "ok " : "FAIL")} \"{n}\" -> {ControllerConfig.Label(g)}"); }
        Chk("Sony Interactive Entertainment Wireless Controller", PadType.Sony); Chk("PS4 Controller", PadType.Sony); Chk("DualSense", PadType.Sony); Chk("054c:09cc", PadType.Sony);
        Chk("Xbox 360 Controller", PadType.Microsoft); Chk("Microsoft X-Box One pad", PadType.Microsoft); Chk("XInput Gamepad", PadType.Microsoft); Chk("Generic USB Joystick", PadType.Compatible); Chk("", PadType.Compatible);
        string dir = System.IO.Path.Combine(FindProjectRoot(), "TMP"); Directory.CreateDirectory(dir);
        string p = System.IO.Path.Combine(dir, "Controller_test.cfg"); File.Delete(p);
        var c = ControllerConfig.LoadOrCreate(p);
        Console.WriteLine($"creado={File.Exists(p)} defaults={string.Join(",", c.Keys)} fire={c.PadFire} jump={c.PadJump} joy={c.UseJoystick}");
        if (!File.Exists(p) || c.Keys[0] != KeyboardKey.Left || c.Keys[4] != KeyboardKey.LeftControl || c.Keys[5] != KeyboardKey.LeftAlt || c.PadFire != GamepadButton.RightFaceLeft || c.PadJump != GamepadButton.RightFaceDown) bad++;
        c.Keys[4] = KeyboardKey.X; c.UseJoystick = true; c.JoystickIndex = 2; c.PadFire = GamepadButton.RightFaceUp; c.Save();
        var d = ControllerConfig.LoadOrCreate(p);
        Console.WriteLine($"releido fire={d.Keys[4]} joy={d.UseJoystick} idx={d.JoystickIndex} padFire={d.PadFire}");
        if (d.Keys[4] != KeyboardKey.X || !d.UseJoystick || d.JoystickIndex != 2 || d.PadFire != GamepadButton.RightFaceUp) bad++;
        Console.WriteLine("nombres: " + ControllerConfig.ButtonName(PadType.Sony, GamepadButton.RightFaceLeft) + "/" + ControllerConfig.ButtonName(PadType.Sony, GamepadButton.RightFaceDown) + " " + ControllerConfig.ButtonName(PadType.Microsoft, GamepadButton.RightFaceLeft) + "/" + ControllerConfig.ButtonName(PadType.Microsoft, GamepadButton.RightFaceDown) + " " + ControllerConfig.ButtonName(PadType.Compatible, GamepadButton.RightFaceLeft));
        // ControlMap F044: stick izquierda + disparo
        var cm = new ControlMap { UseJoystick = true, JoystickHook = () => (0xEF, true, 10, 128, 128, 128) }; cm.Step();
        Console.WriteLine($"controlmap: izq={cm.Flags[0]} der={cm.Flags[2]} disparo={cm.Flags[8]} salto={cm.Flags[10]} flanco={cm.Edge}");
        if (cm.Flags[0] != 1 || cm.Flags[2] != 0 || cm.Flags[8] != 1 || cm.Flags[10] != 0 || cm.Edge != 1) bad++;
        Console.WriteLine(bad == 0 ? "TEST OK" : $"TEST FALLO ({bad})");
    }

    public static string FindProjectRoot()
    {
        string? dir = AppContext.BaseDirectory;
        while (dir != null)
        {
            if (Directory.Exists(Path.Combine(dir, "Original"))) return dir;
            dir = Path.GetDirectoryName(dir);
        }
        throw new DirectoryNotFoundException("No se encontró la carpeta Original");
    }

    // KeyboardKey -> scancode de teclado PC (set 1); la ISR EE18 recibe make (sc) / break (sc|0x80).
    static readonly (KeyboardKey Key, byte Scan)[] ScanMap =
    {
        (KeyboardKey.Left, 0x4B), (KeyboardKey.Right, 0x4D), (KeyboardKey.Up, 0x48), (KeyboardKey.Down, 0x50),
        (KeyboardKey.LeftControl, 0x1D), (KeyboardKey.RightControl, 0x1D), (KeyboardKey.LeftAlt, 0x38), (KeyboardKey.RightAlt, 0x38),
        (KeyboardKey.C, 0x2E), (KeyboardKey.V, 0x2F), (KeyboardKey.Q, 0x10), (KeyboardKey.A, 0x1E),
        (KeyboardKey.Space, 0x39), (KeyboardKey.Enter, 0x1C),
    };

    static void FeedScanBytes(ControlMap cm, HashSet<byte> held)
    {
        foreach (byte sc in ScanMap.Select(m => m.Scan).Distinct())
        {
            bool down = ScanMap.Any(m => m.Scan == sc && Raylib.IsKeyDown(m.Key));
            if (down && held.Add(sc)) cm.OnScanByte(sc);
            else if (!down && held.Remove(sc)) cm.OnScanByte((byte)(sc | 0x80));
        }
    }

    public static int InitialDifficulty = 1;                     // cs:[41D7] inicial (observed: imagen estatica = 1)
    // Salida WinExe (sin consola al abrir el juego con doble clic). Con argumentos (--test-*, --snapshot, --perf...) se engancha a la consola del padre
    // (o crea una si no hay) para conservar la salida por consola; con handles ya redirigidos (dotnet run, pipes, archivos) se respetan tal cual.
    [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern bool AttachConsole(int pid);
    [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern bool AllocConsole();
    [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern IntPtr GetStdHandle(int n);
    [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern bool SetStdHandle(int n, IntPtr h);
    static bool ValidHandle(IntPtr h) => h != IntPtr.Zero && h != new IntPtr(-1);
    static void EnsureConsole(string[] args)
    {
        if (args.Length == 0 || !OperatingSystem.IsWindows()) return;
        const int STD_OUT = -11, STD_ERR = -12;
        if (ValidHandle(GetStdHandle(STD_OUT)) && ValidHandle(GetStdHandle(STD_ERR))) return;   // salida ya redirigida/heredada
        if (!AttachConsole(-1)) AllocConsole();                                                   // ATTACH_PARENT_PROCESS; si no hay consola padre, ventana de consola propia
        foreach (int n in new[] { STD_OUT, STD_ERR })
            if (!ValidHandle(GetStdHandle(n)))
            {
                var fs = new FileStream(new Microsoft.Win32.SafeHandles.SafeFileHandle(CreateFile("CONOUT$", 0xC0000000, 3, IntPtr.Zero, 3, 0, IntPtr.Zero), true), FileAccess.Write);
                var w = new StreamWriter(fs) { AutoFlush = true };
                if (n == STD_OUT) Console.SetOut(w); else Console.SetError(w);
            }
    }
    [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern IntPtr CreateFile(string name, uint access, uint share, IntPtr sec, uint disp, uint flags, IntPtr tmpl);
    public static void Main(string[] args)
    {
        ErrorLog.Install();
        try { MainInner(args); ErrorLog.MarkCleanExit(); }
        catch (Exception ex) { ErrorLog.Write("Excepcion en Main", ex); throw; }
    }
    static void MainInner(string[] args)
    {
        EnsureConsole(args);
        bool seedFixed = false;
        { int si = Array.IndexOf(args, "--seed"); if (si >= 0 && si + 1 < args.Length && uint.TryParse(args[si + 1], out uint sv)) { EntityUpdater.SeedFixed(sv); seedFixed = true; } }   // --seed N: semilla fija de F56D (32 bits), tests reproducibles
        if (args.Contains("--test-config")) { Environment.Exit(GameConfig.SelfTest(System.IO.Path.Combine(AppContext.BaseDirectory, "Config.cfg"))); return; }
        if (args.Contains("--test-interp")) { Environment.Exit(Interp.SelfTest()); return; }
        if (args.Contains("--test-timing")) { Environment.Exit(FixedStepper.SelfTest()); return; }
        if (args.Contains("--test-controller")) { TestController(); return; }
        if (args.Contains("--test-menu-interp")) { Environment.Exit(MenuScene.SelfTestInterp(Path.Combine(Environment.GetEnvironmentVariable("COOLSPOT_ROOT") ?? FindProjectRoot(), "Original"))); return; }
        if (args.Contains("--test-overlay")) { Environment.Exit(OptionsOverlay.SelfTest(Path.Combine(FindProjectRoot(), "TMP"))); return; }
        if (args.Contains("--test-launcher")) { Environment.Exit(Launcher.SelfTest(GameFiles.Dir, Path.Combine(FindProjectRoot(), "TMP"))); return; }
        if (args.Contains("--gen-launcher-assets")) { Environment.Exit(LauncherAssets.Generate(GameFiles.Dir, Path.Combine(FindProjectRoot(), "CoolSpotPort", "Assets"))); return; }
        if (args.Contains("--test-menu-nav")) { Environment.Exit(TestMenuNav()); return; }
        if (args.Contains("--test-assets"))   // decodifica todos los .xun/.xis, .pac y .obt de una carpeta (V1/V2): cuenta frames/bytes y errores
        {
            string dir = args[Array.IndexOf(args, "--test-assets") + 1]; int bad = 0, n = 0;
            foreach (string f in Directory.EnumerateFiles(dir).OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
            {
                string ext = Path.GetExtension(f).ToLowerInvariant(), nm = Path.GetFileName(f).ToLowerInvariant(), res;
                try
                {
                    if (ext == ".xun" || ext == ".xis") { var fr = XunSprite.Load(f); res = $"{fr.Count} frames, {fr.Count(q => q.Width <= 0 || q.Height <= 0 || q.Pixels.Length != q.Width * q.Height)} invalidos"; if (fr.Any(q => q.Width <= 0 || q.Height <= 0 || q.Pixels.Length != q.Width * q.Height)) bad++; }
                    else if (ext == ".pac") { var d = PlayerLogic.PacDecode(File.ReadAllBytes(f)); res = $"{d.Length} bytes"; }
                    else if (ext == ".obt") { var d = ObjectTable.Expand(File.ReadAllBytes(f)); res = $"{d.Length} bytes expandidos"; }
                    else continue;
                    n++; Console.WriteLine($"OK   {nm}: {res}");
                }
                catch (Exception ex) { n++; bad++; Console.WriteLine($"FALLO {nm}: {ex.GetType().Name} {ex.Message}"); }
            }
            Console.WriteLine($"{n} archivos, {bad} fallos"); Environment.Exit(bad == 0 ? 0 : 1); return;
        }
        if (args.Contains("--test-shothit")) { var h = new EntityHeap(); new EntityUpdater(File.ReadAllBytes(args[Array.IndexOf(args, "--test-shothit") + 1]), h).SelfTestShotHit(); return; }
        if (args.Contains("--test-pending-types")) { var h = new EntityHeap(); new EntityUpdater(File.ReadAllBytes(args[Array.IndexOf(args, "--test-pending-types") + 1]), h).SelfTestPendingTypes(); var gp = new GameState(args[Array.IndexOf(args, "--test-pending-types") + 1]); gp.Logic.SelfTestHit935B_934E(gp.PlayerOff); return; }
        if (args.Contains("--test-hit915b")) { var h = new EntityHeap(); new EntityUpdater(File.ReadAllBytes(args[Array.IndexOf(args, "--test-hit915b") + 1]), h).SelfTestHit915B(); return; }
        if (args.Contains("--test-hit91bf")) { var h = new EntityHeap(); new EntityUpdater(File.ReadAllBytes(args[Array.IndexOf(args, "--test-hit91bf") + 1]), h).SelfTestHit91BF(); return; }
        if (args.Contains("--test-hit9620")) { var g = new GameState(args[Array.IndexOf(args, "--test-hit9620") + 1]); g.Logic.SelfTestHit9620(g.PlayerOff); return; }
        if (args.Contains("--test-contact-level0")) { var g = new GameState(Path.Combine(Environment.GetEnvironmentVariable("COOLSPOT_ROOT") ?? FindProjectRoot(), "Original", "zx.bum")); g.Updater.SelfTestContactLevel0(g.PlayerOff); return; }
        if (args.Contains("--test-live-contact"))   // diagnostico: enemigo 86 sobre el jugador, pasos reales de GameState; imprime cajas y vidas
        {
            var g = new GameState(Path.Combine(Environment.GetEnvironmentVariable("COOLSPOT_ROOT") ?? FindProjectRoot(), "Original", "zx.bum"));
            g.Updater.Difficulty41D7 = 1; g.Logic.Reset_140A();
            ushort pl = g.PlayerOff;
            ushort px = g.Heap.Rd16(pl + 0x0E), py = g.Heap.Rd16(pl + 0x10);
            var tbl = new byte[8];
            g.Updater.SpawnObjectEntry(tbl, 0, 86, px, py);
            for (int i = 0; i < 14; i++)
            {
                g.Step(false, false, false, false, false, false);
                Console.WriteLine($"paso {i}: vidas={g.Updater.RdCs(0x41FB)} +46={g.Heap.Rd16(pl + 0x46):X} jug box +16..1C={g.Heap.Rd16(pl + 0x16):X4},{g.Heap.Rd16(pl + 0x18):X4},{g.Heap.Rd16(pl + 0x1A):X4},{g.Heap.Rd16(pl + 0x1C):X4} pos=({g.Heap.Rd16(pl + 0x0E)},{g.Heap.Rd16(pl + 0x10)})");
                ushort di = (ushort)(g.Heap.Rd16(0) & 0x7FF);
                for (int n = 1; n < g.Heap.NUsed; n++)
                {
                    ushort hd = g.Heap.Rd16(di);
                    if ((hd & 0x8000) != 0 && g.Heap.Rd16(di + 8) == 0x9649)
                        Console.WriteLine($"   blk@{di:X3} +6={g.Heap.Rd16(di + 6):X4} +8={g.Heap.Rd16(di + 8):X4} +C={g.Heap.Rd16(di + 0xC):X4} +1E={g.Heap.Rd16(di + 0x1E):X4} pos=({g.Heap.Rd16(di + 0xE)},{g.Heap.Rd16(di + 0x10)}) box={g.Heap.Rd16(di + 0x16):X4},{g.Heap.Rd16(di + 0x18):X4},{g.Heap.Rd16(di + 0x1A):X4},{g.Heap.Rd16(di + 0x1C):X4} f28={g.Heap.Rd16(di + 0x28):X4}");
                    di = (ushort)(di + (hd & 0x7FF));
                }
            }
            foreach (var st in g.Logic.Stubs) Console.WriteLine("stub: " + st);
            return;
        }
        if (args.Contains("--test-score92e8")) { var g = new GameState(args[Array.IndexOf(args, "--test-score92e8") + 1]); g.Logic.SelfTestScore92E8(g.PlayerOff); return; }
        if (args.Contains("--test-death"))   // prueba sintetica 069D: matar al jugador resta una vida y reaparece en el inicio
        {
            var g = new GameState(Path.Combine(Environment.GetEnvironmentVariable("COOLSPOT_ROOT") ?? FindProjectRoot(), "Original", "zx.bum"));
            g.Hud = new Hud(g.Updater, null!, Path.Combine(Environment.GetEnvironmentVariable("COOLSPOT_ROOT") ?? FindProjectRoot(), "Original"));
            for (int i = 0; i < 20; i++) g.Step(false, true, false, false, false, false);
            int ok = 0, fail = 0;
            void Chk(string n, bool c) { Console.WriteLine((c ? "OK   " : "FALLO ") + n); if (c) ok++; else fail++; }
            ushort sx = g.Updater.RdCs(0x41E3), sy = g.Updater.RdCs(0x41E5);
            Chk("el jugador se ha movido del inicio", (ushort)g.CurrentX != sx);
            ushort l0 = g.Updater.RdCs(0x41F9);
            g.Updater.WrCs(0x41FF, 0xFFFF);                                  // muerte (como CC6F / TakeDamage)
            g.Step(false, false, false, false, false, false);
            Chk("muerte: estado Dying (9F12), jugador con handler 9FE2 en (0x90,0x58), cam 0", g.Dying && g.DyingTimeout && g.Heap.Rd16(g.PlayerOff + 6) == 0x9FE2 && g.Heap.Rd16(g.PlayerOff + 0x0E) == 0x90 && g.Heap.Rd16(g.PlayerOff + 0x10) == 0x58 && g.Updater.Cam744 == 0);
            Chk("muerte por energia ([41DB]!=0): anim del jugador = 4D36 (9DE6) y vidas sin cambio hasta el fin", g.Heap.Rd16(g.PlayerOff + 0x26) == 0x4D36 && g.Updater.RdCs(0x41F9) == l0);
            int n1 = 0; ushort fr0 = g.Heap.Rd16(g.PlayerOff + 0x28), frN = fr0; bool frChanged = false;
            while (g.Dying && n1 < 2000) { g.Step(false, false, false, false, false, false); n1++; if (g.Heap.Rd16(g.PlayerOff + 0x28) != fr0) frChanged = true; }
            Console.WriteLine($"  animacion de muerte: {n1} pasos logicos ({n1 * 3 / 70.0:F2} s), frame inicial 0x{fr0:X}");
            Chk("muerte: la animacion dura >1 paso y termina por [41D5]!=0 (589A op19)", n1 > 1 && n1 < 2000 && !g.Dying);
            Chk("muerte: frames de la animacion avanzan", frChanged);
            Chk($"muerte por energia con vidas (4D36): 103 pasos logicos (real {n1})", n1 == 103);
            Chk($"vidas {l0} -> {g.Updater.RdCs(0x41F9)}", g.Updater.RdCs(0x41F9) == l0 - 1);
            Chk($"reaparece en el inicio ({g.CurrentX},{g.CurrentY}) esperado ({sx},{sy})", (ushort)g.CurrentX == sx && (ushort)g.CurrentY == sy);
            Chk("[41FF]=0, energia 7, GameOver=false", g.Updater.RdCs(0x41FF) == 0 && g.Updater.RdCs(0x41FB) == 7 && !g.GameOver);
            Chk("tiempo [41DB] = tiempo del nivel", g.Updater.RdCs(0x41DB) != 0);
            for (int i = 0; i < 20; i++) g.Step(false, false, false, false, false, false);   // sigue ejecutando sin excepciones
            g.Updater.WrCs(0x41DB, 0);                                       // fin de tiempo
            g.Step(false, false, false, false, false, false);
            Chk("fin de tiempo ([41DB]==0): Dying rama 9E15, anim 50F2", g.Dying && !g.DyingTimeout && g.Heap.Rd16(g.PlayerOff + 0x26) == 0x50F2);
            int n2 = 0; while (g.Dying && n2 < 2000) { g.Step(false, false, false, false, false, false); n2++; }
            Console.WriteLine($"  animacion de fin de tiempo: {n2} pasos logicos ({n2 * 3 / 70.0:F2} s)");
            Chk("fin de tiempo: la animacion termina por [41D5]!=0", n2 > 1 && n2 < 2000 && !g.Dying);
            Chk($"muerte por tiempo (589A, 9E15): 106 pasos logicos (real {n2})", n2 == 106);
            Chk($"fin de tiempo: vidas {g.Updater.RdCs(0x41F9)}", g.Updater.RdCs(0x41F9) == l0 - 2);
            g.Updater.WrCs(0x41F9, 0); g.Updater.WrCs(0x41FF, 0xFFFF);
            g.Step(false, false, false, false, false, false);
            int n3 = 0, n4 = 0; bool sawEnd = false;
            for (int i = 0; g.Dying && i < 5000; i++) { if (g.EndKind == 1) { sawEnd = true; n4++; } else n3++; g.Step(false, false, false, false, false, false); }
            Console.WriteLine($"  muerte {n3} pasos, animacion de fin de partida (9E72): {n4} pasos ({n4 * 3 / 70.0:F2} s)");
            Chk("0 vidas + muerte sin continues -> animacion de fin de partida (EndKind 1) y luego GameOver + FadeOut", sawEnd && n4 > 1 && n4 < 5000 && g.GameOver && g.FadeOut && (short)g.Updater.RdCs(0x41F9) == -1);
            var g2 = new GameState(Path.Combine(Environment.GetEnvironmentVariable("COOLSPOT_ROOT") ?? FindProjectRoot(), "Original", "zx.bum"));
            g2.Hud = new Hud(g2.Updater, null!, Path.Combine(Environment.GetEnvironmentVariable("COOLSPOT_ROOT") ?? FindProjectRoot(), "Original"));
            for (int i = 0; i < 5; i++) g2.Step(false, false, false, false, false, false);
            g2.Updater.WrCs(0x4211, 2); g2.Updater.WrCs(0x41EB, 5); g2.Updater.WrCs(0x41F9, 0); g2.Updater.WrCs(0x41FF, 0xFFFF);
            g2.Step(false, false, false, false, false, false);
            int m3 = 0, m4 = 0;
            for (int i = 0; g2.Dying && i < 5000; i++) { if (g2.EndKind == 2) m4++; else m3++; g2.Step(false, false, false, false, false, false); }
            Console.WriteLine($"  muerte {m3} pasos, pantalla de continue (4796): {m4} pasos ({m4 * 3 / 70.0:F2} s)");
            Chk($"continue: [4211] 2->{g2.Updater.RdCs(0x4211)}, vidas=3 ({g2.Updater.RdCs(0x41F9)}), sin GameOver, reaparece", m4 > 1 && m4 < 5000 && g2.Updater.RdCs(0x4211) == 1 && g2.Updater.RdCs(0x41F9) == 3 && !g2.GameOver && !g2.Dying);
            var g3 = new GameState(Path.Combine(Environment.GetEnvironmentVariable("COOLSPOT_ROOT") ?? FindProjectRoot(), "Original", "zx.bum"));
            g3.Hud = new Hud(g3.Updater, null!, Path.Combine(Environment.GetEnvironmentVariable("COOLSPOT_ROOT") ?? FindProjectRoot(), "Original"));
            for (int i = 0; i < 5; i++) g3.Step(false, false, false, false, false, false);
            g3.Updater.WrCs(0x41F9, 0); g3.Updater.WrCs(0x41FF, 0xFFFF);     // muerte por energia sin vidas: script 4DC0 (game over)
            int p3 = 0;
            while (p3 < 5000) { g3.Step(false, false, false, false, false, false); if (g3.EndKind == 1 || !g3.Dying) break; p3++; }   // solo fase de muerte 4DC0 (sin la anim de fin 9E72)
            Console.WriteLine($"  muerte por energia con [41F9]=0: {p3} pasos logicos hasta !Dying");
            Chk($"muerte por energia sin vidas (4DC0): 76 pasos logicos (real {p3})", p3 == 76);
            Console.WriteLine($"death test: {ok} OK, {fail} FALLO"); return;
        }
        if (args.Contains("--test-pause-transition"))   // pausa P / Esc (2312, 063C) y transicion por bloques (1FD2/201C): comprobaciones sin ventana
        {
            string zx = Path.Combine(Environment.GetEnvironmentVariable("COOLSPOT_ROOT") ?? FindProjectRoot(), "Original", "zx.bum"); int bad = 0;
            void Chk(string n, bool c) { Console.WriteLine((c ? "OK   " : "FALLO ") + n); if (!c) bad++; }
            var g = new GameState(zx, 0, 0);
            for (int i = 0; i < 5; i++) g.Step(false, false, false, false, false, false);
            Chk("reloj en marcha tras cargar ([14C]=1)", g.Updater.RdCs(0x14C) == 1);
            int t0 = g.Ticks; g.PausePressed = true; g.Step(false, false, false, false, false, false); g.PausePressed = false;
            Chk("P -> PausedMsg, [14C]=0, [D80]=1", g.PausedMsg && g.Updater.RdCs(0x14C) == 0 && g.Updater.RdCs(0xD80) == 1);
            int t1 = g.Ticks; g.Step(false, false, false, false, false, false);
            Chk("en pausa Step no avanza", g.Ticks == t1 && t1 == t0 + 1);
            g.ResumeFromPause();
            Chk("reanudar -> [14C]=1, [D80]=0", !g.PausedMsg && g.Updater.RdCs(0x14C) == 1 && g.Updater.RdCs(0xD80) == 0);
            g.EscDown = true; g.Step(false, false, false, false, false, false); g.EscDown = false;
            Chk("Esc -> AbortAsk", g.AbortAsk);
            g.AnswerAbort(false); Chk("otra tecla -> sigue", !g.AbortAsk && !g.GameOver);
            g.EscDown = true; g.Step(false, false, false, false, false, false); g.EscDown = false; g.AnswerAbort(true);
            Chk("Y -> GameOver + FadeOut (0674)", g.GameOver && g.FadeOut);
            var u = g.Updater; var tr = g.Trans;
            for (int rep = 0; rep < 12; rep++)
            {
                tr.Arm_1FD2(); int n = tr.N, per = tr.Ticks70PerStep; ushort d88 = u.RdCs(0xD88);
                bool okArm = (n == 9 || n == 16) && per == 64 / n && (d88 == 0 || d88 == 64 || d88 == 128) && (n == 16) == (d88 == 64);
                int seen = 0, steps = 0; var cover = new bool[288 * 160]; bool mono = true;
                while (tr.Active && steps < 40) { tr.Step_201C(); steps++; for (int y = 0; y < 160; y++) for (int x = 0; x < 288; x++) { bool r = tr.Revealed(x, y); if (cover[y * 288 + x] && !r) mono = false; if (r) cover[y * 288 + x] = true; } }
                foreach (bool b in cover) if (b) seen++;
                if (rep < 3 || !okArm || steps != n || seen != 288 * 160 || !mono) Chk($"transicion N={n} D8A={per} [D88]={d88}: {steps} pasos, cobertura {seen}/46080, monotona={mono}", okArm && steps == n && seen == 288 * 160 && mono);
            }
            Console.WriteLine(bad == 0 ? "OK" : $"{bad} fallos"); return;
        }
        if (args.Contains("--test-levelend"))   // fuerza el fin de nivel (41FD != 0, 4209 = L+1 como 9952) y comprueba que carga el siguiente (niveles 0..10)
        {
            string zx = Path.Combine(Environment.GetEnvironmentVariable("COOLSPOT_ROOT") ?? FindProjectRoot(), "Original", "zx.bum"); int bad = 0, L = 0;
            while (true)
            {
                var g = new GameState(zx, 0, L);
                for (int i = 0; i < 40; i++) g.Step(false, false, false, false, false, false);
                g.Updater.WrCs(0x4209, (ushort)(L + 1 >= 0xB ? 0 : L + 1)); if (L + 1 >= 0xB) g.Updater.WrCs(0x4213, 0xFFFF); g.Updater.WrCs(0x41FD, 0xFFFF);
                g.Step(false, false, false, false, false, false);
                int en = 0, ph = -1; var phases = new List<string>();
                while (g.Dying && en < 20000) { if (g.EndKind == 3 && g.EndPhase != ph) { ph = g.EndPhase; phases.Add($"f{ph}@{en}"); } g.Step(false, false, false, false, false, en > 40); en++; }   // bucles 9F12 de 42DB (fire para 9772)
                Console.WriteLine($"  fin de nivel {L}: {en} pasos de pantalla, fases [{string.Join(' ', phases)}], vidas={g.Updater.RdCs(0x41F9)} puntos pend.={g.Updater.RdCs(0x41DD)} [4211]={g.Updater.RdCs(0x4211)}");
                string res;
                if (g.GameOver) res = "GameOver (fin del juego, 0674)";
                else
                {
                    try { var n = new GameState(zx, 0, g.NextLevel); for (int i = 0; i < 40; i++) n.Step(false, false, false, false, false, false);
                          res = $"cargado nivel {g.NextLevel}: [41D9]={n.Updater.RdCs(0x41D9)} mapa={n.Logic.Gfx.Cols}x{n.Logic.Gfx.Rows} inicio=({n.Updater.RdCs(0x41E3)},{n.Updater.RdCs(0x41E5)}) jugador=({n.CurrentX},{n.CurrentY}) [760]={n.Updater.RdCs(0x760)}"; }
                    catch (Exception ex) { res = $"FALLO nivel {g.NextLevel}: {ex.GetType().Name} {ex.Message}"; bad++; }
                }
                Console.WriteLine($"nivel {L} completo -> NextLevel={g.NextLevel} {res}");
                if (g.GameOver || ++L > 10) break;
            }
            Console.WriteLine(bad == 0 ? "OK" : $"{bad} fallos"); return;
        }
        if (args.Contains("--test-sprites-levels"))   // 0FBF/117C: banco de sprites por nivel (niveles 0..10, un solo SpriteBank reutilizado como en el juego)
        {
            string od = Path.Combine(Environment.GetEnvironmentVariable("COOLSPOT_ROOT") ?? FindProjectRoot(), "Original"), zx = Path.Combine(od, "zx.bum"); int bad = 0;
            void Chk(string n, bool c) { Console.WriteLine((c ? "OK   " : "FALLO ") + n); if (!c) bad++; }
            var bk = new SpriteBank(od);
            int[] expect = { 611, 633, 619, 636, 644, 571, 639 };   // 571 comunes + frames de los ficheros de cs:0D05 (modo [760] 0..6; derivado de las cabeceras .xun/.xis)
            Chk($"comunes = 571 (real {bk.CommonCount})", bk.CommonCount == 571);
            for (int L = 0; L <= 10; L++)
            {
                var g = new GameState(zx, 0, L); var u = g.Updater;
                int mode = (int)u.RdCs(0x760); bk.SetLevelSprites(od, mode);
                int a = u.RdCs((ushort)(0xA04E + 4 * L)), b = u.RdCs((ushort)(0xA050 + 4 * L));   // 0FF5: rango de frames fram.dat del nivel
                int maxIdx = -1, nulls = 0;
                for (int f = 0; f < b; f++)
                {
                    if (f >= 0xE6 && f < a) { f = a - 1; continue; }   // frames comunes 0..0xE5 + rango del nivel
                    foreach (var part in bk.FramParts((ushort)f)) if (part.Frame == null) nulls++;
                }
                for (int f = a; f < b; f++) { int si = bk.Fram[4 * f] | (bk.Fram[4 * f + 1] << 8); while (bk.Fram[si] != 0xFF || bk.Fram[si + 1] != 0xFF) { maxIdx = Math.Max(maxIdx, (bk.Fram[si] | (bk.Fram[si + 1] << 8)) + SpriteBank.FramIdBase); si += 6; } }
                Chk($"nivel {L}: [760]={mode} frames={bk.Frames.Count} (esperado {expect[mode]}), fram {a}..{b - 1}: idx max={maxIdx}, sin cargar={nulls}",
                    bk.Frames.Count == expect[mode] && nulls == 0 && (a == b ? maxIdx == -1 : maxIdx == bk.Frames.Count - 1));
            }
            Console.WriteLine(bad == 0 ? "OK" : $"{bad} fallos"); return;
        }
        if (args.Contains("--test-handlers-levels"))   // handlers de entidades de los niveles 1..10 (EntityUpdateLevels.cs): alta, update (3 pasos), golpe (+A) y contacto (+8) sin excepciones ni Unported; luego barrido vivo con la camara
        {
            string zx = Path.Combine(Environment.GetEnvironmentVariable("COOLSPOT_ROOT") ?? FindProjectRoot(), "Original", "zx.bum"); int bad = 0;
            void Chk(string n, bool c) { Console.WriteLine((c ? "OK   " : "FALLO ") + n); if (!c) bad++; }
            // 1) sintetico por (nivel, tipo): cada tipo del .obt de los niveles 1..10 (dificultad dura = todos los umbrales)
            var types = new SortedDictionary<int, List<int>>();
            for (int L = 1; L <= 10; L++)
                foreach (var r in Inventory.Collect(zx, L))
                {
                    if (!types.TryGetValue(r.Type, out var lv)) types[r.Type] = lv = new List<int>();
                    lv.Add(L);
                    Chk($"nivel {L} tipo {r.Type,3} (A1C8=0x{r.SpawnWord:X4} upd=0x{r.Update:X4} golpe=0x{r.Hit:X4} contacto=0x{r.Hook08:X4}): sale de UnportedTypes, bloques={r.Blocks}, sin Unported en update/golpe/contacto, sin excepcion",
                        Inventory.Done(r) && !(r.Type == 166 && r.Blocks == 0));
                }
            Console.WriteLine($"tipos distintos en niveles 1..10: {types.Count}");
            // 2) vivo: barrido de la camara por todo el nivel con el jugador inmortal (sin sonido); el barrido 1823 y el despacho 2172 reales generan y ejecutan todo
            for (int L = 1; L <= 10; L++)
            {
                try
                {
                    var g = new GameState(zx, 0, L); g.Updater.Difficulty41D7 = 2;
                    int cols = g.Logic.Gfx.Cols * 16, rows = g.Logic.Gfx.Rows * 16, steps = 0, peak = 0; var seenUpd = new SortedSet<ushort>();
                    for (int y = 0; y < rows; y += 100)
                        for (int x = 0; x < cols; x += 160)
                        {
                            Program.CamOverrideX = x; Program.CamOverrideY = y;
                            g.Updater.Cam744 = (ushort)x; g.Updater.Cam746 = (ushort)y;
                            for (int k = 0; k < 2; k++) { g.Updater.WrCs(0x41FB, 7); g.Updater.WrCs(0x41FF, 0); g.Updater.WrCs(0x41DB, 0x200); g.Step(false, false, false, false, false, false); steps++; peak = Math.Max(peak, g.Heap.NUsed); for (int o = 0; o < EntityHeap.Size;) { ushort hd = g.Heap.Rd16(o); int sz = hd & 0x7FF; if (sz == 0) break; if ((hd & 0x8000) != 0) seenUpd.Add(g.Heap.Rd16(o + 6)); o += sz; } }
                        }
                    Chk($"nivel {L} vivo: {steps} pasos, tipos sin portar=[{string.Join(",", g.Updater.UnportedTypes)}] handlers sin portar=[{string.Join(",", g.Updater.Unported.Select(h => h.ToString("X4")))}] pico de bloques={peak}, updates vistos=[{string.Join(" ", seenUpd.Select(h => h.ToString("X4")))}]",
                        g.Updater.UnportedTypes.Count == 0 && g.Updater.Unported.Count == 0);
                }
                catch (Exception ex) { Chk($"nivel {L} vivo: {ex.GetType().Name} {ex.Message}", false); }
                finally { Program.CamOverrideX = null; Program.CamOverrideY = null; }
            }
            Console.WriteLine(bad == 0 ? "OK" : $"{bad} fallos"); return;
        }
        if (args.Contains("--test-bonus-levels"))   // niveles de bonus [41D9]=0xB..0x10 (lb*): ficheros, modo [760]=7, sprites sprba/sprbb/sprbc, handlers vivos (EntityUpdateLevels.cs)
        {
            string od = Path.Combine(Environment.GetEnvironmentVariable("COOLSPOT_ROOT") ?? FindProjectRoot(), "Original"), zx = Path.Combine(od, "zx.bum"); int bad = 0;
            void Chk(string n, bool c) { Console.WriteLine((c ? "OK   " : "FALLO ") + n); if (!c) bad++; }
            var bk = new SpriteBank(od);
            for (int L = 0xB; L <= 0x10; L++)
            {
                try
                {
                    var lg = new PlayerLogic(new EntityUpdater(GameVersion.LoadZx(zx), new EntityHeap()));
                    var files = lg.LoadLevel(od, L);
                    string b = (L - 0xA).ToString();
                    string[] want = { "lb_blk.pac", "lb_rgb.rgb", "lb_con.con", $"lb{b}_map.pac", $"lb{b}_fmap.pac", $"lb{b}_obt.obt", $"lb{b}_spe.spe" };
                    Chk($"nivel {L}: ficheros [{string.Join(' ', files)}] contienen {string.Join(' ', want)} y no pmap/pblk", want.All(w => files.Contains(w)) && !files.Any(f => f.Contains("pmap") || f.Contains("pblk")) && want.All(w => File.Exists(Path.Combine(od, w))));
                    var g = new GameState(zx, 0, L); var u = g.Updater; g.Updater.Difficulty41D7 = 2;
                    int mode = u.RdCs(0x760); bk.SetLevelSprites(od, mode);
                    Chk($"nivel {L}: [760]={mode} (7), sprites {bk.Frames.Count}, mapa={g.Logic.Gfx.Cols}x{g.Logic.Gfx.Rows}, inicio=({u.RdCs(0x41E3)},{u.RdCs(0x41E5)}), tiempo [41DB]={u.RdCs(0x41DB)}", mode == 7 && bk.Frames.Count > bk.CommonCount && g.Logic.Gfx.Cols > 0);
                    int a = u.RdCs((ushort)(0xA04E + 4 * L)), bb = u.RdCs((ushort)(0xA050 + 4 * L)), nulls = 0;
                    for (int f = a; f < bb; f++) foreach (var part in bk.FramParts((ushort)f)) if (part.Frame == null) nulls++;
                    Chk($"nivel {L}: fram {a}..{bb - 1} sin partes sin cargar ({nulls})", nulls == 0);
                    int cols = g.Logic.Gfx.Cols * 16, rows = g.Logic.Gfx.Rows * 16, steps = 0;
                    try
                    {
                        for (int y = 0; y < rows; y += 100) for (int x = 0; x < cols; x += 160)
                        {
                            Program.CamOverrideX = x; Program.CamOverrideY = y; u.Cam744 = (ushort)x; u.Cam746 = (ushort)y;
                            for (int k = 0; k < 2; k++) { u.WrCs(0x41FB, 7); u.WrCs(0x41FF, 0); u.WrCs(0x41DB, 0x200); g.Step(false, false, false, false, false, false); steps++; }
                        }
                    }
                    finally { Program.CamOverrideX = null; Program.CamOverrideY = null; }
                    Chk($"nivel {L} vivo: {steps} pasos, tipos sin portar=[{string.Join(",", u.UnportedTypes)}] handlers sin portar=[{string.Join(",", u.Unported.Select(h => h.ToString("X4")))}]", u.UnportedTypes.Count == 0 && u.Unported.Count == 0);
                    var fo = new MenuScene(od, folderLevel: L); for (int k = 0; k < 20; k++) fo.Step();   // 2ADB: carpeta del nivel de bonus (lista 9972 en cs:7C64+2*L)
                    Chk($"nivel {L}: carpeta 2ADB (20 pasos) sin excepcion", true);
                }
                catch (Exception ex) { Chk($"nivel {L}: {ex.GetType().Name} {ex.Message}", false); }
            }
            {   // (a) lb_blk: 430 tiles decodificables, ultimo con end == 87652; celdas de lb1..lb6_map <= 429
                var lbg = new LevelGfx { Blk = PlayerLogic.PacDecode(File.ReadAllBytes(Path.Combine(od, "lb_blk.pac"))) };
                int nt = lbg.TileCount, okEnd = 0, lastEnd = 0; var px = new byte[256]; var op = new bool[256];
                for (int t = 0; t < nt; t++) { if (lbg.DecodeTile(t, false, false, px, op, out _, out int en) && en <= lbg.Blk.Length) okEnd++; lastEnd = en; }
                Chk($"lb_blk: {nt} tiles, {okEnd} con end<=Blk.Length, ultimo end={lastEnd} (430, 430, 87652)", nt == 430 && okEnd == 430 && lastEnd == 87652);
                for (int m = 1; m <= 6; m++)
                {
                    byte[] mp = PlayerLogic.PacDecode(File.ReadAllBytes(Path.Combine(od, $"lb{m}_map.pac"))); int mx = 0;
                    for (int i = 4; i + 1 < mp.Length; i += 2) mx = Math.Max(mx, (mp[i] | (mp[i + 1] << 8)) & 0x3FF);
                    Chk($"lb{m}_map: max(cell&0x3FF)={mx} <= 429", mx <= 429);
                }
            }
            {   // (c) entrada al bonus: [420D]=FFFF y [41EB]=k -> NextLevel == 0xB+k, [420F]=FFFF y [420D]=0 al terminar
                for (int k = 0; k < 6; k++)
                {
                    var g = new GameState(zx, 0, 0);
                    for (int i = 0; i < 40; i++) g.Step(false, false, false, false, false, false);
                    g.Updater.WrCs(0x4209, 1); g.Updater.WrCs(0x420D, 0xFFFF); g.Updater.WrCs(0x41EB, (ushort)k); g.Updater.WrCs(0x41FD, 0xFFFF);
                    g.Step(false, false, false, false, false, false);
                    int en = 0; while (g.Dying && en < 20000) { g.Step(false, false, false, false, false, en > 40); en++; }
                    Chk($"entrada al bonus k={k}: NextLevel={g.NextLevel} (0x{0xB + k:X}), [420F]={g.Updater.RdCs(0x420F):X4}, [420D]={g.Updater.RdCs(0x420D):X4}", g.NextLevel == 0xB + k && g.Updater.RdCs(0x420F) == 0xFFFF && g.Updater.RdCs(0x420D) == 0);
                }
            }
            Console.WriteLine(bad == 0 ? "OK" : $"{bad} fallos"); return;
        }
        if (args.Contains("--test-kill-level0")) { new GameState(Path.Combine(Environment.GetEnvironmentVariable("COOLSPOT_ROOT") ?? FindProjectRoot(), "Original", "zx.bum")).Updater.SelfTestKillLevel0(); return; }
        if (args.Contains("--test-inputmask")) { var g = new GameState(Path.Combine(Environment.GetEnvironmentVariable("COOLSPOT_ROOT") ?? FindProjectRoot(), "Original", "zx.bum")); g.Logic.SelfTestInputMask(); return; }
        if (args.Contains("--test-sound"))
        {   // parsea los 30 .xed (sin dispositivo) y, si hay dispositivo de audio, los carga en raylib
            string od = Path.Combine(Environment.GetEnvironmentVariable("COOLSPOT_ROOT") ?? FindProjectRoot(), "Original");
            var names = SoundBank.ReadNames(od); int parsed = 0;
            for (int i = 0; i < names.Length; i++)
            {
                var pcm = SoundBank.ParseVoc(File.ReadAllBytes(Path.Combine(od, names[i] + ".xed")));
                if (pcm != null && pcm.Length > 0) parsed++;
                Console.WriteLine($"  {i,2} {names[i],-10} {(pcm?.Length ?? -1)} muestras");
            }
            Console.WriteLine($"nams.dat: {names.Length} nombres, {parsed} parseados");
            SoundBank.Load(od);
            Console.WriteLine($"cargados en raylib: {SoundBank.LoadedCount}");
            SoundBank.Play(0x08); SoundBank.Unload(); return;
        }
        if (args.Contains("--test-music"))
        {   // carga mus.bum, reproduce la cancion 3 (jingle, id 0x83) y cuenta escrituras OPL
            string od = Path.Combine(Environment.GetEnvironmentVariable("COOLSPOT_ROOT") ?? FindProjectRoot(), "Original");
            var md = new MusDriver();
            if (!md.Load(Path.Combine(od, "mus.bum"))) { Console.WriteLine("mus.bum no encontrado"); return; }
            long afterInit = md.OplWrites; var regs = new int[256];
            md.Trace = (r, v) => regs[r]++;
            md.PlayMusic(0x83);
            int ticks = 0; while (md.Song == 3 && ticks < 70 * 120) { md.Tick(); ticks++; }
            Console.WriteLine($"init: {afterInit} escrituras OPL; cancion 3: {md.OplWrites - afterInit} escrituras en {ticks} ticks ({ticks / 70.0:F2} s), fin={(md.Song != 3 ? "FE -> cancion " + md.Song + " (reanuda la guardada en FC)" : "no termina")}");
            var used = new List<string>(); for (int r = 0; r < 256; r++) if (regs[r] > 0) used.Add($"{r:X2}:{regs[r]}");
            Console.WriteLine("registros: " + string.Join(" ", used));
            var md2 = new MusDriver(); md2.Load(Path.Combine(od, "mus.bum")); md2.PlayMusic(0x83);
            var buf = new short[Opl2.Rate * 4]; md2.Render(buf, buf.Length);
            int peak = 0; long nz = 0; foreach (var x in buf) { peak = Math.Max(peak, Math.Abs((int)x)); if (x != 0) nz++; }
            Console.WriteLine($"render 4 s: pico={peak} muestras no nulas={nz}/{buf.Length}");
            var md3 = new MusDriver(); md3.Load(Path.Combine(od, "mus.bum")); md3.PlayMusic(0x00);
            var buf3 = new short[Opl2.Rate * 10]; md3.Render(buf3, buf3.Length); peak = 0; foreach (var x in buf3) peak = Math.Max(peak, Math.Abs((int)x));
            Console.WriteLine($"cancion 0 (nivel 0) 10 s: escrituras={md3.OplWrites} pico={peak} silencio={md3.Silent}");
            {   // canal 0 (musica con [3558]==7F) y efectos OPL (BX=2, cs:33EC)
                var me = new MusDriver(); me.Load(Path.Combine(od, "mus.bum")); me.PlayMusic(0x00);
                int c0 = 0; me.Trace = (r, v) => { if (r == 0xA0 || r == 0xB0 || r == 0xC0) c0++; };
                int st0 = me.EffectState; me.Tick(); int st1 = me.EffectState;
                for (int t = 0; t < 700; t++) me.Tick();
                Console.WriteLine($"canal 0 musica: estado efecto {st0:X2}->{st1:X2}, escrituras A0/B0/C0 en 701 ticks={c0}");
                long ew = me.EffectWrites; int ids = 0, okIds = 0;
                for (int id = 0; id < 0x2C; id++)
                {
                    me.PlayEffect((byte)id); long w0 = me.EffectWrites; int n = 0;
                    while (me.EffectState != 0x7F && n < 5000) { me.Tick(); n++; }
                    ids++; if (me.EffectWrites - w0 >= 13) okIds++;
                }
                Console.WriteLine($"efectos OPL ids 0..2B: {okIds}/{ids} con programa completo, escrituras totales={me.EffectWrites - ew}");
            }
            return;
        }
        if (args.Contains("--test-physics")) { PlayerPhysics.RunTest(); return; }
        if (args.Contains("--test-entities"))
        {
            Entities.RunTest(Path.Combine(Environment.GetEnvironmentVariable("COOLSPOT_ROOT") ?? FindProjectRoot(), "Original", "zx.bum"));
            return;
        }
        if (args.Contains("--inventory-handlers")) { Inventory.Run(Path.Combine(Environment.GetEnvironmentVariable("COOLSPOT_ROOT") ?? FindProjectRoot(), "Original", "zx.bum")); return; }
        if (args.Contains("--test-obt"))
        {
            ObjectTable.RunTest(Environment.GetEnvironmentVariable("COOLSPOT_ROOT") ?? FindProjectRoot());
            return;
        }
        if (args.Contains("--test-debris"))
        {
            Entities.RunDebrisTest(Path.Combine(Environment.GetEnvironmentVariable("COOLSPOT_ROOT") ?? FindProjectRoot(), "Original", "zx.bum"));
            return;
        }
        if (args.Contains("--test-scroll"))
        {
            Entities.RunScrollTest(Path.Combine(Environment.GetEnvironmentVariable("COOLSPOT_ROOT") ?? FindProjectRoot(), "Original", "zx.bum"));
            return;
        }
        if (args.Contains("--test-cam99e7")) { Entities.RunCam99E7Test(Path.Combine(Environment.GetEnvironmentVariable("COOLSPOT_ROOT") ?? FindProjectRoot(), "Original", "zx.bum")); return; }
        if (args.Contains("--test-update"))
        {
            int idx = Array.IndexOf(args, "--test-update");
            int n = idx + 1 < args.Length && int.TryParse(args[idx + 1], out int v) ? v : 10;
            Entities.RunUpdateTest(Path.Combine(Environment.GetEnvironmentVariable("COOLSPOT_ROOT") ?? FindProjectRoot(), "Original", "zx.bum"), n);
            return;
        }
        if (args.Contains("--test-tiles"))
        {
            // Sin ventana: decodifica los tiles de l?_blk, comprueba que los datos son contiguos y vuelca TMP/tiles.ppm.
            string rt = Environment.GetEnvironmentVariable("COOLSPOT_ROOT") ?? FindProjectRoot();
            var g = new GameState(Path.Combine(rt, "Original", "zx.bum"));
            var gfx = g.Logic.Gfx;
            int nt = gfx.TileCount; Console.WriteLine($"tiles={nt} blk={gfx.Blk.Length} map={gfx.Cols}x{gfx.Rows} rgb={gfx.Rgb.Length} pmap={gfx.PMap.Length} pblk={gfx.PBlk.Length}");
            var px = new byte[256]; var op = new bool[256]; int prevEnd = nt * 8 + 8 + 0; int bad = 0, gaps = 0, first = -1;
            int cols = 20, rows = (nt + cols - 1) / cols; var img = new byte[cols * 16 * rows * 16 * 3];
            Color[] pal = Palette.Load(Path.Combine(rt, "Original", "l1_rgb.rgb"));
            for (int t = 0; t < nt; t++)
            {
                if (!gfx.DecodeTile(t, false, false, px, op, out int st, out int en)) bad++;
                if (first < 0) first = st; else if (st != prevEnd) { gaps++; if (gaps <= 5) Console.WriteLine($"  hueco/solape tile {t}: inicio {st} vs fin previo {prevEnd}"); }
                prevEnd = en;
                for (int y = 0; y < 16; y++) for (int x = 0; x < 16; x++)
                {
                    int o = ((t / cols * 16 + y) * cols * 16 + t % cols * 16 + x) * 3; Color c = op[y * 16 + x] ? pal[px[y * 16 + x]] : new Color(255, 0, 255, 255);
                    img[o] = c.R; img[o + 1] = c.G; img[o + 2] = c.B;
                }
            }
            Console.WriteLine($"primer inicio={first} fin ultimo={prevEnd} len={gfx.Blk.Length} fuera_de_rango={bad} discontinuidades={gaps}");
            {   // TileCount por puntero final (primer puntero de datos) para los 8 archivos
                var want = new (string, int)[] { ("lb", 430), ("l1", 271), ("l2", 205), ("l3", 234), ("l4", 150), ("l5", 324), ("l6", 286), ("l8", 329) }; int tbad = 0;
                foreach (var (nm, cnt) in want)
                {
                    int got = new LevelGfx { Blk = PlayerLogic.PacDecode(File.ReadAllBytes(Path.Combine(rt, "Original", nm + "_blk.pac"))) }.TileCount;
                    Console.WriteLine($"{(got == cnt ? "OK   " : "FALLO ")}TileCount {nm}_blk = {got} (esperado {cnt})"); if (got != cnt) tbad++;
                }
                Console.WriteLine(tbad == 0 ? "TileCount OK" : $"{tbad} fallos TileCount");
            }
            using (var f = File.Create(Path.Combine(rt, "TMP", "tiles.ppm"))) { var h = System.Text.Encoding.ASCII.GetBytes("P6" + (char)10 + (cols * 16) + " " + (rows * 16) + (char)10 + "255" + (char)10); f.Write(h); f.Write(img); }
            return;
        }
        if (args.Contains("--test-player"))
        {
            // Sin ventana: n pasos lógicos de BF4D con la entrada indicada (por defecto derecha). Muestra x,y, anim y stubs alcanzados.
            var g = new GameState(Path.Combine(Environment.GetEnvironmentVariable("COOLSPOT_ROOT") ?? FindProjectRoot(), "Original", "zx.bum"));
            int idx = Array.IndexOf(args, "--test-player");
            int n = idx + 1 < args.Length && int.TryParse(args[idx + 1], out int v) ? v : 10;
            bool right = !args.Contains("--idle");
            for (int i = 0; i < n; i++)
            {
                g.Step(false, right, false, false, false, false);
                Console.WriteLine($"paso {i + 1}: x={(short)g.Heap.Rd16(g.PlayerOff + 0x0E)} y={(short)g.Heap.Rd16(g.PlayerOff + 0x10)} anim=0x{g.Heap.Rd16(g.PlayerOff + 0x24):X4} frame28=0x{g.Heap.Rd16(g.PlayerOff + 0x28):X4} flip={g.Heap.RdB(g.PlayerOff + 0x2E)} 3E={g.Heap.Rd16(g.PlayerOff + 0x3E)} 53={g.Heap.RdB(g.PlayerOff + 0x53)}");
            }
            foreach (var st in g.Logic.Stubs) Console.WriteLine("  stub: " + st);
            foreach (var h in g.Updater.Unported) Console.WriteLine($"  handler sin portar: 0x{h:X4}");
            return;
        }
        if (!seedFixed) EntityUpdater.SeedFromClock();                // ECD4-ECE0: semilla de F56D desde la hora del sistema (solo juego normal; los tests usan la imagen zx)
        { int di = Array.IndexOf(args, "--difficulty"); if (di >= 0 && di + 1 < args.Length && int.TryParse(args[di + 1], out int dv)) InitialDifficulty = Math.Clamp(dv, 0, 2); }   // --difficulty N: 0 easy, 1 norm (default), 2 hard
        bool snapshot =args.Contains("--snapshot");
        DemoEntities = args.Contains("--demo-entities");
        DumpEntries = args.Contains("--dump-entries");
        { int ci = Array.IndexOf(args, "--camx"); if (ci >= 0 && ci + 1 < args.Length && int.TryParse(args[ci + 1], out int cv)) CamOverrideX = cv; }
        { int ci = Array.IndexOf(args, "--camy"); if (ci >= 0 && ci + 1 < args.Length && int.TryParse(args[ci + 1], out int cv)) CamOverrideY = cv; }
        // Archivos del juego: Files junto al exe (GameFiles); si faltan, Launcher pide la carpeta del juego original y la copia. COOLSPOT_ROOT / args de desarrollo = respaldo sin copiar.
        if (!GameFiles.TryResolve(args, out string originalDir))
        {
            string filesDir = GameFiles.FilesDir(args);
            if (!Launcher.Run(filesDir, args)) return;
            originalDir = filesDir;
        }
        GameFiles.Set(originalDir);
        string root = Environment.GetEnvironmentVariable("COOLSPOT_ROOT") ?? (Directory.Exists(Path.Combine(Path.GetDirectoryName(originalDir) ?? "", "Original")) ? Path.GetDirectoryName(originalDir)! : AppContext.BaseDirectory);   // solo TMP de capturas (--snapshot)
        _originalDir = originalDir;

        var bank = new SpriteBank(originalDir);                       // sprites comunes (docs/16 sec. 16)

        _hiddenPending = !snapshot;   // ventana oculta hasta el primer fotograma presentado (RevealWindow); --snapshot queda como estaba
        Raylib.SetConfigFlags(_hiddenPending ? ConfigFlags.VSyncHint | ConfigFlags.HiddenWindow : ConfigFlags.VSyncHint);
        _presentShot = args.FirstOrDefault(x => x.StartsWith("--present-shot="))?.Substring(15);   // depuracion: guarda el fotograma ya filtrado (ventana) tras Present
        var gcfg = GameConfig.LoadOrCreate(args.FirstOrDefault(x => x.StartsWith("--cfg="))?.Substring(6) ?? System.IO.Path.Combine(AppContext.BaseDirectory, "Config.cfg"));   // --cfg=ruta: Config.cfg alternativo (pruebas)
        GameConfig.Current = gcfg;
        _content = GameConfig.ContentRect(gcfg.RemoveBorders);
        Raylib.InitWindow(_content.W * DisplayScale, _content.H * DisplayScale, "Cool Spot PC");
        { string ip = Path.Combine(AppContext.BaseDirectory, "Assets", "CoolSpot256.png"); if (File.Exists(ip)) { Image icon = Raylib.LoadImage(ip); Raylib.SetWindowIcon(icon); Raylib.UnloadImage(icon); } }   // icono de la ventana (el del .exe va en ApplicationIcon)
        Raylib.SetWindowSize(_content.W * DisplayScale, _content.H * DisplayScale);
        Raylib.SetTargetFPS(gcfg.MaxFps);   // limite de fps desde Config.cfg
        ApplyFullscreen(gcfg.Fullscreen);   // Config.cfg Fullscreen (NO / ORIGINAL / WIDESCREEN)
        SoundBank.Volume = gcfg.SoundVolume;   // Config.cfg SoundVolume (se aplica al abrir el dispositivo en Load)
        SoundBank.Enabled = !args.Contains("--nosound");              // docs/17: sonido por defecto; --nosound lo desactiva
        SoundBank.MusicEnabled = !args.Contains("--nomusic");         // docs/17 (musica mus.bum): activa por defecto; --nomusic la apaga
        if (SoundBank.Enabled || SoundBank.MusicEnabled) SoundBank.Load(originalDir);

        RenderTexture2D target = Raylib.LoadRenderTexture(ScreenWidth, ScreenHeight);
        Raylib.SetTextureFilter(target.Texture, TextureFilter.Point);

        bool endingMode = args.Contains("--ending");                  // --ending: sin menu, nivel 10 y fin de nivel final forzado (42DB fases 3-4: CONGRATULATIONS, fuegos artificiales y creditos; 0688 -> 0674)
        bool endingFired = false;
        bool useMenu = !args.Contains("--nomenu") && !endingMode;     // --nomenu: salta el menu y arranca en el nivel 0
        Menu? menu = null;
        GameState game = null!; Color[] palette = null!; TileCache tiles = null!;
        Menu? savedMenu = null; bool inDemo = false, resyncScene = false;
        // 29A8 (docs/13, 2026-10-23): pantalla de mapa entre el menu y la carga del nivel (una vez por partida, NO entre niveles).
        MenuScene? mapScene = null; int mapMode = 0; Menu? mapMenu = null; double mapAcc = 0;
        double mapFadeT = -1;   // E817 (9FCA): fundido de entrada de la escena, 16 pasos a 70 Hz (1 por vsync); -1 = inactivo
        bool mapPre = false;    // 9F70-9FC7: la 1a iteracion de 9F59 (dispatch + dibujo) ocurre ANTES de E817; durante E817 no hay pasos logicos
        void BeginMap(int demoMode) { Console.WriteLine("TRACE 29A8 inicio"); mapScene = new MenuScene(originalDir, true); mapMode = demoMode; mapAcc = 0; mapFadeT = 0; mapPre = true; }
        void FadeOutLast()      // E843: 16 pasos a 70 Hz, nivel*(1-k/15), sobre la ultima imagen dibujada en target
        {
            if (snapshot) return;
            double fT = 0; bool fw = _lastPresentedWide;   // la ultima imagen mostrada era la textura ancha del gameplay (WIDESCREEN)
            while (!Raylib.WindowShouldClose())
            {
                fT += Raylib.GetFrameTime(); int fk = (int)(fT * 70.0);
                if (fk >= 16) break;
                byte fl = (byte)(255 * (1f - (float)Math.Clamp(fT * 70.0 / 15.0, 0, 1)));
                Raylib.BeginDrawing(); Raylib.ClearBackground(Color.Black);
                Present(fw && IsWide(_wideTarget.Texture) ? _wideTarget.Texture : target.Texture, new Color(fl, fl, fl, (byte)255));
                Raylib.EndDrawing(); RevealWindow();
            }
        }
        // 2ADB (docs/13, 2026-10-23): pantalla de carpeta del nivel cargado ([41D9]); se muestra tras cada carga de nivel del juego.
        void BeginFolder() { mapScene = new MenuScene(originalDir, folderLevel: (int)game!.Updater.RdCs(0x41D9)); mapAcc = 0; mapFadeT = 0; mapPre = true; }
        void StartGame(int demoMode = 0, int level = -1)
        {
            game = new GameState(Path.Combine(originalDir, "zx.bum"), demoMode, level);
            bank.SetLevelSprites(originalDir, (int)game.Updater.RdCs(0x760));   // 0FBF -> 117C: sprites del nivel segun [760] (cs:0D05); los comunes no cambian
            palette = Palette.FromBytes(game.Logic.Gfx.Rgb);      // [126] l?_rgb.rgb del nivel cargado
            tiles = new TileCache(game.Logic.Gfx, palette);
            game.Hud = new Hud(game.Updater, bank, originalDir, demoMode == 0 ? gcfg.LivesAtStart : 3);      // HUD (vidas: Config.cfg LivesAtStart en partida normal; demos como el original) (docs/13 sec. HUD): valores iniciales 13A4/1462
            if (demoMode == 0) game.Updater.WrCsB(0x4239, menu?.Flag4239 ?? game.Updater.RdCsB(0x4239));   // 2876: [4239]=([075C]&1)^1 (solo si se paso por el menu)
        }
        // Entrada de nivel (decompiladofinal.c:4749-4750): tras la carpeta 2ADB, 2460 -> cancion 0x0D (vacia: silencio), luego A01C -> 246F con ax=cs:[A02C+2*[41D9]].
        // Orden de arranque (bytes 0518-0530, observed): 0FBF, 1538 (con su disolucion bloqueante de N*[D8A] vblancos), 140A, 18D5, BE5E, 1D13, 2384 y SOLO ENTONCES 2460 (052D) + A01C (0530).
        // PlayLevelMusic solo arma la orden; se ejecuta en el bucle principal tras consumir StartDelayTicks70 (antes de ese retardo seguia sonando la musica previa).
        bool levelMusicPending = false;
        void PlayLevelMusic() { levelMusicPending = true; }
        void FlushLevelMusic()
        {
            levelMusicPending = false;
            SoundBank.PlayMusic(0x0D);
            SoundBank.PlayMusic((byte)game.Updater.RdCs((ushort)(0xA02C + 2 * game.Updater.RdCs(0x41D9))));
        }
        var cfg = ControllerConfig.LoadOrCreate(System.IO.Path.Combine(AppContext.BaseDirectory, "Controller.cfg"));   // se crea con valores por defecto si no existe
        var joyMap = new ControlMap { UseJoystick = true, JoystickHook = cfg.PollHook };
        if (useMenu)
        {
            menu = new Menu(InitialDifficulty) { Cfg = cfg, OnMusic = s => SoundBank.PlayMusic((byte)s), OnSfx = on => SoundBank.Enabled = on, OnSound = id => SoundBank.Play(id) };
            menuBg = new MenuBackground(originalDir);                 // 2C5B: cielo li_nsky + paleta li_rgb.rgb ([126])
            menuFont = new MenuFont(originalDir, menuBg.Palette);     // li_rgb.rgb: paleta del menu (hypothesis)
            { string? ml = args.FirstOrDefault(x => x.StartsWith("--menulayers=")); menuLayers = ml?.Substring(13) ?? ""; }   // depuracion: sign|newa
            for (int ki = 0; ki < 6; ki++) { byte sc = KeyRedefiner.ScanOf(cfg.Keys[ki]); if (sc != 0) menu.Keys.Primary[ki] = sc; }   // Controller.cfg -> cs:32E
            menu.Controls075C = cfg.UseJoystick ? 2 : 0;
            menu.Enter();                                             // 2659: cancion 14 (0xE) al entrar al menu principal
            if (args.Contains("--menuoptions")) { menu.Down(); menu.Activate(); }   // depuracion: abre la pantalla de opciones
            if (args.Contains("--menuredef")) { menu.Down(); menu.Activate(); menu.ActivateOption(0); menu.Redef!.Fresh = false; menu.Redef.Press(KeyboardKey.A); menu.Redef.Press(KeyboardKey.P); menu.Redef.Press(KeyboardKey.A); menu.Redef.Press(KeyboardKey.D); }   // depuracion: pantalla redefine keys (P y repetida rechazadas)
        }
        else if (endingMode) { StartGame(0, 10); PlayLevelMusic(); }   // --ending: ultimo nivel (indice 10)
        else { if (gcfg.StartLevel <= 1) StartGame(); else StartGame(0, gcfg.StartLevel - 1); PlayLevelMusic(); }   // sin menu: el nivel 0 arranca con su musica (antes lo hacia StartGame)
        // 26AA-26C6 + 1386: fin de creditos ([41D5]=0xFFFF) -> demo: [424F]=3 (entradas de rec.dat, nivel 3) o 5 (sin lectura de entradas, nivel 5), alternando por [0DA2].
        void StartDemo(bool fade = true)
        {
            savedMenu = menu; inDemo = true;
            int mode = savedMenu!.NextDemoMode();
            menu = null;
            if (fade) FadeOutLast();                                  // 26AA-26D8 ret ZF=1 -> 04FE/0505 call 29A8, cuyo primer paso es E843 (29A8: E8 98 BE): funde a negro la ultima imagen de los creditos
            BeginMap(mode);                                           // 04FE-0505: 29A8 (pantalla de mapa) antes de 1386; con [424F]!=0 cualquier tecla la aborta (27C7)
            Raylib.GetKeyPressed();                                   // descarta teclas pendientes (0574: cualquier tecla sale de la demo)
        }
        void EndDemo()
        {   // 0674 -> 04FE -> 2659: vuelve al menu principal
            inDemo = false; menu = savedMenu; menu!.Current = Menu.Screen.Main; menu.Enter();
            game = null!; resyncScene = true;
        }
        if (useMenu && args.Contains("--demo")) StartDemo(false);          // depuracion: arranca la demo sin esperar a los creditos
        ControlMap? cmap = args.Contains("--controlmap") ? (menu?.Keys ?? new ControlMap()) : null;   // --controlmap: entrada via mapeo original (scancodes); por defecto teclado directo
        var heldScan = new HashSet<byte>();
        int snapSteps = 0;
        { int si = Array.IndexOf(args, "--steps"); if (si >= 0 && si + 1 < args.Length) int.TryParse(args[si + 1], out snapSteps); }
        int fireSteps = 0;
        { int fi = Array.IndexOf(args, "--fire"); if (fi >= 0 && fi + 1 < args.Length) int.TryParse(args[fi + 1], out fireSteps); }   // --fire N: dispara en los ultimos N pasos
        for (int i = 0; game != null && i < snapSteps; i++)
        {
            if (cmap != null)
            {   // mismas entradas que la rama por defecto (derecha + disparo) via scancodes: 4D, 1D
                cmap.OnScanByte(0x4D); if (i >= snapSteps - fireSteps) cmap.OnScanByte(0x1D);
            }
            game.Step(false, true, false, false, i >= snapSteps - fireSteps, false, cmap);
            if (fireSteps > 0 && i >= snapSteps - fireSteps)
            {   // depuracion: disparos (handler 8FBE) y tipo 84/86 (AAA9) en el heap
                var sb = new System.Text.StringBuilder();
                ushort p = 0; int guardN = 0;
                for (int n = 0; n < game.Heap.NUsed && guardN++ < 4096; n++)
                {
                    ushort hdr = game.Heap.Rd16(p);
                    if ((hdr & 0x8000) != 0)
                    {
                        ushort hd = game.Heap.Rd16(p + 6);
                        if (hd == 0xAAA9) sb.Append($" enemy86/84@{p:X4}(+4={game.Heap.Rd16(p + 4):X4},{(short)game.Heap.Rd16(p + 0xE)},{(short)game.Heap.Rd16(p + 0x10)})");
                        if (hd == 0x8FBE) sb.Append($" shot@{p:X4}({(short)game.Heap.Rd16(p + 0xE)},{(short)game.Heap.Rd16(p + 0x10)})");
                    }
                    p = (ushort)(p + (hdr & 0x7FF));
                    if ((hdr & 0x7FF) == 0) break;
                }
                Console.WriteLine($"paso {i}: 41EF={game.Updater.RdCs(0x41EF)}{sb}");
            }
        }
        // Pantalla de aviso previa (04EC -> 2EFC, docs/13): fondo negro, paranoia.dat (6 lineas centradas, fuente cset.xun, paleta li_rgb.rgb, observed),
        // fade-in 16 vblanks (E817) y fade-out 16 vblanks (04F8: E843). La espera entre ambos es el tiempo de carga de ECD/F2F/23A1 (no fijo): 1,0 s = hypothesis.
        // --nologo la salta (junto al logo); --introshot guarda TMP\intro.png a nivel pleno y cierra.
        bool introShot = args.Contains("--introshot");
        if (useMenu && menuFont != null && (introShot || (!snapshot && !args.Contains("--perf") && !args.Contains("--nologo"))))
        {
            string[] introLines = File.ReadAllText(Path.Combine(originalDir, "paranoia.dat"), System.Text.Encoding.Latin1)
                .Split('\x1a')[0].Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);   // 2E73/2E93: lineas = tramos sin control (observed: 6)
            int introY0 = _content.Y + (_content.H - 10 * introLines.Length) / 2;                                          // 2F5A..2F69: (0xC8 - 10*n) >> 1
            double it = 0;
            while (!Raylib.WindowShouldClose())
            {
                it += Raylib.GetFrameTime();
                double tv = it * 70.0;                                     // vblanks de 70 Hz
                float lvl = introShot ? 1f : tv < 16 ? (float)Math.Clamp(tv / 15.0, 0, 1) : it < 16 / 70.0 + 1.0 ? 1f : 1f - (float)Math.Clamp((tv - (16 + 70)) / 15.0, 0, 1);   // espera de 1,0 s de tiempo real (acumulado GetFrameTime)
                if (!introShot && it >= 16 / 70.0 + 1.0 + 16 / 70.0) break;
                Raylib.BeginTextureMode(target);
                Raylib.ClearBackground(Color.Black);
                for (int li = 0; li < introLines.Length; li++)
                    menuFont.Print((40 - introLines[li].Length) / 2, introY0 + 10 * li, introLines[li]);   // 2F9A: dh = (0x28 - len) >> 1; dl += 10 por linea
                Raylib.EndTextureMode();
                Raylib.BeginDrawing();
                Raylib.ClearBackground(Color.Black);
                byte lv = (byte)(255 * lvl);
                Present(target.Texture, new Color(lv, lv, lv, (byte)255));
                if (introShot)
                {
                    Image cap = Raylib.LoadImageFromTexture(target.Texture);
                    Raylib.ImageFlipVertical(ref cap);
                    FinishCapture(ref cap);
                    Raylib.ExportImage(cap, Path.Combine(root, "TMP", "intro.png"));
                    Raylib.UnloadImage(cap);
                    Raylib.EndDrawing(); RevealWindow();
                    Raylib.CloseWindow();
                    return;
                }
                Raylib.EndDrawing(); RevealWindow();
            }
        }
        // Escena de logo (2659 -> 2EAE, docs/13): jamie.jam con su paleta; espera 200 vblanks de 70 Hz (2ED1: cx=0xC8, EF6B = 1 vblank, observed) o tecla,
        // y fade a negro de 16 vblanks (E843: [23C]=0x0F, 16 aplicaciones de paleta con nivel*(1-k/15), observed) + E7E9 (negro). --nologo/--snapshot/--nomenu la saltan.
        if (useMenu && !snapshot && !args.Contains("--perf") && !args.Contains("--nologo"))
        {
            Texture2D logo = MenuBackground.LoadJamie(originalDir);
            while (Raylib.GetKeyPressed() != 0) { }
            double lt = 0; bool fading = false; double fadeT = 0;
            while (!Raylib.WindowShouldClose())
            {
                double ft = Raylib.GetFrameTime(); lt += ft;
                // 2ED8-2EEE (observed, bytes): sale si [21C]!=0 (boton 1 del joystick, F3B1 con [16A]!=0), tecla 39h (Space) o 1Ch (Enter) pulsadas; si no, 200 vblanks (2ECE cx=0xC8, 2ED2 EF6B = 1 vblank a 70 Hz)
                bool pressed = Raylib.IsKeyDown(KeyboardKey.Space) || Raylib.IsKeyDown(KeyboardKey.Enter)
                    || (cfg.UseJoystick && Raylib.IsGamepadButtonDown(cfg.JoystickIndex, cfg.PadFire));
                if (!fading && (pressed || (int)(lt * 70.0) >= 200)) { fading = true; fadeT = 0; }   // 200 pasos de 1/70 s (E843 empieza tras la iteracion 200)
                else if (fading) fadeT += ft;
                int k = (int)(fadeT * 70.0);
                if (fading && k >= 16) break;
                float lvl = fading ? 1f - (float)Math.Clamp(fadeT * 70.0 / 15.0, 0, 1) : 1f;
                Raylib.BeginTextureMode(target);
                Raylib.ClearBackground(Color.Black);
                Raylib.DrawTexture(logo, 0, _content.Y + (_content.H - logo.Height) / 2, new Color((byte)(255 * lvl), (byte)(255 * lvl), (byte)(255 * lvl), (byte)255));
                Raylib.EndTextureMode();
                Raylib.BeginDrawing();
                Raylib.ClearBackground(Color.Black);
                Present(target.Texture, Color.White);
                Raylib.EndDrawing(); RevealWindow();
            }
            Raylib.UnloadTexture(logo);
            while (Raylib.GetKeyPressed() != 0) { }
        }
        var textures = new Dictionary<(SpriteFrame, byte), Texture2D>();
        var stepper = new FixedStepper();
        bool pauseLatch = false, pauseRelease = false, pauseBlock = false;   // P entre pasos logicos ([1A3]) y fase de la pausa
        // 2009-201B: disolucion por bloques 8x8 del fotograma anterior (VRAM) al nuevo ([12E]); cada paso 201C espera [D8A] vblancos de 70 Hz (F514). Bloquea la logica.
        void RunBlockTransition()
        {
            // Imagen vieja = ultimo fotograma presentado en target ([2A4] tras el ultimo 1F0C; 1EF6 salta a 2009 sin copiar 1F0C, 1F07); solo la imagen nueva ([12E]) se renderiza.
            var tr = game.Trans;
            // WIDESCREEN: la disolucion se hace sobre la textura ancha (imagen vieja y nueva anchas; el viewport ocupa todo el ancho, igual que el gameplay). Misma logica de bloques/clstab/duracion.
            int we = WideExtra(); bool wide = we > 0; if (wide) EnsureWideTarget(we);
            if (wide && !(_lastPresentedWide && IsWideReady()))   // la imagen vieja era 4:3 (mapa/carpeta/fundido): se centra en la textura ancha, como se veia en la ventana
            {
                Raylib.BeginTextureMode(_wideTarget); Raylib.ClearBackground(new Color(0, 0, 0, 255));
                Raylib.DrawTexturePro(target.Texture, new Rectangle(0, 0, ScreenWidth, -ScreenHeight), new Rectangle(WideHudShift(), 0, ScreenWidth, ScreenHeight), Vector2.Zero, 0f, Color.White);
                Raylib.EndTextureMode();
            }
            Image oldImg = Raylib.LoadImageFromTexture(wide ? _wideTarget.Texture : target.Texture);   // ultimo fotograma presentado (orden GL: fila 0 = abajo)
            Image newImg;
            if (wide) { RenderGameFrame(target, game, bank, textures, palette, tiles, 1f, null); newImg = Raylib.LoadImageFromTexture(_wideTarget.Texture); }   // fotograma nuevo ancho ([12E]); target recibe tambien la copia 4:3
            else
            {
                Raylib.BeginTextureMode(target); Raylib.ClearBackground(new Color(0, 0, 0, 255)); Render(game, bank, textures, palette, tiles, 1f); Raylib.EndTextureMode();
                newImg = Raylib.LoadImageFromTexture(target.Texture);                   // fotograma nuevo ([12E])
            }
            Color[] oldPx = ImagePixels(oldImg), newPx = ImagePixels(newImg), mix = (Color[])oldPx.Clone();
            Texture2D tex = wide ? _wideTarget.Texture : Raylib.LoadTextureFromImage(oldImg);
            int iw = oldImg.Width; bool shotTaken = false;
            if (wide) UpdateTextureColors(tex, oldPx);                                  // la textura ancha ya contiene la imagen nueva: se vuelve a la vieja
            int n = tr.N, per = Math.Max(1, tr.Ticks70PerStep), total = n * per, shown = 0; double el = 0;
            while (!Raylib.WindowShouldClose())
            {
                SoundBank.UpdateMusic();
                int tk = (int)(el * 70.0), lvl = Math.Min(n, tk / per + 1);
                if (shown < lvl)
                {
                    while (shown < lvl) { tr.Step_201C(); shown++; }
                    int x0 = wide ? 0 : Hud.ViewX, x1 = wide ? iw : Hud.ViewX + Hud.ViewW;   // WIDESCREEN: el viewport abarca todo el ancho
                    for (int vy = 0; vy < Hud.ViewH; vy++)
                        for (int px = x0; px < x1; px++)
                        {
                            int i = (ScreenHeight - 1 - (Hud.ViewY + vy)) * iw + px;
                            mix[i] = tr.Revealed(px - Hud.ViewX, vy) ? newPx[i] : oldPx[i];
                        }
                    UpdateTextureColors(tex, mix);
                }
                Raylib.BeginDrawing(); Raylib.ClearBackground(Color.Black);
                Present(tex, Color.White);
                if (_presentShot != null && !shotTaken && shown >= Math.Max(1, n / 2)) { PresentShot(); shotTaken = true; }   // depuracion (--present-shot): una captura a mitad de la disolucion
                Raylib.EndDrawing(); RevealWindow();
                if (tk >= total) break;
                el += Raylib.GetFrameTime();
            }
            tr.Finish();
            if (!wide) Raylib.UnloadTexture(tex);
            Raylib.UnloadImage(oldImg); Raylib.UnloadImage(newImg);
        }
        string? overlayShot = args.FirstOrDefault(x => x.StartsWith("--overlay-shot="))?.Substring(15);   // depuracion: abre el overlay Tab, guarda la captura (pestana --overlay-tab=N, fila --overlay-row=N) y sale
        // Menu Tab (OptionsOverlay): bucle bloqueante sobre el ultimo fotograma presentado (como la pausa P del original); la logica no avanza y todo se aplica al instante.
        OptionsOverlay.OverlayAction RunOptionsOverlay()   // devuelve la accion pedida (pestana Game: back to main menu / exit game); la ejecuta el bucle principal
        {
            EnsureMenuFont();
            var ov = new OptionsOverlay(gcfg, cfg)
            {
                OnFullscreen = ApplyFullscreen,
                OnMaxFps = Raylib.SetTargetFPS,
                OnRemoveBorders = ApplyRemoveBorders,
                OnSound = id => SoundBank.Play(id),
                OnControllerChanged = () =>
                {
                    var mm = menu ?? savedMenu;
                    if (mm != null) { for (int ki = 0; ki < 6; ki++) { byte sc = KeyRedefiner.ScanOf(cfg.Keys[ki]); if (sc != 0) mm.Keys.Primary[ki] = sc; } mm.Controls075C = cfg.UseJoystick ? 2 : 0; }   // cs:32E / [075C]
                },
            };
            { string? ot = args.FirstOrDefault(x => x.StartsWith("--overlay-tab=")), orw = args.FirstOrDefault(x => x.StartsWith("--overlay-row="));
              if (ot != null) ov.TabIndex = int.Parse(ot.Substring(14)); if (orw != null) ov.Row = int.Parse(orw.Substring(14)); if (args.Contains("--overlay-filters")) { ov.InFilters = true; ov.FRow = 1; } ov.NoAnim = overlayShot != null; }   // depuracion
            var ovT = Raylib.LoadRenderTexture(ScreenWidth, ScreenHeight);
            Raylib.SetExitKey(KeyboardKey.Null);                         // Esc cierra el overlay, no la ventana
            var ovSrc = new Rectangle(0, 0, ScreenWidth, -ScreenHeight);
            while (!ov.Closed && !Raylib.WindowShouldClose())
            {
                SoundBank.UpdateMusic();
                Raylib.BeginTextureMode(ovT);
                Raylib.DrawTexturePro(target.Texture, ovSrc, new Rectangle(0, 0, ScreenWidth, ScreenHeight), Vector2.Zero, 0f, Color.White);
                ov.Draw(menuFont!, _content, Raylib.GetTime(), DstRect.Width / _content.W, DstRect.Height / _content.H);
                Raylib.EndTextureMode();
                Raylib.BeginDrawing();
                Raylib.ClearBackground(Color.Black);
                Present(ovT.Texture, Color.White);
                ov.DrawText(DstRect, _content);                           // texto TrueType del overlay, en espacio de ventana (nitido)
                DrawFpsCounter();
                if (overlayShot != null) { PresentShot(); Rlgl.DrawRenderBatchActive(); Image oc = Raylib.LoadImageFromScreen(); Raylib.ExportImage(oc, overlayShot); Raylib.UnloadImage(oc); }
                Raylib.EndDrawing(); RevealWindow();                                      // sondea la entrada: la pulsacion de Tab que abrio el overlay ya no cuenta
                if (overlayShot != null) break;
                ov.Step(ov.Poll(Raylib.GetTime()));
            }
            Raylib.UnloadRenderTexture(ovT);
            while (Raylib.GetKeyPressed() != 0) { }
            while (Raylib.GetCharPressed() != 0) { }
            return ov.Action;
        }
        int endShotPhase = int.Parse(args.FirstOrDefault(x => x.StartsWith("--end-shot-phase="))?.Substring(17) ?? "3"), endShotAt = int.Parse(args.FirstOrDefault(x => x.StartsWith("--end-shot-at="))?.Substring(14) ?? "80"), endShotN = 0, endAdv = 0;   // depuracion (ver mas abajo)
        int forceEndAt = -1; { int fi = Array.IndexOf(args, "--force-levelend"); if (fi >= 0 && fi + 1 < args.Length) int.TryParse(args[fi + 1], out forceEndAt); }
        long perfFrames = 0, perfMenuSteps = 0; var perfClock = System.Diagnostics.Stopwatch.StartNew();
        int pi = Array.IndexOf(args, "--perf"); double perfSecs = pi >= 0 && pi + 1 < args.Length && double.TryParse(args[pi + 1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var ps) ? ps : 0;   // medicion: fps y pasos/s reales, cierra tras N s
        // Escena de entidades del menu principal (2C93): se crea al entrar en la pantalla principal (2680 reinicia) y avanza a paso logico fijo.
        MenuScene.WideExtent = MenuWideExtent;   // WIDESCREEN: limites del avion de creditos (MenuScene.Credits2D6F)
        MenuScene? menuScene = null; Menu.Screen sceneScreen = (Menu.Screen)(-1); double menuAcc = 0;
        double menuFadeT = -1; bool menuPre = false;   // 9FCA/E817: fundido de entrada del menu/opciones tras la 1a iteracion de 9F59 (16 vsync a 70 Hz, bloqueante); -1 = inactivo
        void SyncMenuScene()
        {
            if (resyncScene) { sceneScreen = (Menu.Screen)(-1); resyncScene = false; }
            if (menu == null || menu.Current == sceneScreen) return;
            sceneScreen = menu.Current;
            menuScene = menu.Current == Menu.Screen.Main ? new MenuScene(originalDir) : new MenuScene(originalDir, options: true);   // principal: 2C93; opciones: 2BC7 (cursor 2BFB)
            menuScene.Row774 = () => menu?.Row ?? 0;
            menuAcc = 0;
            if (!snapshot) { menuFadeT = 0; menuPre = true; }   // 9F59: 1a iteracion (9F70-9FC7) y luego 9FCA -> E817 (D94=1 desde 9F69)
            if (menuScene != null && snapshot) for (int i = 0; i < snapSteps; i++) menuScene.Step();
            if (menuScene != null && args.Contains("--menuscenedebug")) foreach (string l in menuScene.Debug()) Console.WriteLine(l);
        }
        SyncMenuScene();
        bool done = false;
        if (args.Contains("--mapscene")) { BeginMap(0); if (snapshot) for (int i = 0; i < snapSteps; i++) mapScene!.Step(); }   // depuracion: abre directamente la pantalla de mapa 29A8
        { string? fl = args.FirstOrDefault(x => x.StartsWith("--folderscene=")); if (fl != null) { mapScene = new MenuScene(originalDir, folderLevel: int.Parse(fl.Substring(14))); mapAcc = 0; if (snapshot) for (int i = 0; i < snapSteps; i++) mapScene.Step(); } }   // depuracion: pantalla 2ADB de carpeta del nivel N

        // Opcion "back to main menu" del overlay Tab: mismo camino que EndDemo (0674 -> 04FE -> 2659) y que el arranque (menu.Enter), sin reiniciar el proceso. Sin menu (--nomenu/--ending) no hace nada.
        bool menuConfirmBlock = false;   // el Enter/Espacio que activo "back to main menu" no debe confirmar "Start game" (IsKeyPressed sigue true hasta el proximo EndDrawing)
        void BackToMainMenu()
        {
            var bm = menu ?? savedMenu;
            if (bm == null) return;
            while (Raylib.GetKeyPressed() != 0) { }
            while (Raylib.GetCharPressed() != 0) { }
            menuConfirmBlock = true;
            mapScene = null; mapMenu = null; mapFadeT = -1; mapPre = false; levelMusicPending = false; inDemo = false;   // sale de mapa/carpeta/demo/partida
            bm.StartGame = false; bm.ExitToDos = false; bm.Redef = null; bm.JoyRedef = null;                           // estado de menu como al arrancar
            bm.Current = Menu.Screen.Main; menu = bm; bm.Enter();
            game = null!; resyncScene = true;                                                                         // SyncMenuScene recrea la escena 2C93 y su fundido de entrada
        }
        double fpsTitleAcc = 0; int fpsTitleFrames = 0;   // GetFPS() promedia 30 muestras y solo se actualiza al llamarla: llamada cada 0,5 s da fps x30 -> se cuentan fotogramas
        while (!done && !Raylib.WindowShouldClose())
        {
            SoundBank.UpdateMusic();
            Raylib.SetExitKey(KeyboardKey.Escape);                           // fuera del juego Esc sigue cerrando (el bloque de juego lo desactiva)
            double frameTime = Raylib.GetFrameTime();
            if (!snapshot && (Raylib.IsKeyPressed(KeyboardKey.Tab) || overlayShot != null) && menu?.Redef == null && menu?.JoyRedef == null && !(menu == null && mapScene == null && game != null && game.AbortAsk))
            {   // Tab: menu de opciones superpuesto (graphics / sound / game / controller)
                var ovAction = RunOptionsOverlay();
                if (overlayShot != null) break;
                stepper.Accumulator = 0; menuAcc = 0; mapAcc = 0;
                if (ovAction == OptionsOverlay.OverlayAction.ExitGame) { done = true; break; }   // como menu.ExitToDos: sale del bucle y cierra (descarga, CloseWindow)
                if (ovAction == OptionsOverlay.OverlayAction.BackToMenu) BackToMainMenu();
                continue;
            }
            perfFrames++;
            if (perfSecs > 0 && perfClock.Elapsed.TotalSeconds >= perfSecs) break;
            fpsTitleAcc += frameTime; fpsTitleFrames++;
            if (fpsTitleAcc >= 0.5)
            {
                _fpsShown = (int)Math.Round(fpsTitleFrames / fpsTitleAcc);
                Raylib.SetWindowTitle($"Cool Spot PC - {_fpsShown}Fps");
                fpsTitleAcc = 0; fpsTitleFrames = 0;
            }
            if (menu != null)
            {
            Raylib.SetExitKey(menu.JoyRedef != null ? KeyboardKey.Null : KeyboardKey.Escape);   // Esc cancela la redefinicion en vez de cerrar
            if (menu.JoyRedef != null)
            {   // redefine keys con joystick: solo disparo y salto (primer boton pulsado)
                var jr = menu.JoyRedef;
                // GetGamepadButtonPressed devuelve el ultimo boton del fotograma (no es cola): un solo boton por fotograma, sin while.
                int b = Raylib.GetGamepadButtonPressed();
                if (Raylib.IsKeyPressed(KeyboardKey.Escape)) { jr.Cancel(); menu.JoyRedef = null; }
                else if (jr.Tick(JoyRedefiner.AnyButtonDown(cfg.JoystickIndex), b) && jr.Done) { menu.JoyRedef = null; cfg.Save(); }   // ignora botones hasta soltar todos (incluida la pulsacion que abrio la pantalla)
            }
            else if (menu.Redef != null)
            {   // 27F4->2570: captura en C# (no F257). Tras la sexta tecla vuelve a opciones (ret de 2570).
                if (menu.Redef.Fresh) { while (Raylib.GetKeyPressed() != 0) { } menu.Redef.Fresh = false; }
                else { int k; while ((k = Raylib.GetKeyPressed()) != 0) { menu.Redef.Press((KeyboardKey)k); if (menu.Redef.Done) { menu.Redef = null; cfg.Save(); break; } } }
            }
            else if (menuFadeT < 0)
            {   // 27A7/276E: '8' sube, '2' baja, espacio/Enter activan (flechas: comodidad del port). Durante E817 (fundido de entrada) el bucle esta bloqueado: sin entrada.
                var nav = cfg.NavPoll();                                  // joystick por defecto: tambien navega el menu (la navegacion con teclado siempre activa)
                menu.Nav(Raylib.IsKeyPressed(KeyboardKey.Eight) || Raylib.IsKeyPressed(KeyboardKey.Kp8) || Raylib.IsKeyPressed(KeyboardKey.Up) || nav.up,
                         Raylib.IsKeyPressed(KeyboardKey.Two) || Raylib.IsKeyPressed(KeyboardKey.Kp2) || Raylib.IsKeyPressed(KeyboardKey.Down) || nav.down,
                         !menuConfirmBlock && (Raylib.IsKeyPressed(KeyboardKey.Space) || Raylib.IsKeyPressed(KeyboardKey.Enter) || nav.activate));
                if (menuConfirmBlock && !Raylib.IsKeyDown(KeyboardKey.Space) && !Raylib.IsKeyDown(KeyboardKey.Enter) && !Raylib.IsKeyDown(KeyboardKey.KpEnter)) menuConfirmBlock = false;   // latch: el menu espera una pulsacion nueva tras "back to main menu"
                InitialDifficulty = menu.Difficulty;
                if (menu.Current != sceneScreen && sceneScreen != (Menu.Screen)(-1) && !menu.StartGame && !menu.ExitToDos) FadeOutLast();   // 26D9 / 2700: E843 al cambiar menu <-> opciones (el 9F59 saliente termina y E843 funde a negro la ultima imagen)
                if (menu.ExitToDos) { done = true; break; }
                if (menu.StartGame) { savedMenu = menu; mapMenu = menu; menu = null; FadeOutLast(); BeginMap(0); continue; }   // 0505 call 29A8 -> 050A (1386); continue: la pulsacion de Start no debe cerrar 29A8 en este mismo fotograma
            }
            }
            if (menu != null)
            {
                SyncMenuScene();
                bool inRedef = menu.Redef != null || menu.JoyRedef != null;   // 2570 es bloqueante: el bucle 9F59 (entidades) no corre ni se dibuja
                byte menuInFl = 255; bool menuFading = false;
                if (menuScene != null && !snapshot && !inRedef)
                {
                    if (menuPre) { menuScene.Step(); menuPre = false; perfMenuSteps++; }   // 9F70-9FC7: 1a iteracion antes de E817
                    if (menuFadeT >= 0)
                    {   // E817: 16 vsync (70 Hz) con brillo creciente (k/15); sin pasos logicos. Luego el 1er EE8A ya cumplio los 3 ticks: paso inmediato
                        menuFadeT += frameTime; int ik = (int)(menuFadeT * 70.0);
                        if (ik >= 16) { menuFadeT = -1; menuScene.Step(); menuAcc = 0; perfMenuSteps++; }
                        else { menuInFl = (byte)(255 * (float)Math.Clamp(menuFadeT * 70.0 / 15.0, 0, 1)); menuFading = true; }
                    }
                    else
                    {
                        menuAcc += frameTime;
                        if (menuAcc >= TickStep && menuScene.G41D5 == 0) { menuScene.Step(); menuAcc %= TickStep; perfMenuSteps++; }   // un paso maximo por fotograma, sin recuperar (como FixedStepper)
                    }
                    if (menuScene.G41D5 == 0xFFFF && menu.Current == Menu.Screen.Main) { StartDemo(); continue; }   // 9F99 sale del bucle -> 26AA
                }
                else if (!snapshot && (menuScene == null || inRedef))
                {   // redefine keys (2570, sin escena): 2FAC ondula el mar cada paso logico
                    menuAcc += frameTime;
                    if (menuAcc >= TickStep) { MenuBackground.AdvanceRipple(); menuAcc %= TickStep; }   // un paso maximo por fotograma (FixedStepper)
                }
                var mn = menu; float menuAlpha = snapshot || menuFading ? 1f : (float)(menuAcc / TickStep);
                Texture2D menuTex = RenderSceneFrame(target,
                    () => { if (mn.Redef != null || mn.JoyRedef != null) DrawRedefineBackground(); else menuBg?.Draw(menuLayers); },   // 2BC7/2C5B: [708]=0 en menu y opciones (sin letrero, observed)
                    (sh, tw) => { if (mn.Redef != null || mn.JoyRedef != null) DrawRedefineBackground(); else menuBg?.DrawWide(menuLayers, 0, sh, tw); },   // WIDESCREEN: cielo ensanchado
                    () => { if (menuScene != null && menuBg != null && !inRedef) menuScene.Draw(menuBg.Palette, menuAlpha); DrawMenu(mn); });   // 9AFA + 226B (antes del texto)
                Raylib.BeginDrawing();
                Raylib.ClearBackground(Color.Black);
                Present(menuTex, new Color(menuInFl, menuInFl, menuInFl, (byte)255));
                if (snapshot)
                {
                    Console.WriteLine($"snapshot menu: pantalla={menu.Current} fila={menu.Row} dificultad={menu.Difficulty}");
                    PresentShot();
                    Image cap = Raylib.LoadImageFromTexture(target.Texture);
                    Raylib.ImageFlipVertical(ref cap);
                    FinishCapture(ref cap);
                    Raylib.ExportImage(cap, Path.Combine(root, "TMP", "snapshot.png"));
                    Raylib.UnloadImage(cap);
                    done = true;
                }
                DrawFpsCounter();
                Raylib.EndDrawing(); RevealWindow();
                continue;
            }
            if (mapScene != null)
            {   // 29A8 + 9F59: paso fijo de 3 ticks; espacio/Enter (27CF) cierra; fin natural al terminar la anim del bloque 0 (9F99)
                var mapBg = menuBg ??= new MenuBackground(originalDir);
                byte inFl = 255; bool mapFading = false;
                if (!snapshot)
                {
                    if (mapPre) { mapScene.Step(); mapPre = false; }          // 1a iteracion de 9F59 (9F70-9FC7) antes del fundido de entrada
                    bool confirm = Raylib.IsKeyPressed(KeyboardKey.Space) || Raylib.IsKeyPressed(KeyboardKey.Enter) || cfg.NavPoll().activate;
                    if (mapFadeT < 0) mapScene.Key(confirm, inDemo && (Raylib.GetKeyPressed() != 0 || cfg.AnyPadPressed()));   // 27A7 tambien en 2ADB (decompiladofinal.c:4711)
                    if (mapFadeT >= 0)
                    {   // E817 (E817-E842, 9FCA): 16 vsync (70 Hz) con brillo creciente; el bucle esta bloqueado (sin pasos). Despues el 1er EE8A ya cumplio los 3 ticks ([2B8]): paso inmediato
                        mapFadeT += frameTime; int ik = (int)(mapFadeT * 70.0);
                        if (ik >= 16) { mapFadeT = -1; mapScene.Step(); mapAcc = 0; }
                        else { inFl = (byte)(255 * (float)Math.Clamp(mapFadeT * 70.0 / 15.0, 0, 1)); mapFading = true; }
                    }
                    else
                    {
                        mapAcc += frameTime;
                        if (mapAcc >= TickStep && mapScene.G41D5 == 0) { mapScene.Step(); mapAcc %= TickStep; }   // un paso maximo por fotograma, sin recuperar (FixedStepper)
                    }
                }
                if (mapScene.G41D5 != 0 && !snapshot && !mapFading)
                {
                    ushort res = mapScene.G41D5; bool folder = mapScene.FolderLevel >= 0; Console.WriteLine($"TRACE escena fin res={res} folder={folder} fase={(folder?"2ADB":"29A8")}"); mapScene = null;
                    FadeOutLast();                                            // E843: 29A8 (2A2D) y 2ADB (4698) funden antes de cambiar de escena
                    if (res == 1) { EndDemo(); continue; }                    // 2A25 / 2B83: [41D5]==1 -> ZF=1 -> 04FE (menu), tambien desde 2ADB
                    if (folder) { if (game != null) PlayLevelMusic(); Raylib.GetKeyPressed(); continue; }   // 2460 + A01C tras la carpeta (4749-4750): el juego sigue
                    if (mapMode == 0) { menu = mapMenu; if (gcfg.StartLevel <= 1) StartGame(); else StartGame(0, gcfg.StartLevel - 1); menu = null; BeginFolder(); }   // 050A: 1386 (nivel 0) -> 2ADB
                    else { StartGame(mapMode); BeginFolder(); Raylib.GetKeyPressed(); }
                    continue;
                }
                // 32B1: li_newa sin cielo ([70C]=0) en 29A8; 2ADB: cielo li_nsky ([70C]=[722]) + capa frontal li_sign ([708]=[724], 2B19-2B25)
                string mapLayer = mapScene.FolderLevel >= 0 ? "sign" : "newa"; var ms = mapScene; float mapAlpha = snapshot || mapFading ? 1f : (float)(mapAcc / TickStep);
                Texture2D mapTex = RenderSceneFrame(target,
                    () => mapBg.Draw(mapLayer),   // 1F0C: fondo y sprites con el mismo desplazamiento y=32
                    (sh, tw) => mapBg.DrawWide(mapLayer, 0, sh, tw),   // WIDESCREEN: cielo ensanchado
                    () => ms.Draw(mapBg.Palette, mapAlpha));
                Raylib.BeginDrawing();
                Raylib.ClearBackground(Color.Black);
                Present(mapTex, new Color(inFl, inFl, inFl, (byte)255));
                if (snapshot)
                {
                    foreach (string l in mapScene.Debug()) Console.WriteLine(l);
                    PresentShot();
                    Image cap = Raylib.LoadImageFromTexture(target.Texture);
                    Raylib.ImageFlipVertical(ref cap);
                    FinishCapture(ref cap);
                    Raylib.ExportImage(cap, Path.Combine(root, "TMP", "snapshot_map.png"));
                    Raylib.UnloadImage(cap);
                    done = true;
                }
                DrawFpsCounter();
                Raylib.EndDrawing(); RevealWindow();
                continue;
            }
            // 2312 (pausa, tecla P) y 063C-0671 (Esc): bucles bloqueantes del original; el juego no avanza y se muestra el ultimo fotograma con el texto en (88,192).
            // Requisito del port: durante el gameplay Esc no hace nada (ni cierra la ventana ni abre 063C); el resto de pantallas conserva Esc.
            Raylib.SetExitKey(KeyboardKey.Null);                              // Esc no cierra la ventana durante el juego (tambien en el retardo 1538 de abajo)
            if (game!.StartDelayTicks70 > 0)   // 159C call 2006 (1538): disolucion por bloques de [12E] (negro, D998) sobre pantalla con paleta negra (tras E843 de 2ADB): solo consume N*[D8A] vblancos de 70 Hz (F514)
            {
                double dl = game.StartDelayTicks70 / 70.0, el0 = 0; game.StartDelayTicks70 = 0;
                if (!snapshot)
                    while (!Raylib.WindowShouldClose() && el0 < dl)
                    {
                        SoundBank.UpdateMusic();
                        Raylib.BeginDrawing(); Raylib.ClearBackground(Color.Black); Raylib.EndDrawing(); RevealWindow();
                        el0 += Raylib.GetFrameTime();
                    }
                stepper.Accumulator = 0;
            }
            if (levelMusicPending) FlushLevelMusic();   // 052D/0530: tras el retardo de 1538
            if (!snapshot)
            {
                if (Raylib.IsKeyPressed(KeyboardKey.P)) pauseLatch = true;
                if (game.PausedMsg)
                {   // 235A-2368: espera una nueva pulsacion de P ([1A3]!=0) y luego que se suelte ([1A3]==0)
                    if (!pauseRelease) { if (Raylib.IsKeyPressed(KeyboardKey.P)) pauseRelease = true; }
                    else if (!Raylib.IsKeyDown(KeyboardKey.P)) { pauseRelease = false; pauseLatch = false; game.ResumeFromPause(); stepper.Accumulator = 0; }
                }
                else if (game.AbortAsk)
                {
                    int k;   // 065C-066F: cualquier tecla con ASCII salvo Esc (F257); 'Y' abandona (0674), otra sigue (0533)
                    while ((k = Raylib.GetKeyPressed()) != 0)
                    {
                        var kk = (KeyboardKey)k;
                        if (kk == KeyboardKey.Escape || kk == KeyboardKey.LeftShift || kk == KeyboardKey.RightShift || kk == KeyboardKey.LeftControl || kk == KeyboardKey.RightControl
                            || kk == KeyboardKey.LeftAlt || kk == KeyboardKey.RightAlt || kk == KeyboardKey.CapsLock || kk == KeyboardKey.NumLock || kk == KeyboardKey.ScrollLock
                            || kk == KeyboardKey.LeftSuper || kk == KeyboardKey.RightSuper || kk == KeyboardKey.KeyboardMenu || kk == KeyboardKey.PrintScreen || kk == KeyboardKey.Pause
                            || kk == KeyboardKey.F11 || kk == KeyboardKey.F12) continue;
                        game.AnswerAbort(kk == KeyboardKey.Y); pauseLatch = false; stepper.Accumulator = 0; break;
                    }
                }
                if (game.PausedMsg || game.AbortAsk)
                {
                    var pauseTex = RenderGameFrame(target, game, bank, textures, palette, tiles, 1f, () => game.Hud?.DrawMessage(game.PausedMsg ? GameState.PauseText : GameState.AbortText, 11, 192, palette));
                    Raylib.BeginDrawing(); Raylib.ClearBackground(Color.Black);
                    Present(pauseTex, Color.White);
                    DrawFpsCounter();
                    Raylib.EndDrawing(); RevealWindow();
                    continue;
                }
            }
            if (stepper.Advance(frameTime))
            {
                if (!Raylib.IsKeyDown(KeyboardKey.P)) pauseBlock = false;
                game.PausePressed = pauseLatch || (Raylib.IsKeyDown(KeyboardKey.P) && !pauseBlock); pauseLatch = false;      // [1A3] (F224 lo borra: no repite hasta soltar)
                game.EscDown = false;   // [18B]: Esc desactivado en gameplay (requisito del port); 063C solo se alcanza desde las pruebas sinteticas
                // Teclas de prueba; el mapeo real (KEYS_PRIMARY 0x52E, docs/08) está pendiente.
                // Teclado -> máscara del original (1C90): izq/der/arriba/abajo, salto = Espacio, disparo = Z.
                // Controller.cfg: teclado (Keys: izq, der, arriba, abajo, disparo, salto) o joystick (ControlMap F044: analogico + botones).
                bool joy = cfg.JoystickActive;
                if (cmap != null) { cmap.UseJoystick = joy; cmap.JoystickHook = cfg.PollHook; if (!joy) FeedScanBytes(cmap, heldScan); }
                if (forceEndAt >= 0 && game.Ticks == forceEndAt) { int lv = game.Updater.RdCs(0x41D9); game.Updater.WrCs(0x4209, (ushort)(lv + 1)); game.Updater.WrCs(0x41FD, 0xFFFF); }   // depuracion: --force-levelend N fuerza el fin de nivel en el paso N
                if (endingMode && !endingFired && game.Ticks == 40) { endingFired = true; Console.WriteLine("ending: fin del nivel 10 forzado"); game.Updater.WrCs(0x4209, 0); game.Updater.WrCs(0x4213, 0xFFFF); game.Updater.WrCs(0x41FD, 0xFFFF); }   // --ending: igual que 9952 al acabar el nivel 10 ([4209]=0, [4213]=FFFF, [41FD]=FFFF)
                if (endingMode && _presentShot != null && endShotPhase == 4 && game.Dying && game.EndPhase == 3 && ++endAdv >= 60) game.Updater.WrCsB(0x21C, 1);   // depuracion: pulsa fuego (9772) tras 60 pasos de CONGRATULATIONS para llegar a los creditos (--end-shot-phase=4)
                game.Step(cfg.KeyDown(0), cfg.KeyDown(1), cfg.KeyDown(2), cfg.KeyDown(3), cfg.KeyDown(4), cfg.KeyDown(5), cmap ?? (joy ? joyMap : null));
                if (game.KeyTableCleared) { game.KeyTableCleared = false; pauseLatch = false; pauseBlock = Raylib.IsKeyDown(KeyboardKey.P); }   // 1535 F224: borra [18B]/[1A3]
                if (game.PaletteDirty) { game.PaletteDirty = false; Array.Copy(Palette.FromBytes(game.Logic.Gfx.Rgb), palette, 256); }   // E7C3 tras D8C7
                if (game.TransitionStart) { game.TransitionStart = false; if (snapshot) game.Trans.Finish(); else { RunBlockTransition(); stepper.Accumulator = 0; } }   // 1EF6 -> 2009 (bloqueante)
                if (game.FolderPending && !snapshot) { game.FolderPending = false; FadeOutLast(); BeginFolder(); continue; }   // continue (06E2 -> 050D): E843 (4698) y carpeta del nivel antes de seguir
                // Fin de nivel (0685 -> 42DB -> 4A6D -> 0510): carga el nivel [4209] conservando el estado de la partida. Sin ficheros -> se detiene (0674).
                if (game.NextLevel >= 0)
                {
                    int nl = game.NextLevel; var u0 = game.Updater;
                    ushort[] keep = { 0x41F9, 0x41DD, 0x4211, 0x41EB, 0x4239, 0x41D7, 0x420F, 0x764, 0x766, 0x768 };   // vidas, puntos, continues, 41EB, flags de partida, digitos del HUD
                    var saved = keep.Select(a => u0.RdCs(a)).ToArray();
                    FadeOutLast();                                               // E843 (4698) antes de 2ADB; muestra la ultima imagen del nivel anterior
                    try { StartGame(0, nl); }
                    catch (Exception ex) when (ex is FileNotFoundException || ex is DirectoryNotFoundException)
                    {
                        Console.WriteLine($"fin de nivel: nivel {nl} sin ficheros en Original ({ex.Message}); se detiene (0674)");
                        if (savedMenu != null) EndDemo(); else { StartGame(); PlayLevelMusic(); } continue;
                    }
                    for (int ki = 0; ki < keep.Length; ki++) game.Updater.WrCs(keep[ki], saved[ki]);
                    foreach (var t in textures.Values) Raylib.UnloadTexture(t);
                    textures.Clear(); parallax = null;                           // paleta/graficos del nivel nuevo
                    BeginFolder();                                               // 0513 call 2ADB (carpeta del nivel nuevo)
                    Console.WriteLine($"cambio de nivel: [41D9]={game.Updater.RdCs(0x41D9)} mapa={game.Logic.Gfx.Cols}x{game.Logic.Gfx.Rows} inicio=({game.Updater.RdCs(0x41E3)},{game.Updater.RdCs(0x41E5)})");
                    continue;
                }
                // 0674: vidas agotadas sin continues -> fundido (E843, sin portar) y vuelta al menu (04FE); sin menu (--nomenu) se reinicia el nivel 0.
                if (game.GameOver)
                {
                    if (game.FadeOut) FadeOutLast();   // E843 (0674): 16 vblanks a 70 Hz, nivel*(1-k/15) sobre la ultima imagen presentada (VRAM no se redibuja: solo cambia la paleta); no renderiza el estado nuevo
                    if (savedMenu != null) EndDemo(); else { StartGame(); PlayLevelMusic(); } continue;
                }
                // 05D3-05DE / 0574-057A: con [424F]!=0 la demo termina al llegar [2BA] a 0x1FE pasos o con cualquier tecla -> 0674 (vuelve al menu)
                if (inDemo && (game.Updater.RdCs(0x2BA) >= 0x1FE || Raylib.GetKeyPressed() != 0 || cfg.AnyPadPressed())) { EndDemo(); continue; }
            }
            double alpha = stepper.Alpha;

            Texture2D gameTex = target.Texture;
            if (!game.HoldLastFrame)   // tras el respawn 051E la VRAM sigue con el ultimo fotograma de muerte hasta el dissolve de 1EF6 (0560)
                gameTex = RenderGameFrame(target, game, bank, textures, palette, tiles, (float)alpha, null);
            else if (WideExtra() > 0 && IsWideReady()) gameTex = _wideTarget.Texture;

            Raylib.BeginDrawing();
            Raylib.ClearBackground(Color.Black);
            Present(gameTex, Color.White);
            DrawFpsCounter();
            if (endingMode && _presentShot != null && !snapshot && game.Dying && game.EndPhase == endShotPhase && ++endShotN >= endShotAt) { PresentShot(); done = true; }   // depuracion: --ending --present-shot=ruta [--end-shot-phase=3|4] [--end-shot-at=N]: captura de la ventana tras N pasos de esa fase del fin de nivel final y sale
            if (snapshot)
            {
                PresentShot();
                Console.WriteLine($"snapshot: playerOff={game.PlayerOff} player=({game.CurrentX},{game.CurrentY}) cam=({game.CurCamX},{game.CurCamY}) DAA={game.Updater.RdCs(0xDAA)} ticks={game.Ticks} heapBlocks={game.Heap.NUsed} queue={game.CurQueue.Length} tiposSinPortar=[{string.Join(",", game.Updater.UnportedTypes.OrderBy(t => t))}] handlersSinPortar=[{string.Join(",", game.Updater.Unported.Select(h => "0x" + h.ToString("X4")))}]");
                if (DumpEntries) foreach (var q in game.CurQueue) Console.WriteLine($"  cola: sprite=0x{q.Sprite:X4} pal=0x{q.Seg720Byte:X2} pos=({q.X},{q.Y})");
                Image capture = Raylib.LoadImageFromTexture(target.Texture);
                Raylib.ImageFlipVertical(ref capture);
                FinishCapture(ref capture);
                Raylib.ExportImage(capture, Path.Combine(root, "TMP", "snapshot.png"));
                Raylib.UnloadImage(capture);
                done = true;
            }
            Raylib.EndDrawing(); RevealWindow();
        }

        if (perfSecs > 0) { double el = perfClock.Elapsed.TotalSeconds; Console.WriteLine($"perf: {el:F2} s, frames={perfFrames} fps={perfFrames / el:F1}, pasosJuego={stepper.Steps} ({stepper.Steps / el:F2}/s), pasosMenu={perfMenuSteps} ({perfMenuSteps / el:F2}/s), esperado 23.33/s"); }
        Raylib.UnloadRenderTexture(target);
        SoundBank.Unload();
        OptionsOverlay.UnloadFonts();
        Raylib.CloseWindow();
    }

    // 28B3 (observed): 64 bandas de 3 filas, 240 px desde x=40, indice de color 0xC0+banda; resto a 0.
    // Paleta 0xC0..0xFF con li_rgb.rgb da magenta (hypothesis refutada); la carga real (27F4: cx=0x40, dx=[126]) no esta portada -> degradado PENDIENTE, fondo negro.
    static void DrawRedefineBackground()
    {
        if (menuBg == null) return;
    }

    static MenuFont? menuFont;
    static MenuBackground? menuBg;
    static string menuLayers = "";

    // Texto del menu: cs:07C1/07E7/0823/083A/086A/0877 impresas con F388 + cset.xun (MenuFont). Titulo "options$" (cs:07D1): 2537 (ascii.xun), dibujado en MenuScene.DrawOptionsTitle2537.
    // Resaltado (solo menu principal): 2712 (bytes 2712-2750, observed) pone [30A]=8 en la fila [774] cuando [41E7]&4 (parpadeo; aqui 8 pasos logicos de periodo desde el reloj).
    // Opciones: su handler 2751 (2751-276B) solo imprime titulo (2537) y las filas (28EA) SIN resaltado; la fila activa la marca el cursor (sprite 5C04, MenuScene.Cursor2BFB).
    static void DrawMenu(Menu m)
    {
        if (menuFont == null) return;
        int pal = ((int)(Raylib.GetTime() * 70 / 3) & 4) != 0 ? 8 : 0;
        int P(int r) => r == m.Row && m.Current == Menu.Screen.Main ? pal : 0;
        if (m.JoyRedef != null)
        {
            menuFont.Print(0x2C / 8, 0x0A, KeyRedefiner.Title);
            for (int i = 0; i < JoyRedefiner.Prompts.Length && i <= m.JoyRedef.Index; i++)
            {
                var (label, col, y) = JoyRedefiner.Prompts[i];
                menuFont.Print(col, y, label);
                if (m.JoyRedef.Shown[i] != null) menuFont.Print(col + label.Length + 1, y, m.JoyRedef.Shown[i]);
            }
            return;
        }
        if (m.Redef != null)
        {   // 2570: titulo cs:0784 (ascii.xun pendiente; MenuFont, hypothesis x=0x2C,y=0x0A) y etiquetas cs:0792 en (col,y) del original; tecla elegida en col+len+1.
            menuFont.Print(0x2C / 8, 0x0A, KeyRedefiner.Title);
            for (int i = 0; i < KeyRedefiner.Prompts.Length && i <= m.Redef.Index; i++)
            {
                var (label, col, y) = KeyRedefiner.Prompts[i];
                menuFont.Print(col, y, label);
                if (m.Redef.Shown[i] != null) menuFont.Print(col + label.Length + 1, y, m.Redef.Shown[i]);
            }
            return;
        }
        if (m.Current == Menu.Screen.Main)
        {
            menuFont.Print(15, 4, "start  game", P(0));
            menuFont.Print(17, 14, "options", P(1));      // 91 0E, texto en cs:07D1
            menuFont.Print(13, 24, "exit to windows", P(2));
            return;
        }
        // Opciones (2751/28FC con [2C7]=1, fijado por 2C5B en 26E9; DB42 -> DC12 -> buffer [12E] 288x160): el texto va al buffer y 1F0C lo copia a VRAM (x+[780]=16, y+[782]=32).
        // Los datos de cs:07E7 son coordenadas de buffer: x_vram = col*8+16, y_vram = y+32 (observed en bytes; el menu principal usa [2C7]=0 = VRAM directa).
        const int ox = MenuScene.OffX / 8, oy = 32;
        // Filas logicas del original (Menu.VisibleOptionRows): 0 redefine keys (12,38), 1 difficulty (10,50)+valor (22,50), 2 controls (9,62)+valor (19,62), 3 music (12,74)+valor (19,74), 4 sfx (14,86)+valor (19,86), 5 exit (16,98).
        // Con filas ocultas, las visibles se compactan hacia arriba (misma separacion de 12 px que usa el cursor 2BFB = 12*[774]).
        int[] lx = { 12, 10, 9, 12, 14, 16 }; string[] lt = { "redefine keys", "difficulty:", "controls:", "music:", "sfx:", "exit" };
        for (int vi = 0; vi < Menu.VisibleOptionRows.Length; vi++)
        {
            int lr = Menu.VisibleOptionRows[vi], y = 38 + 12 * vi + oy;
            menuFont.Print(lx[lr] + ox, y, lt[lr], P(vi));
            switch (lr)
            {
                case 1: menuFont.Print(22 + ox, y, m.Difficulty switch { 0 => "easy", 1 => "norm", _ => "hard" }); break;   // cs:0823: 96 32
                case 2: menuFont.Print(19 + ox, y, m.Cfg.ModeText()); break;                                                 // cs:083A: 93 3E
                case 3: menuFont.Print(19 + ox, y, m.MusicOn ? "on" : "off"); break;                                         // cs:086A/0871: 93 4A
                case 4: menuFont.Print(19 + ox, y, m.SfxOn ? "on" : "off"); break;                                           // cs:0877: 93 56
            }
        }
    }

    static ParallaxBg? parallax;

    // D998 (9F2F, ax = [41FF]+1): ax==0 ([41FF]==0xFFFF, muerte) -> relleno solido con [2C0] (D99C-D9BB); si no (fin de tiempo, [41FF]==0) -> degradado D9BC-DA08
    // con color inicial [30E] y banda [310] filas (dither: banda, 1 fila c+1, 1 fila c, c+1...). Filas = [2DF] (160), ancho = [2E6] (288) en el viewport (Hud.ViewX/ViewY).
    // Valores [2C0]/[30E]/[310]: se leen de la imagen cs (hypothesis: ningun escritor hallado por patron de bytes; imagen = 0 / 0xC0 / 1).
    static void DrawDeathBackground(EntityUpdater u, Color[] pal, int we = 0)
    {
        int rows = Math.Min((int)u.RdCs(0x2DF), Hud.ViewH); if (rows <= 0) rows = Hud.ViewH;
        Color C(int i) => pal[i & 0xFF];
        void Row(int r, int c) { if (we > 0) Raylib.DrawRectangle(0, Hud.ViewY + r, ScreenWidth + 2 * we, 1, C(c)); else Raylib.DrawRectangle(Hud.ViewX, Hud.ViewY + r, Hud.ViewW, 1, C(c)); }   // WIDESCREEN: ancho completo
        if ((ushort)(u.RdCs(0x41FF) + 1) == 0)
        {
            int c = u.RdCs(0x2C0) & 0xFF;
            for (int r = 0; r < rows; r++) Row(r, c);
            return;
        }
        int col = u.RdCs(0x30E) & 0xFF, band = u.RdCs(0x310), left = rows, y = 0;
        while (true)
        {
            int bx = band;
            if (bx != 0)
            {
                do { Row(y++, col); if (--left == 0) return; } while (--bx != 0);       // D9D8-D9E5
                Row(y++, col + 1); if (--left == 0) return;                              // D9E7-D9F4
            }
            Row(y++, col); col++; if (--left == 0) return;                               // D9F9-DA05
        }
    }
    // WIDESCREEN (menu, opciones, redefinir teclas, mapa 29A8 y carpeta 2ADB; no esta en el original): mismo tratamiento de ancho que el gameplay (textura ancha 320+2e, WideDst/WideSrc).
    // El fondo (drawBgWide(shift, anchoTextura)) cubre todo el ancho y el resto (sprites de la escena, titulo y texto del menu: drawFg) se dibuja trasladado 'shift' = WideHudShift,
    // es decir, el area 4:3 original queda centrada en la ventana (mismo desplazamiento que el HUD). 'target' recibe siempre el dibujo 4:3 original (overlay Tab, capturas, fundidos).
    static Texture2D RenderSceneFrame(RenderTexture2D target, Action drawBg, Action<int, int> drawBgWide, Action drawFg)
    {
        Raylib.BeginTextureMode(target); Raylib.ClearBackground(new Color(0, 0, 0, 255)); drawBg(); drawFg(); Raylib.EndTextureMode();
        int e = WideExtra();
        if (e <= 0) return target.Texture;
        EnsureWideTarget(e);
        int sh = WideHudShift();
        Raylib.BeginTextureMode(_wideTarget); Raylib.ClearBackground(new Color(0, 0, 0, 255));
        drawBgWide(sh, ScreenWidth + 2 * e);
        Rlgl.DrawRenderBatchActive(); Rlgl.PushMatrix(); Rlgl.Translatef(sh, 0f, 0f);
        // Ventana de recorte de sprites del menu (buffer 288 en x original 16..304): ampliada a los bordes de la ventana ancha (texW = 320 + 2e; en coordenadas de buffer: -(sh+OffX) .. texW-sh-OffX).
        (MenuScene.WideClipL, MenuScene.WideClipR) = MenuWideExtent();
        drawFg();
        MenuScene.WideClipL = MenuScene.WideClipR = 0;
        Rlgl.DrawRenderBatchActive(); Rlgl.PopMatrix();
        Raylib.EndTextureMode();
        return _wideTarget.Texture;
    }
    // Columnas de buffer (x 0..288, trasladado OffX en la pantalla de escena) que quedan fuera del recorte original a cada lado hasta los bordes de la ventana ancha; (0,0) en ORIGINAL.
    static (int L, int R) MenuWideExtent()
    {
        int e = WideExtra(); if (e <= 0) return (0, 0);
        int sh = WideHudShift();
        return (Math.Max(0, sh + MenuScene.OffX), Math.Max(0, ScreenWidth + 2 * e - sh - MenuScene.OffX - MenuScene.BufW));
    }
    static bool IsWideReady() => _wideE == WideExtra() && _wideTarget.Texture.Id != 0;
    // Dibuja un fotograma de gameplay. ORIGINAL/NO: en 'target' (320x200) como siempre. WIDESCREEN: en la textura ancha (el mundo cubre todo el ancho) y ademas copia el
    // area original a 'target' (con las franjas laterales del viewport en negro, igual que el original) para que fundidos/transiciones/overlay sigan teniendo la ultima imagen 4:3.
    // Devuelve la textura que hay que presentar. 'extra' = texto/overlays que se dibujan encima (en coordenadas originales).
    static Texture2D RenderGameFrame(RenderTexture2D target, GameState game, SpriteBank bank, Dictionary<(SpriteFrame, byte), Texture2D> textures, Color[] palette, TileCache tiles, float alpha, Action? extra)
    {
        int e = WideExtra();
        if (e <= 0)
        {
            Raylib.BeginTextureMode(target); Raylib.ClearBackground(new Color(0, 0, 0, 255)); Render(game, bank, textures, palette, tiles, alpha); extra?.Invoke(); Raylib.EndTextureMode();
            return target.Texture;
        }
        EnsureWideTarget(e);
        Raylib.BeginTextureMode(_wideTarget); Raylib.ClearBackground(new Color(0, 0, 0, 255));
        // Sin traslacion: el area original ocupa las columnas 0..320 de la textura ancha (= mismas coordenadas que en ORIGINAL) y las 2e columnas extra van a la derecha.
        Render(game, bank, textures, palette, tiles, alpha, e);
        if (extra != null) { Rlgl.PushMatrix(); Rlgl.Translatef(WideHudShift(), 0f, 0f); extra(); Rlgl.DrawRenderBatchActive(); Rlgl.PopMatrix(); }   // texto de pausa/aborto: en la fila del HUD, centrado con el panel
        Raylib.EndTextureMode();
        Raylib.BeginTextureMode(target);
        Raylib.DrawTexturePro(_wideTarget.Texture, new Rectangle(0, 0, ScreenWidth, -ScreenHeight), new Rectangle(0, 0, ScreenWidth, ScreenHeight), Vector2.Zero, 0f, Color.White);
        Raylib.DrawRectangle(0, Hud.ViewY, Hud.ViewX, Hud.ViewH, Color.Black);
        Raylib.DrawRectangle(Hud.ViewX + Hud.ViewW, Hud.ViewY, ScreenWidth - Hud.ViewX - Hud.ViewW, Hud.ViewH, Color.Black);
        game.Hud?.Draw(palette, HudTex(bank, textures, palette), false);   // la copia 4:3 lleva el HUD SIN desplazar (en la textura ancha va centrado en la ventana)
        extra?.Invoke();
        Raylib.EndTextureMode();
        return _wideTarget.Texture;
    }
    // we = e de WideExtra (WIDESCREEN; se dibujan 2*we columnas extra a la derecha del area original, sin traslacion). 0 = comportamiento original.
    static void Render(GameState game, SpriteBank bank, Dictionary<(SpriteFrame, byte), Texture2D> textures, Color[] palette, TileCache tiles, float alpha, int we = 0)
    {
        float cxf = game.PrevCamX + (game.CurCamX - game.PrevCamX) * alpha, cyf = game.PrevCamY + (game.CurCamY - game.PrevCamY) * alpha;
        // Viewport en pantalla (16,32) 288x160 ([780]/[782], 1F0C; observed): se dibuja con la camara desplazada y el HUD tapa el exterior.
        int CameraX = (int)MathF.Round(cxf) - Hud.ViewX, CameraY = (int)MathF.Round(cyf) - Hud.ViewY;
        // WIDESCREEN (no esta en el original): al acercarse al final del nivel (camara en su maximo [186]) el ancho extra pasa de la derecha a la izquierda, de modo que el tope del nivel queda en el borde derecho de la ventana.
        int wl = we > 0 ? (game.Dying ? WideHudShift() : WideLeftShift(game.Updater, (int)MathF.Round(cxf), 2 * we)) : 0;   // Dying (spot de muerte, carteles de fin): cae desde el HUD, que esta centrado -> mismo desplazamiento X que el HUD
        CameraX -= wl; cxf -= wl;
        // 1365 -> 3057: fondo parallax detras de las celdas (docs/13, ParallaxBg.cs); interpolado con la camara y el contador [2BA]
        parallax ??= new ParallaxBg(game.Logic.Gfx, palette);
        int wr = 2 * we;   // WIDESCREEN: todo el ancho extra a la DERECHA del area original (el dibujo empieza en la coordenada original; la ventana se desplaza el ancho de la franja izquierda)
        int pl = we > 0 ? Hud.ViewX : 0, pr = we > 0 ? wr + ScreenWidth - Hud.ViewX - Hud.ViewW : 0;   // WIDESCREEN: parallax/relleno desde x=0 hasta 320+2*we (el viewport se extiende por todo el ancho)
        if (game.Dying) DrawDeathBackground(game.Updater, palette, we);   // 9F12: D998 rellena [12E]; sin parallax ni celdas
        else
        {
        int bgMode = game.Updater.RdCs(0x760);
        if (bgMode >= 7) Raylib.DrawRectangle(Hud.ViewX - pl, Hud.ViewY, Hud.ViewW + pl + pr, Hud.ViewH, palette[0x40]);   // 1365-1385 (0542): [760]>=7 (bonus) -> rellena [12E] (0x2D00 dwords = 288x160) con 0x40404040, sin parallax
        else parallax.Draw(bgMode, cxf, cyf, game.Updater.RdCs(0x2BA) - 2 + alpha, pl, pr);   // estado Cur = 053F con [2BA]=m (ya incrementado a m+1 por 05BF); Prev = m-1
        // WIDESCREEN (we=e): sin traslacion; columna 0 de la textura = mundo CameraX (igual que ORIGINAL); celdas hasta (CameraX + 320 + 2e) / 16 (TileCache.Draw); sprites: x_pantalla = x_mundo - CameraX.
        tiles.Draw(CameraX, CameraY, 0xC000, 0, wr);          // pasada 1 (32B1): todas las celdas
        }
        DrawQueue(game, bank, textures, palette, CameraX, CameraY, alpha, we);   // 9AFA (antes del jugador, 054B < 054E)
        if (!game.HidePlayer && !game.CurSprHide && bank.Player(game.SprValue, out SpriteFrame fr, out bool flip, out int xOff, out int yOff))
        {
            var pkey = (fr, (byte)0); if (!textures.TryGetValue(pkey, out Texture2D tex)) textures[pkey] = tex = BuildTexture(fr, palette);
            // 22AA-22BB: x = [+0E]-[744], y = [DAA]+[+1C] (+ att); DC0D: con xoff != 0 y volteo, x = x - w + 1 - xoff.
            float wx = game.PrevSprX + (game.CurSprX - game.PrevSprX) * alpha, wy = game.PrevSprY + (game.CurSprY - game.PrevSprY) * alpha;
            int left = (int)MathF.Round(wx - CameraX), top = (int)MathF.Round(wy + yOff - CameraY);
            if (xOff != 0) left += flip ? -fr.Width + 1 - xOff : xOff;
            var src = new Rectangle(0, 0, flip ? -tex.Width : tex.Width, tex.Height);
            Raylib.DrawTextureRec(tex, src, new Vector2(left, top), Color.White);
        }
        if (!game.Dying) tiles.Draw(CameraX, CameraY, 0x4000, 0, wr);          // pasada 2 (32BA): capa frontal sobre los sprites
        if (we > 0)   // fuera del viewport (filas del HUD y de abajo) tambien en la zona ancha: negro, como el HUD en el area 4:3
        {
            Raylib.DrawRectangle(0, 0, ScreenWidth + wr, Hud.ViewY, Color.Black);
            Raylib.DrawRectangle(0, Hud.ViewY + Hud.ViewH, ScreenWidth + wr, ScreenHeight - Hud.ViewY - Hud.ViewH, Color.Black);
        }
        // WIDESCREEN: el panel del HUD (area original 0..320) se centra en la ventana: desplazamiento entero en pixeles virtuales = centro de la ventana (en la textura ancha) - 160.
        if (we > 0) { Rlgl.PushMatrix(); Rlgl.Translatef(WideHudShift(), 0f, 0f); }
        game.Hud?.Draw(palette, HudTex(bank, textures, palette), we > 0);
        if (we > 0) { Rlgl.DrawRenderBatchActive(); Rlgl.PopMatrix(); }
    }
    // Desplazamiento a la izquierda (px virtuales) del dibujo del mundo en WIDESCREEN: -16 lejos del final (el borde izquierdo de la ventana = borde izquierdo del viewport original: inicio OPOO..WWW); 16 + 2e (= ancho extra) con la camara en su maximo (cs:186, F4AF/1482).
    internal static int WideLeftShift(EntityUpdater u, int cam, int wr) => Math.Clamp(cam - (short)u.RdCs(0x186) + Hud.ViewX + wr, -Hud.ViewX, Hud.ViewX + wr);
    static Func<int, Texture2D> HudTex(SpriteBank bank, Dictionary<(SpriteFrame, byte), Texture2D> textures, Color[] palette) => i =>
    {
        var fr = bank.Frames[i]; var k = (fr, (byte)0);
        if (!textures.TryGetValue(k, out Texture2D t)) textures[k] = t = BuildTexture(fr, palette);
        return t;
    };
    // Desplazamiento X (pixeles virtuales) del panel HUD en WIDESCREEN: centro de la ventana = _content.X + content.W/2 + barra_virtual = _content.X + (ancho_ventana/escala)/2; shift = centro - ScreenWidth/2.
    static int WideHudShift()
    {
        return (int)MathF.Round(_content.X + _content.W / 2f + SideBarVirtual() - ScreenWidth / 2f);
    }

    // 9B34-9BC8 + DC0D: cada entrada (word, pal [30A], x, y) mundo; lista de fram.dat: x = qx-cam (+xoff; con volteo x-w+1-xoff si xoff != 0), y = qy-cam + dy (NO acumula: 9BC4 jmp 9B97 restaura [2EC]).
    // Stub: ids cuyo indice no esta cargado (fuera del banco comun + sprites de nivel [760]) no se dibujan.
    static void DrawQueue(GameState game, SpriteBank bank, Dictionary<(SpriteFrame, byte), Texture2D> textures, Color[] palette, int camX, int camY, float alpha, int we = 0)
    {
        var cur = game.CurQueue; var prev = game.PrevQueue;
        var used = new bool[prev.Length];
        var signIds = game.Updater.SignEnts; List<(Texture2D Tex, float X, float Y, bool Flip, int Sign, int W)>? items = we > 0 ? new() : null;   // WIDESCREEN: se calculan las posiciones antes de dibujar para centrar el cartel
        if (signIds.Count == 0) Array.Clear(game.SignCenterX);
        for (int i = 0; i < cur.Length; i++)
        {
            QueuedSprite q = cur[i];
            var (qx, qy) = Interp.QueuePos(prev, cur, i, alpha, used);   // pareja por entidad (disparos, enemigos) o por sprite; ver Interp.cs
            bool flip = (q.Sprite & 0x8000) != 0;
            float y0 = MathF.Round(qy - camY);
            foreach (var (fr, xOff, dy) in bank.FramParts(q.Sprite))
            {
                float y = y0 + dy;                                  // 9B97-9B9C: [2EA]/[2EC] se restauran a (cx,dx) en CADA parte (jmp 9B97 desde 9BC4): dy NO se acumula
                if (fr == null) continue;
                float x = MathF.Round(qx - camX);
                if (xOff != 0) x += flip ? -fr.Width + 1 - xOff : xOff;
                var key = (fr, (byte)q.Seg720Byte);
                if (!textures.TryGetValue(key, out Texture2D tex)) textures[key] = tex = BuildTexture(fr, palette, (byte)q.Seg720Byte);
                if (items != null) { items.Add((tex, x, y, flip, q.Ent != 0 && signIds.TryGetValue(q.Ent, out int sg) ? sg + 1 : 0, tex.Width)); continue; }
                Raylib.DrawTextureRec(tex, new Rectangle(0, 0, flip ? -tex.Width : tex.Width, tex.Height), new Vector2(x, y), Color.White);
            }
        }
        if (items == null) return;
        // WIDESCREEN: cada cartel/mensaje (grupo: inicio de nivel, bonus, jaula) se centra en la ventana: desplazamiento = centro de la ventana (misma formula que el HUD: ScreenWidth/2 + WideHudShift) - centro del grupo (caja de sus sprites, fijada al primer dibujo).
        var signShift = new int[game.SignCenterX.Length + 1];
        for (int g = 0; g < game.SignCenterX.Length; g++)
        {
            var grp = items.Where(t => t.Sign == g + 1).ToList();
            if (grp.Count == 0) { game.SignCenterX[g] = null; continue; }
            if (g == 3) game.SignCenterX[g] = ScreenWidth / 2f;   // CONGRATULATIONS (7C92): las letras entran deslizandose desde la izquierda (x=-230..10) y se detienen en la caja [40,280] (observed): se centra la caja de reposo, no la del primer dibujo
            else if (g == 4)   // creditos (45AD): las letras salen apiladas desde x=ancla y se abren hacia la izquierda hasta 16 px/letra (tabla 4630); se centra la caja con la apertura maxima de la linea: [ancla-16n, ancla-16+Wmax]
            {
                float a = game.Updater.CreditsX - camX; int n = game.Updater.CreditsLen;
                game.SignCenterX[g] = (2 * a - 16 * (n + 1) + grp.Max(t => t.W)) / 2f;
            }
            else if (g == 5) game.SignCenterX[g] = (grp.Min(t => t.X) + grp.Max(t => t.X + t.W)) / 2f;   // LEVEL COMPLETED (7C86): las letras (anims 5518-558A de 1 cuadro; path 7A9C-7AC8 solo mueve Y, dx=0) se encolan con x = X+[744] y se dibujan con la camara interpolada, que aun se desplaza al terminar el nivel; el centro del primer dibujo no vale despues: se recalcula en cada fotograma (solo render)
            else game.SignCenterX[g] ??= (grp.Min(t => t.X) + grp.Max(t => t.X + t.W)) / 2f;
            signShift[g + 1] = (int)MathF.Round(ScreenWidth / 2f + WideHudShift() - game.SignCenterX[g]!.Value);
        }
        foreach (var t in items)
            Raylib.DrawTextureRec(t.Tex, new Rectangle(0, 0, t.Flip ? -t.Tex.Width : t.Tex.Width, t.Tex.Height), new Vector2(t.X + signShift[t.Sign], t.Y), Color.White);
    }

    static Texture2D BuildTexture(SpriteFrame frame, Color[] palette, byte pal = 0)
    {
        Image image = Raylib.GenImageColor(frame.Width, frame.Height, new Color(0, 0, 0, 0));
        for (int y = 0; y < frame.Height; y++)
        {
            for (int x = 0; x < frame.Width; x++)
            {
                byte index = frame.Pixels[y * frame.Width + x];
                if (index != 0) Raylib.ImageDrawPixel(ref image, x, y, palette[(byte)(index + pal)]);   // blitter: nibble/byte + [30A]
            }
        }
        Texture2D texture = Raylib.LoadTextureFromImage(image);
        Raylib.UnloadImage(image);
        return texture;
    }
}

public sealed partial class GameState
{
    public readonly EntityHeap Heap = new();
    public readonly EntityUpdater Updater;
    public readonly PlayerLogic Logic;           // FUNC_PlayerUpdate_BF4D y rutinas hijas (lógica del original)
    public ushort PlayerOff;
    public readonly BlockTransition Trans;       // 1FD2/201C/2009: transicion por bloques 8x8 (BlockTransition.cs)
    public bool TransitionStart;                 // 1EF6 con [41FF]==0 y [D86]!=0: Program ejecuta 2009 (bloqueante) antes de seguir
    public float PreviousX, PreviousY, CurrentX, CurrentY;
    public readonly CameraLogic Cam;
    public float PrevCamX, PrevCamY, CurCamX, CurCamY;      // cs:744/746 (1D13), interpolados en el render
    public int Ticks;
    public Hud? Hud;                                         // HUD del nivel (Hud.cs); null en las pruebas sinteticas
    public ushort SprValue;                                  // cs:[4233]: frame (bits 0-12) + volteo (bit 15) del jugador
    public QueuedSprite[] PrevQueue = Array.Empty<QueuedSprite>(), CurQueue = Array.Empty<QueuedSprite>();   // cola 71C (9A7F), dibujada por 9AFA/9B34
    public readonly float?[] SignCenterX = new float?[8];    // WIDESCREEN (render): centro X (px de la textura ancha) de cada grupo de cartel (0 inicio de nivel, 1 bonus, 2 jaula, 3 CONGRATULATIONS, 4 creditos, 5 LEVEL COMPLETED, 6 UNUSED TIME BONUS, 7 COOLNESS BONUS), fijado al primer dibujo (creditos: recalculado por linea)
    public bool CurSprHide;                                  // 2291: jugador oculto este paso (parpadeo)
    public float PrevSprX, PrevSprY, CurSprX, CurSprY;       // posicion mundo de dibujo: ([+0E], [DAA]+[+1C]+camY)

    // Alta del jugador (FUNC_PlayerSpawn_BE5E) con la posición inicial del nivel 0; X/Y se leen de la entidad (+0E/+10).
    public GameState(string zxPath, int demoMode = 0, int startLevel = -1)
    {
        byte[] zxBytes = GameVersion.LoadZx(zxPath);
        Updater = new EntityUpdater(zxBytes, Heap) { Difficulty41D7 = Program.InitialDifficulty };
        Logic = new PlayerLogic(Updater);
        Trans = new BlockTransition(Updater, Path.GetDirectoryName(Path.GetFullPath(zxPath))!);
        Updater.Seg714 = Logic.Seg714;                                          // tabla de objetos del nivel para FreeSlot_98E1 (cs:98E1)
        Updater.WrCs(0x424F, (ushort)demoMode);                                 // 26C2: modo demo (0 = interactivo, 3 = rec.dat, 5 = sin entrada)
        Logic.LoadLevel(Path.GetDirectoryName(Path.GetFullPath(zxPath))!, startLevel >= 0 ? startLevel : demoMode);   // 1386: [41D9]=[424F] (nivel 0 si interactivo); 13C8 + ficheros (docs/16 sec. 13)
        PaletteGradient.Apply_D8C7(Updater, Logic.Gfx.Rgb);                     // 1239 (carga de nivel): degradado 0xC0.. de [126]
        if (startLevel < 0) Updater.WrCs(0xD8C, 1);                             // 1386 (050A): [D8C]=1 (partida nueva); con nivel explicito (0510) queda 0
        Run_1538();                                                             // 051B call 1538 (antes de 140A): 159C -> 2006 (1FD2 + 2009)
        Updater.WrCs(0x14C, 1);                                                 // 145B (140A, 0510): reloj de segundos en marcha ([14C] vale 0 en la imagen)
        PlayerOff = demoMode == 0 && startLevel <= 0 ? Updater.SpawnPlayer(PlayerPhysics.StartX, PlayerPhysics.StartY)
                                  : Updater.SpawnPlayer(Updater.RdCs(0x41E3), Updater.RdCs(0x41E5));   // BE5E: inicio de nivel desde [41E3]/[41E5] (nivel 0 = 124,751)
        Updater.BuildFramBoxes_9C4E();                                          // 0FF2/0FF5: cajas de colision de frames (9C4E + 9C62 -> 9C88) tras cargar fram.dat y los sprites
        if (Program.DemoEntities) Entities.SpawnEntityList(zxBytes, Heap);      // cs:[7C86]->85D2 es la lista de "LEVEL COMPLETED"+botella (observed en snapshot), NO la del nivel 0: solo con --demo-entities
        CurrentX = (short)Heap.Rd16(PlayerOff + 0x0E);
        CurrentY = (short)Heap.Rd16(PlayerOff + 0x10);
        PreviousX = CurrentX;
        PreviousY = CurrentY;
        Cam = new CameraLogic(Updater);
        Cam.Init_14E1();                                                        // 14E1-1528
        Trans.Arm_1FD2();                                                       // 1532 call 1FD2 (final de 140A)
        Cam.Update_1D13();                                                      // 0527 (unica llamada al entrar)
        LevelStartSign_2384();                                                  // 052A
        ApplyCamOverride();
        UpdateSprite();
        PrevSprX = CurSprX; PrevSprY = CurSprY;
        CurCamX = PrevCamX = (short)Updater.Cam744; CurCamY = PrevCamY = (short)Updater.Cam746;
    }

    // 1538-15B5: transicion de inicio de nivel. [D8C]!=0 (1a carga tras 1386): [D8C]=0 y rama 155C-1594 (dibujo DC0D de los sprites 8 y 0x170, NO portada; hypothesis: sin efecto en el
    // area de juego, paleta negra). [D8C]==0: D998 (rellena [12E] con [2C0]) y 159C call 2006 = 1FD2 (consume un F56D, igual que el de 1532) + 2009 hasta [D86]==0 (N pasos 201C,
    // cada uno F514([D8A])). Los pasos solo copian [12E]=negro a VRAM con paleta negra: el efecto visible es el retardo N*[D8A] vblancos de 70 Hz (Program lo espera).
    void Run_1538()
    {
        if (Updater.RdCs(0xD8C) != 0) { Updater.WrCs(0xD8C, 0); return; }       // 154D-1554
        Trans.Arm_1FD2();                                                       // 2006 call 1FD2
        StartDelayTicks70 = Trans.N * Math.Max(0, Trans.Ticks70PerStep);        // 2009-2019: N x F514([D8A])
        Trans.Finish();
    }
    public int StartDelayTicks70;               // vblancos de 70 Hz pendientes de la transicion 1538 (Program los consume antes del primer paso)

    void ApplyCamOverride()
    {
        if (Program.CamOverrideX is int x) Updater.Cam744 = (ushort)x;
        if (Program.CamOverrideY is int y) Updater.Cam746 = (ushort)y;
    }

    // 2384: cartel de inicio de nivel: si [41F1]==0 y [41D9]<0xB -> 9972 con ptr en 7C50+2*[41D7] (listas 7C96/7D38/7DDA).
    void LevelStartSign_2384()
    {
        if (Updater.RdCs(0x41F1) != 0 || Updater.RdCs(0x41D9) >= 0xB) return;
        foreach (var k in Updater.SignEnts.Where(kv => kv.Value == 0).Select(kv => kv.Key).ToList()) Updater.SignEnts.Remove(k); SignCenterX[0] = null;
        Updater.MarkSign(Updater.SpawnList((ushort)(0x7C50 + 2 * Updater.RdCs(0x41D7))), 0);   // WIDESCREEN: ids para centrar el cartel al dibujar (no afecta a la logica)
    }

    // Un paso lógico (3 tics): teclado -> cs:[214..21E]; 2172 despacha los handlers (el del jugador es BF4D); 05BF avanza [2BA]/[41E7].
    public void Step(bool left, bool right, bool up, bool down, bool fire, bool jump, ControlMap? cm = null)
    {
        KeyTableMap = cm;
        if (GameOver || PausedMsg || AbortAsk) return;                          // 0674 ya decidido / bucles bloqueantes de pausa y Esc (Program los atiende)
        HoldLastFrame = false;                                                  // 0533: primer fotograma del nivel nuevo (1EF6 en 0560 lo mezcla sobre la imagen vieja)
        if (Dying)                                                             // dentro de 9F12 (animacion de muerte / fin de tiempo / fin de nivel)
        {
            if (EndKind == 3)                                                   // 9F1D F3B1: entrada leida en cada iteracion (9772 espera [21C])
            {
                if (cm != null) { cm.Step(); Logic.SetControls(cm); } else Logic.SetKeys(left, right, up, down, fire, jump);
            }
            StepDying(); return;
        }
        PreviousX = CurrentX;
        PreviousY = CurrentY;
        PrevCamX = CurCamX; PrevCamY = CurCamY;
        PrevSprX = CurSprX; PrevSprY = CurSprY;
        if (cm != null) { cm.Step(); Logic.SetControls(cm); }              // --controlmap: F3B1/F476 (ControlMap) -> cs:[214..226]
        else Logic.SetKeys(left, right, up, down, fire, jump);
        PrevQueue = CurQueue;
        Updater.SpriteQueue.Clear(); Updater.SpriteQueueBack.Clear();                                            // cola de sprites (cs:[421F]) vacia al inicio del paso
        // 0539 call 1823: barrido de la tabla .obt (cs:[714]) con la camara; cada entrada nueva se genera (A1C8+tipo). Tipos sin portar: Updater.UnportedTypes.
        Updater.WideLeft = Program.WideExtra() > 0 ? Math.Max(0, Program.WideLeftShift(Updater, (short)Updater.Cam744, 2 * Program.WideExtra())) : 0; Updater.WideRight = 2 * Program.WideExtra();                          // WIDESCREEN: ventana de activacion (barrido 1823 y 9903) ampliada a la derecha como el dibujo; 0 en ORIGINAL
        foreach (var h in ObjectTable.Sweep(Logic.Seg714, Updater.Cam744, Updater.Cam746, out _, Updater.WideRight))
        {
            int nb = Heap.NUsed; bool unp0 = Updater.UnportedTypes.Contains(h.Type);
            Updater.SpawnObjectEntry(Logic.Seg714, h.Entry, h.Type, h.X, h.Y);
            if (Program.DumpEntries)                                            // --dump-entries: volcado a TMP\entries.txt (no altera la logica)
                File.AppendAllText(Path.Combine(Program.FindProjectRoot(), "TMP", "entries.txt"), $"paso={Ticks} cam=({Updater.Cam744},{Updater.Cam746}) entrada@{h.Entry} tipo={h.Type} pos=({h.X},{h.Y}) heap {nb}->{Heap.NUsed} sinPortar={(Updater.UnportedTypes.Contains(h.Type) ? "SI" : "no")}" + Environment.NewLine);
        }
        Updater.DispatchAll_2172();
        CurQueue = Updater.SpriteQueueBack.Concat(Updater.SpriteQueue).ToArray();   // 9AFA: lista 71E primero, luego 71C
        Cam.Update_1D13();                                                      // 053F (despues de 2172)
        ApplyCamOverride();
        Logic.EndOfStep();
        CurrentX = (short)Heap.Rd16(PlayerOff + 0x0E);
        CurrentY = (short)Heap.Rd16(PlayerOff + 0x10);
        CurCamX = (short)Updater.Cam744; CurCamY = (short)Updater.Cam746;
        UpdateSprite();
        Hud?.Step();                                                            // 0554 -> 1A38: puntos pendientes y tiempo
        if (Trans.Active && Updater.RdCs(0x41FF) == 0) TransitionStart = true;   // 0560 call 1EF6 -> 1F07 jmp 2009
        if (PausePressed && Updater.RdCs(0xD80) == 0 && Updater.RdCs(0x424F) == 0) Pause_2312();   // 0569 call 2312
        if (Updater.RdCs(0x420F) != 0 && Updater.RdCs(0x41F1) == 0x64) { LevelComplete_0685(); Ticks++; return; }   // 05E2-05F0: nivel bonus ([420F]!=0) con [41F1]==0x64 -> je 0685
        if (Updater.RdCs(0x41FD) != 0) { LevelComplete_0685(); Ticks++; return; }   // 05F4 jne 0685 (antes de 062C)
        if (Updater.RdCs(0x41FF) != 0 || Updater.RdCs(0x41DB) == 0) PlayerDeath_069D();   // 062C-063A
        else if (EscDown && !PausedMsg && Updater.RdCs(0x424F) == 0) AbortPrompt_063C();   // 063C-0642 (Esc)
        Ticks++;
    }

    // Fin de nivel (observed, zx.bum): A80A -> 9952 pone [4209]=([41D9]+1, 0 si >=0xB y [4213]=FFFF) y [41FD]=FFFF; 05F4 jne 0685 -> 42DB (pantalla de bonus, NO portada)
    // -> 0688: [4215]!=0 -> 0674 (menu) | 4A6D: [420D]==0 ? [41D9]=[4209],[420F]=0 : [41D9]=[41EB]+0xB (nivel de bonus), [420D]=0,[420F]=FFFF -> [4229]=0 -> jmp 0510 (13C8, 2ADB, 0FBF, 1538, 140A...).
    // NextLevel >= 0: Program crea el estado del nivel indicado (GameState(startLevel)) conservando vidas/puntos/continues. EndOfGame: GameOver+FadeOut (0674).
    public int NextLevel = -1;
    public bool LevelCompleted;
    void LevelComplete_0685()
    {
        LevelCompleted = true;
        LevelEnd_42DB();                                                        // 0685 call 42DB (LevelEnd.cs); 0688-0693/4A6D en FinishLevelEnd
    }

    // true: vidas agotadas sin continues -> 0674 (fundido E843 y vuelta al bucle externo 04FE/menu). Lo consume Program.
    public bool GameOver;

    // Animacion de muerte / fin de tiempo: 9DA8 + bucle bloqueante 9F12 representado como estado (un paso logico por iteracion).
    public bool Dying;              // dentro de 9F12 (Step = StepDying)
    public bool HidePlayer;         // entre 9DA8 y la primera iteracion de 9F12 aun no hay dibujo
    public bool DyingTimeout;       // [41DB]!=0 en 9DDE (energia): rama 9DE6 (anim 4D36/4DC0, 54B4); [41DB]==0 (fin de tiempo): rama 9E15 (50F2, 589A, 5956)
    public int DyingSteps;          // iteraciones de 9F12 ejecutadas (prueba)

    // Ruta de muerte / fin de tiempo 069D-06B8 + 9DA8 (observed). Se entra con [41FF]!=0 o [41DB]==0. Deja el estado Dying; el resto (9E4F...) en FinishDeath_9E4F.
    // NO portado: 1FD2/201C (bloques 8x8, [D86] siempre 0), animacion de fin de partida (9E72-9EF8), 4796 (texto/anim de continue: 761C/9972/4A67), fundido E843.
    void PlayerDeath_069D()
    {
        Updater.WrCs(0x14C, 0); Updater.WrCs(0x4203, 3); Updater.WrCs(0x4229, 0xFFFF);   // 069D-06B2
        Updater.SpriteQueue.Clear(); Updater.SpriteQueueBack.Clear();           // 9A4E (06B2)
        Heap.NUsed = 0; Heap.Wr16(0, 0x1000);                                   // 20A1 (06B5 y 9DAB): vacia el heap de entidades
        Trans.Arm_1FD2();                                                       // 9DA8 call 1FD2 (observed: solo se consume en la 1a iteracion de 9F12 si [41FF]==0 (fin de tiempo); en muerte por energia 140A (1532) lo re-arma antes de usarlo)
        PlayerOff = Updater.SpawnPlayer(Updater.RdCs(0x41E3), Updater.RdCs(0x41E5));   // 9DAE BE5E (pasa a ser el bloque 0)
        Heap.Wr16(PlayerOff + 6, 0x9FE2);                                       // 9DB6-9DB9 handler de animacion
        Heap.Wr16(PlayerOff + 0x0E, 0x90); Heap.Wr16(PlayerOff + 0x10, 0x58);   // 9DBD-9DD7 posicion en pantalla (camara 0)
        Updater.Cam744 = 0; Updater.Cam746 = 0;                                 // 9EF9-9F0A
        Updater.WrCs(0xDA8, 0x90); Updater.WrCs(0xDAA, 0x58);
        DyingTimeout = Updater.RdCs(0x41DB) != 0;                               // 9DDE-9DE4 (cmp [41DB],0; je 9E15 -> 50F2 si 0; si no 4D36)
        if (DyingTimeout)
        {
            Updater.SetAnim7651(PlayerOff, Updater.RdCs(0x41F9) == 0 ? (ushort)0x4DC0 : (ushort)0x4D36);   // 9DE6-9DF4
            Heap.Spawn9608(0, 0x54B4, 0, 0x18, 0);                              // 9DF7-9E0A (ax=0 tras 9EF9)
            if (Updater.RdCs(0xD90) != 0 && (short)Updater.RdCs(0xD8E) >= 2) { SoundBank.PlayMusic(8); Updater.WrCs(0x152, 1); }   // 9E0D 246F(ax=8)
        }
        else
        {
            ushort ex = Heap.Rd16(PlayerOff + 0x0E), ey = (ushort)(Heap.Rd16(PlayerOff + 0x10) + 0x0E);   // 9E15-9E2A
            Heap.Spawn9608(0x58, 0x589A, 0, ex, ey);                            // 9E30-9E35 (ax = y del jugador = 0x58); esta entidad pone [41D5]=-1
            Updater.SetAnim7651(PlayerOff, 0x50F2);                             // 9E38-9E3B animacion de muerte del jugador
            Heap.Spawn9608(0x58, 0x5956, 0, ex, ey);                            // 9E3E-9E43
            if ((short)Updater.RdCs(0xD8E) >= 2) { SoundBank.PlayMusic(0xD); SoundBank.PlayMusic(0xD); Updater.WrCs(0x152, 1); }   // 9E46/9E49 2460 x2 -> 2477(ax=0xD)
        }
        EnterDying();
    }

    // Estado comun tras preparar una escena de 9F12 (muerte, fin de tiempo, fin de partida, continue).
    void EnterDying()
    {
        Dying = true; HidePlayer = true; DyingSteps = 0;
        CurrentX = PreviousX = (short)Heap.Rd16(PlayerOff + 0x0E);
        CurrentY = PreviousY = (short)Heap.Rd16(PlayerOff + 0x10);
        CurQueue = PrevQueue = Array.Empty<QueuedSprite>();
        CurCamX = PrevCamX = CurCamY = PrevCamY = 0;
        UpdateSpriteLoop_226B(); PrevSprX = CurSprX; PrevSprY = CurSprY;
    }

    // Una iteracion de 9F12 (9F12-9F58): [41D5]=0, inc [41E7], cam=0, 9A4E, 2172, 9AFA, 226B, 1A93 (HUD sin 3031), espera 3 tics (= un paso logico); sale con [41D5]!=0.
    // Solo dibujo (Program.DrawDeathBackground): D998 (fondo), 11EF6 (1F0C copia al viewport), 119EF. Entrada F3B1 no usada.
    void StepDying()
    {
        PreviousX = CurrentX; PreviousY = CurrentY;
        PrevCamX = CurCamX; PrevCamY = CurCamY;
        PrevSprX = CurSprX; PrevSprY = CurSprY;
        PrevQueue = CurQueue;
        Updater.WrCs(0x41D5, 0);                                                // 9F12-9F14
        Updater.WrCs(0x41E7, (ushort)(Updater.RdCs(0x41E7) + 1));               // 9F18
        Updater.Cam744 = 0; Updater.Cam746 = 0;                                 // 9F20-9F26
        Updater.SpriteQueue.Clear(); Updater.SpriteQueueBack.Clear();           // 9F32 (9A4E)
        Updater.DispatchAll_2172();                                             // 9F35
        CurQueue = Updater.SpriteQueueBack.Concat(Updater.SpriteQueue).ToArray();   // 9F38 (9AFA)
        CurCamX = CurCamY = 0;
        CurrentX = (short)Heap.Rd16(PlayerOff + 0x0E);
        CurrentY = (short)Heap.Rd16(PlayerOff + 0x10);
        UpdateSpriteLoop_226B();                                                // 9F3B (226B)
        HidePlayer = false;
        if (Trans.Active && Updater.RdCs(0x41FF) == 0) TransitionStart = true;  // 9F3E call 1EF6 (antes de 1A93)
        Hud?.Step(false);                                                       // 9F41 (11A93 -> 1A93 -> 1A38)
        Ticks++; DyingSteps++;
        if (Updater.RdCs(0x41D5) != 0)                                          // 9F50-9F56
        {
            if (EndKind == 3) LevelEndLoopDone();
            else if (EndKind == 1) FinishGameOverAnim_9EED();
            else if (EndKind == 2) FinishContinue_06E2();
            else FinishDeath_9E4F();
        }
    }

    // 9E4F-9E64 y reaparicion 06BB-0527.
    void FinishDeath_9E4F()
    {
        Dying = false; HidePlayer = false; EndKind = 0;
        Heap.NUsed = 0; Heap.Wr16(0, 0x1000);                                   // observed: 140A llama a 20A1 en 152F (antes de BE5E): se vacia aqui para que el jugador nuevo sea el bloque 0 (1D13, di=0)
        Updater.WrCs(0x41FF, 0);                                                // 9E4F-9E51 (tras la animacion 9DA8)
        if (Updater.RdCs(0x420F) != 0) { LevelComplete_0685(); return; }        // 9E55 -> ret; 06BB cmp [420F],0 / jne 0685
        Updater.WrCs(0x41F9, (ushort)(Updater.RdCs(0x41F9) - 1));               // 9E5F: dec vidas
        if ((short)Updater.RdCs(0x41F9) < 0)                                    // 9E64 jns
        {
            if (Updater.RdCs(0x4211) == 0) { StartGameOverAnim_9E72(); return; }   // 9E68 jne 9EF8 no salta: animacion de fin de partida; despues 06CD je 0674
            Updater.WrCs(0x4211, (ushort)(Updater.RdCs(0x4211) - 1));           // 06D5 continue: dec [4211], dec [41EB]
            Updater.WrCs(0x41EB, (ushort)(Updater.RdCs(0x41EB) - 1));           // 06DA
            StartContinue_4796();                                               // 06DF; al terminar (FinishContinue_06E2) -> 050D
            return;
        }
        HoldLastFrame = true;                                                   // 9F3E ultimo 1EF6 presenta el ultimo fotograma de muerte; hasta el 1EF6 de 0560 (dissolve) no se presenta nada mas
        Respawn_051E(true);
    }

    // true entre el respawn 051E (tras 9F12) y el primer paso logico del nivel nuevo (0533..0560): Program no redibuja el estado nuevo (VRAM conserva la imagen vieja); en ese paso 1EF6 dispara 2009.
    public bool HoldLastFrame;

    // 051E-0530 (140A, 18D5, BE5E, 1D13, 2384, 2460, A01C). music=false: el continue (06E2 -> 050D -> 2ADB) reproduce 2460/A01C tras la carpeta (Program, PlayLevelMusic).
    void Respawn_051E(bool music = false)
    {
        Hud?.ResetClock_140A();
        Logic.Reset_140A();                                                     // 051E: 140A (energia 7, tiempo del nivel, contadores)
        ObjectTable.ClearSpawnFlags(Logic.Seg714);                              // 0521: 18D5
        PlayerOff = Updater.SpawnPlayer(Updater.RdCs(0x41E3), Updater.RdCs(0x41E5));   // 0524: BE5E en el punto de inicio [41E3]/[41E5]
        Cam.Init_14E1();                                                        // (camara a la posicion de inicio)
        Trans.Arm_1FD2();                                                       // 1532 call 1FD2 (final de 140A, ejecutado en 051E)
        ClearKeyTable_F224();                                                   // 1535 jmp F224 (final de 140A)
        Cam.Update_1D13();                                                      // 0527 (unica llamada al reaparecer)
        LevelStartSign_2384();                                                  // 052A
        if (music) { Music2460(); Music246F((byte)Updater.RdCs((ushort)(0xA02C + 2 * Updater.RdCs(0x41D9)))); }   // 052D 2460 (cancion 0xD) + 0530 A01C (cancion del nivel cs:[A02C+2*[41D9]])
        CurrentX = PreviousX = (short)Heap.Rd16(PlayerOff + 0x0E);
        CurrentY = PreviousY = (short)Heap.Rd16(PlayerOff + 0x10);
        CurCamX = PrevCamX = (short)Updater.Cam744; CurCamY = PrevCamY = (short)Updater.Cam746;
        UpdateSprite(); PrevSprX = CurSprX; PrevSprY = CurSprY;
        CurQueue = PrevQueue = Array.Empty<QueuedSprite>();
        DeathCount++;
    }
    public int DeathCount;

    // 1535: la cola de 140A es `jmp F224` (F224-F232: cx=0x7F, si=0x18A, mov cs:[si],0 -> borra cs:[18A..208]). Esa tabla guarda una marca por scancode ([18B]=Esc, [1A3]=P; ControlMap.KeyState).
    // Sin repeticion de teclado (la ISR solo recibe make/break), una tecla mantenida no vuelve a contar hasta soltarla y pulsarla de nuevo. Program consume KeyTableCleared para Esc y P.
    public ControlMap? KeyTableMap;                                             // ControlMap del ultimo Step (modo --controlmap)
    public bool KeyTableCleared;                                                // F224 ejecutado desde la ultima consulta de Program
    void ClearKeyTable_F224()
    {
        if (KeyTableMap != null) Array.Clear(KeyTableMap.KeyState, 0, 0x7F);
        KeyTableCleared = true;
    }

    // 0 = muerte / fin de tiempo (9DA8), 1 = animacion de fin de partida (9E72), 2 = pantalla de continue (4796). Los tres usan el bucle 9F12 (Dying).
    public int EndKind;
    public bool FadeOut;            // 0674: E843 (fundido a negro de 16 vblanks) antes de volver al bucle externo; lo consume Program junto con GameOver

    // 9E72-9EF8 (observed): animacion de fin de partida, solo con vidas<0 y [4211]==0. Texto de 8 letras (lista cs:[7C5E]) + jugador con anim 4D16 + 2 entidades 59D0.
    void StartGameOverAnim_9E72()
    {
        EndKind = 1;
        Updater.WrCs(0x41D5, 0);                                                // 9E72
        Heap.NUsed = 0; Heap.Wr16(0, 0x1000);                                   // 9E79 20A1
        PlayerOff = Updater.SpawnPlayer(Updater.RdCs(0x41E3), Updater.RdCs(0x41E5));   // 9E7C BE5E
        Heap.Wr16(PlayerOff + 6, 0x9FE2);                                       // 9E7F-9E87
        Heap.Wr16(PlayerOff + 0x0E, 0x90); Heap.Wr16(PlayerOff + 0x10, 0x50);   // 9E8B-9EA5 ([2EA]=0x90, [2EC]=0x50)
        const ushort g2EA = 0x90, g2EC = 0x60;                                  // 9EA9: [2EC] += 0x10
        Updater.SetAnim7651(PlayerOff, 0x4D16);                                 // 9EAF-9EB2
        Updater.SpawnList(0x7C5E);                                              // 9EB5-9EB8: 9972 (letras, handler 99E7); restaura [2EA]/[2EC]; ax = 0x90
        Heap.Spawn9608(g2EA, 0x59D0, 0, g2EA, g2EC);                            // 9EBB-9EC0
        ushort di = Heap.Spawn9608(g2EA, 0x59D0, 0, g2EA, g2EC);                // 9EC3-9EC8
        Heap.Wr16(di + 6, 0x954E);                                              // 9ECB-9ECE
        Heap.WrB(di + 0x2E, (byte)(Heap.RdB(di + 0x2E) ^ 0xFF));                // 9ED2-9ED5 (volteo)
        if (Updater.RdCs(0xD90) != 0 && (short)Updater.RdCs(0xD8E) >= 2) { SoundBank.PlayMusic(2); Updater.WrCs(0x152, 1); }   // 9ED9 246F(ax=2)
        Updater.WrCs(0x41F9, (ushort)(Updater.RdCs(0x41F9) + 1));               // 9EDF inc vidas (-1 -> 0 durante la animacion)
        Updater.WrCs(0x762, (ushort)(Updater.RdCs(0x762) | 0x40));              // 9EE4
        Updater.Cam744 = 0; Updater.Cam746 = 0;                                 // 9F20-9F26 (primera iteracion de 9F12); [DA8]/[DAA]: hypothesis 0x90/0x58 por 9EF9 de la animacion previa 9DA8
        Updater.WrCs(0xDA8, 0x90); Updater.WrCs(0xDAA, 0x58);
        EnterDying();
    }

    // 9EED-9EF8 y 06BB-06D3: dec vidas (vuelve a -1), [762]|=0x40; [420F]==0 y [4211]==0 -> 0674.
    void FinishGameOverAnim_9EED()
    {
        Dying = false; HidePlayer = false; EndKind = 0;
        Updater.WrCs(0x41F9, (ushort)(Updater.RdCs(0x41F9) - 1));
        Updater.WrCs(0x762, (ushort)(Updater.RdCs(0x762) | 0x40));
        GameOver = true; FadeOut = true;                                        // 06CD je 0674 -> E843 + 04FE
    }

    // 4796-47C5 (observed): pantalla de continue. [41F9]=0, [762]|=0x40, (1FD2 no portado), vacia colas/heap, jugador nuevo con handler 9FE2 y anim 7119 (761C),
    // lista de letras cs:[7C90] (9972) y 4A67 = 9EF9 + bucle 9F12. Salida: [41D5]!=0 (cmd FFEC de la tabla 7119 tras su contador): sin entrada de usuario.
    void StartContinue_4796()
    {
        EndKind = 2;
        Updater.WrCs(0x41F9, 0);                                                // 4796
        Updater.WrCs(0x762, (ushort)(Updater.RdCs(0x762) | 0x40));              // 479D
        Trans.Arm_1FD2();                                                       // 47A3 call 1FD2
        Updater.SpriteQueue.Clear(); Updater.SpriteQueueBack.Clear();           // 47A6 9A4E
        Heap.NUsed = 0; Heap.Wr16(0, 0x1000);                                   // 47A9 20A1
        PlayerOff = Updater.SpawnPlayer(Updater.RdCs(0x41E3), Updater.RdCs(0x41E5));   // 47AC BE5E
        Heap.Wr16(PlayerOff + 6, 0x9FE2);                                       // 47AF-47B2
        Heap.SetAnimClear(PlayerOff, 0x7119);                                   // 47B6-47B9 761C (bx=7119)
        Updater.SpawnList(0x7C90);                                              // 47BC-47BF 9972
        Updater.Cam744 = 0; Updater.Cam746 = 0;                                 // 47C2 4A67 -> 9EF9
        Updater.WrCs(0xDA8, 0x90); Updater.WrCs(0xDAA, 0x58);
        EnterDying();
    }

    // 06E2 jmp 050D: 13A4 (vidas=3, puntos=0), 13C8, y despues 051E-0527 (hypothesis: 2ADB/0FBF recarga no portada).
    void FinishContinue_06E2()
    {
        Dying = false; HidePlayer = false; EndKind = 0;
        Hud?.ResetGame_13A4();
        Logic.LoadLevelParams_13C8();
        FolderPending = true;                                                   // 050D -> 0510 -> 2ADB (Program muestra la carpeta del nivel)
        Run_1538();                                                             // 051B call 1538 (tras 2ADB y 0FBF; Program espera el retardo despues de la carpeta)
        Respawn_051E();
    }
    public bool FolderPending;                                                  // 2ADB pendiente (tras continue); Program la consume

    // 226B-22BF (llamado desde 9F3B en los bucles 9F12): x = [+0E]-[744], y = [+10]+[+1C] (NO usa [DAA], a diferencia de 2291/22A6).
    void UpdateSpriteLoop_226B()
    {
        SprValue = Updater.RdCs(0x4233);
        CurSprHide = false;                                                     // 226B no comprueba +46: salta directo a 22BF
        CurSprX = (short)Heap.Rd16(PlayerOff + 0x0E);
        CurSprY = (short)Heap.Rd16(PlayerOff + 0x10) + (short)Heap.Rd16(PlayerOff + 0x1C) + (short)Updater.Cam746;
    }

    // 22AA-22BF (dibujo del jugador): x = [+0E], y = [DAA] + [+1C] en pantalla; se guarda en mundo (+cam) para interpolar con la camara.
    void UpdateSprite()
    {
        SprValue = Updater.RdCs(0x4233);
        CurSprHide = (Heap.Rd16(PlayerOff + 0x46) & 1) != 0;                    // 229C-22A5: es:[bp+46] impar -> ret sin dibujar (parpadeo de invulnerabilidad); sin interpolar
        CurSprX = (short)Heap.Rd16(PlayerOff + 0x0E);
        CurSprY = (short)Updater.RdCs(0xDAA) + (short)Heap.Rd16(PlayerOff + 0x1C) + (short)Updater.Cam746;
    }
}

// Tiles del mapa: textura 16x16 por (tile, volteos); dibujo celda a celda como 32B1-33DF (tile 0 no se dibuja).
public sealed class TileCache
{
    readonly LevelGfx _g;
    readonly Color[] _pal;
    readonly Dictionary<int, Texture2D> _cache = new();

    public TileCache(LevelGfx g, Color[] pal) { _g = g; _pal = pal; }

    Texture2D Get(int cell)
    {
        int key = cell & 0x33FF;                        // tile (bits 0-9) + volteos 0x2000 (H) / 0x1000 (V)
        if (_cache.TryGetValue(key, out var t)) return t;
        var px = new byte[256]; var op = new bool[256];
        _g.DecodeTile(key & 0x3FF, (key & 0x2000) != 0, (key & 0x1000) != 0, px, op, out _, out _);
        Image img = Raylib.GenImageColor(16, 16, new Color(0, 0, 0, 0));
        for (int i = 0; i < 256; i++) if (op[i]) Raylib.ImageDrawPixel(ref img, i & 15, i >> 4, _pal[px[i]]);
        t = Raylib.LoadTextureFromImage(img);
        Raylib.UnloadImage(img);
        _cache[key] = t;
        return t;
    }

    // left/right = pixeles extra a cada lado de los 320 (WIDESCREEN: mas columnas de celdas hasta cubrir todo el ancho; celdas fuera del mapa = nada). 0 = original.
    public void Draw(int camX, int camY, int passMask, int left = 0, int right = 0)
    {
        int c0 = Math.Max(0, left > 0 ? (camX - left) >> 4 : camX / 16), c1 = Math.Min(_g.Cols - 1, (camX + Program.ScreenWidth + right) / 16);
        int r0 = Math.Max(0, camY / 16), r1 = Math.Min(_g.Rows - 1, (camY + Program.ScreenHeight) / 16);
        for (int r = r0; r <= r1; r++)
            for (int c = c0; c <= c1; c++)
            {
                int cell = _g.Cells[r * _g.Cols + c];
                if ((cell & passMask) == 0 || (cell & 0x3FF) == 0) continue;
                Raylib.DrawTexture(Get(cell), c * 16 - camX, r * 16 - camY, Color.White);
            }
    }
}
