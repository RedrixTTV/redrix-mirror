namespace RedrixMirror;

/// <summary>
/// HLSL source, compiled at runtime via D3DCompiler. The vertex shader draws a
/// screen-filling triangle (no vertex buffer); the pixel shader samples the source, does
/// HDR->SDR tone mapping plus picture corrections, and dithers on the way out.
///
/// The cbuffer fields MUST match the renderer's params struct field by field (same order and
/// size, and no field may straddle a 16-byte boundary) - a mismatch does not fail to compile,
/// it silently renders with the wrong numbers.
///
/// Note for editing: this is Shader Model 5.0 and every function must be DEFINED BEFORE IT IS
/// USED, so the helpers are ordered bottom-up and the entry points come last.
/// </summary>
public static class Shaders
{
    public const string Hlsl = @"
Texture2D    Src : register(t0);
SamplerState Smp : register(s0);

cbuffer Params : register(b0)
{
    float Exposure;          // exposure in stops
    float SrcPeak;           // source peak luminance in WHITE POINT units (1.0 = no headroom)
    float TargetPaperwhite;  // SDR white point in nits
    float Saturation;
    float Contrast;
    float Gamma;
    int   OperatorId;        // 0 bt2390, 1 reinhard, 2 hable, 3 aces
    int   TonemapEnabled;    // 0/1
    int   SrcIsLinear;       // 1 = the buffer is already linear (FP16/scRGB), 0 = sRGB encoded
    int   OutputIsHdr;       // 1 = HDR passthrough (no tone map, scRGB out)
    float2 CropMin;          // source crop in UV (0..1), default (0,0)
    float2 CropMax;          // source crop in UV (0..1), default (1,1)
    float SrcScale;          // buffer value -> working light (1.0 = white point)
    float Pad0;
    float HighlightDesat;    // 0 = keep saturation, 1 = compressed highlights go neutral
    int   ToneMode;          // 0 = on luminance (hue preserving), 1 = per channel (legacy)
    float DitherAmp;         // 0 = off, else one output LSB (1/255 or 1/1023)
    float Pad1;              // closes the register (see ShaderParams in Renderer.cs)
    // BT.2390 constants, computed once per frame on the CPU. They depend only on the source
    // peak and the white point, so working them out per pixel cost 6 of the 8 pow() calls this
    // shader used to spend on every single pixel.
    float PqPw;              // white point / 10000, i.e. the PQ-normalised target
    float PqEw;              // PQ encoded source peak
    float PqMaxL;            // target peak as a fraction of the source range
    float PqKs;              // knee start
    float InvGamma;          // 1 / gamma
    int   DoSat;             // saturation != 1
    int   DoContrast;        // contrast != 1
    int   DoGamma;           // gamma != 1
};

struct VSOut { float4 pos : SV_Position; float2 uv : TEXCOORD0; };

VSOut VSMain(uint id : SV_VertexID)
{
    VSOut o;
    float2 uv = float2((id << 1) & 2, id & 2); // (0,0) (2,0) (0,2)
    o.uv  = uv;
    o.pos = float4(uv * float2(2, -2) + float2(-1, 1), 0, 1);
    return o;
}

// -- Colour helpers --------------------------------------------------------
float3 SrgbToLinear(float3 c)
{
    return c <= 0.04045 ? c / 12.92 : pow((c + 0.055) / 1.055, 2.4);
}
float3 LinearToSrgb(float3 c)
{
    c = saturate(c);
    return c <= 0.0031308 ? c * 12.92 : 1.055 * pow(c, 1.0 / 2.4) - 0.055;
}
float Luminance(float3 c) { return dot(c, float3(0.2126, 0.7152, 0.0722)); }

// -- PQ (SMPTE ST.2084), the space BT.2390 does its roll-off in ------------
// L is absolute luminance normalised so that 1.0 = 10000 nits.
float PqEncode(float L)
{
    const float m1 = 0.1593017578125, m2 = 78.84375;
    const float c1 = 0.8359375, c2 = 18.8515625, c3 = 18.6875;
    float Lm = pow(max(L, 0.0), m1);
    return pow((c1 + c2 * Lm) / (1.0 + c3 * Lm), m2);
}
float PqDecode(float N)
{
    const float m1 = 0.1593017578125, m2 = 78.84375;
    const float c1 = 0.8359375, c2 = 18.8515625, c3 = 18.6875;
    float Nm = pow(max(N, 0.0), 1.0 / m2);
    float num = max(Nm - c1, 0.0);
    float den = max(c2 - c3 * Nm, 1e-6);
    return pow(num / den, 1.0 / m1);
}

// -- Tone curves: scalar in, scalar out, both in WHITE POINT units ---------
// Each one maps the source peak (wp) exactly onto 1.0, so the configured source peak is what
// decides how hard the roll-off works.
float TmReinhard1(float x, float wp)
{
    return x * (1.0 + x / (wp * wp)) / (1.0 + x);
}
float HableRaw(float x)
{
    const float A = 0.15, B = 0.50, C = 0.10, D = 0.20, E = 0.02, F = 0.30;
    return ((x * (A * x + C * B) + D * E) / (x * (A * x + B) + D * F)) - E / F;
}
float TmHable1(float x, float wp)
{
    float w = HableRaw(wp);
    return w > 1e-6 ? HableRaw(x) / w : x;
}
float AcesRaw(float x)
{
    const float a = 2.51, b = 0.03, c = 2.43, d = 0.59, e = 0.14;
    return (x * (a * x + b)) / (x * (c * x + d) + e);
}
float TmAces1(float x, float wp)
{
    float w = AcesRaw(wp);
    return w > 1e-6 ? saturate(AcesRaw(x) / w) : saturate(AcesRaw(x));
}

// ITU-R BT.2390 EETF: normalise into PQ, leave everything below the knee untouched, and roll
// the top with a Hermite spline that lands exactly on the target peak. This is what keeps
// bright detail (clouds, specular highlights, HDR skies) from turning into a flat white blob,
// which a plain Reinhard curve on the same material does.
float TmBt2390_1(float x)
{
    if (PqEw <= 1e-6) return x;
    float e1 = PqEncode(max(x, 0.0) * PqPw) / PqEw;        // 0..1 over the source range
    float e2 = e1;
    [branch] if (e1 > PqKs && PqKs < 1.0)
    {
        float t  = (e1 - PqKs) / max(1.0 - PqKs, 1e-6);
        float t2 = t * t;
        float t3 = t2 * t;
        e2 = (2.0 * t3 - 3.0 * t2 + 1.0) * PqKs
           + (t3 - 2.0 * t2 + t) * (1.0 - PqKs)
           + (-2.0 * t3 + 3.0 * t2) * PqMaxL;
    }
    e2 = min(e2, PqMaxL);                                  // never exceed the target peak
    return PqDecode(e2 * PqEw) / max(PqPw, 1e-9);
}

// The operator is a uniform, so [branch] keeps this a real branch: exactly one curve runs.
// Flattened, every pixel would evaluate all four - and bt2390 is the only one that uses pow()
// at all, so that mistake costs the most expensive path on every pixel regardless of choice.
float ToneCurve(float x, float wp)
{
    [branch] if (OperatorId == 1) return TmReinhard1(x, wp);
    [branch] if (OperatorId == 2) return TmHable1(x, wp);
    [branch] if (OperatorId == 3) return TmAces1(x, wp);
    return TmBt2390_1(x);
}

// Apply the curve. On luminance (the default) the colour keeps its hue and only gets dimmer,
// which is what stops bright reds drifting orange and skin tones going waxy - the classic
// giveaway of a per-channel tone map. HighlightDesat then walks the most compressed highlights
// towards neutral, because a real display cannot show a fully saturated 1000-nit colour either.
float3 ApplyTonemap(float3 col, float wp)
{
    [branch] if (ToneMode == 1)
    {
        float3 o;
        o.r = ToneCurve(col.r, wp);
        o.g = ToneCurve(col.g, wp);
        o.b = ToneCurve(col.b, wp);
        return o;
    }

    float y = max(Luminance(col), 1e-6);
    float yt = ToneCurve(y, wp);
    float ratio = saturate(yt / y);                 // 1 = untouched, < 1 = compressed
    float3 chroma = col / y;                        // hue and saturation, luminance removed
    float keep = 1.0;
    [branch] if (HighlightDesat > 0.0) keep = saturate(pow(max(ratio, 1e-6), HighlightDesat));
    return yt * lerp(float3(1.0, 1.0, 1.0), chroma, keep);
}

// -- Dither ----------------------------------------------------------------
// Hash based value noise; two samples subtracted give a triangular distribution, which is the
// right shape for dithering because it removes the quantisation steps without adding visible
// grain the way uniform noise does.
float Hash12(float2 p)
{
    float3 p3 = frac(float3(p.x, p.y, p.x) * 0.1031);
    p3 += dot(p3, float3(p3.y, p3.z, p3.x) + 33.33);
    return frac((p3.x + p3.y) * p3.z);
}

float4 PSMain(VSOut i) : SV_Target
{
    // Source crop: map the visible UV (0..1 across the viewport) onto the crop rectangle of
    // the source. Without a crop, CropMin=(0,0)/CropMax=(1,1), so this is the identity.
    float2 suv = CropMin + i.uv * (CropMax - CropMin);
    float3 col = Src.Sample(Smp, suv).rgb;

    // Input colour space -> linear working light (1.0 = white point).
    // IMPORTANT: with R16G16B16A16_FLOAT, DXGI Desktop Duplication and WGC ALWAYS deliver
    // linear scRGB - even when the monitor is in SDR mode (measured, not assumed). An sRGB
    // decode would be a SECOND gamma there and makes the picture dramatically too dark. So
    // only a genuinely sRGB-encoded buffer is decoded (8-bit sources).
    // scRGB also carries colours outside BT.709 as NEGATIVE components; clamping here keeps
    // them out of pow() and out of the luminance maths, where they would turn into fringes.
    [branch] if (SrcIsLinear)
        col = max(col, 0.0);
    else
        col = SrgbToLinear(saturate(col));
    col *= SrcScale;   // scRGB: 80/white point  *  SDR source: 1.0 (white is already white)

    col *= exp2(Exposure);

    // Tone map only when the source actually has headroom ABOVE the white point.
    // An SDR source (SrcPeak == 1) has none - rolling it would merely darken a picture that
    // is already finished. That way the tone mapper itself notices whether HDR is present.
    [branch] if (TonemapEnabled && !OutputIsHdr && SrcPeak > 1.0001)
        col = ApplyTonemap(col, SrcPeak);

    // Grading, each step skipped when it is set to neutral - gamma in particular is three
    // pow() calls, and it sits at 1.00 unless somebody has deliberately moved it.
    [branch] if (DoSat)
    {
        float l = Luminance(col);
        col = lerp(float3(l, l, l), col, Saturation);
    }
    [branch] if (DoContrast) col = (col - 0.18) * Contrast + 0.18;
    col = max(col, 0.0);
    [branch] if (DoGamma) col = pow(max(col, 1e-6), InvGamma);

    if (OutputIsHdr)
        return float4(col * TargetPaperwhite / 80.0, 1); // back to scRGB

    float3 outc = LinearToSrgb(col);

    // Dither in the output encoding, just before the hardware quantises. Without it, a smooth
    // gradient (a sky, a vignette, a fade) lands on 8-bit steps and shows as banding.
    [branch] if (DitherAmp > 0.0)
    {
        float n = Hash12(i.pos.xy) - Hash12(i.pos.xy + 17.0);
        outc += n * DitherAmp;
    }
    return float4(saturate(outc), 1);
}

// Mouse cursor: an already decoded BGRA texture (display referred), output directly with alpha.
// The fast path. An SDR source with neutral grading - which is what a mirror spends almost
// all of its life doing - needs none of the HDR machinery above, so rather than branching
// past it on every pixel this is a separate shader with none of it present at all. No
// exposure exp2, no tone map, no grading branches: sample, clamp, scale, encode, dither.
//
// It is only selected when the result is bit-identical to PSMain (see ChooseShader in
// Renderer.cs), so it is an optimisation and never a different picture. Fewer instructions
// and fewer registers also means more waves in flight, which matters more than the
// instruction count when the GPU is shared with the thing being mirrored.
float4 PSFast(VSOut i) : SV_Target
{
    float2 suv = CropMin + i.uv * (CropMax - CropMin);
    // SrcIsLinear is always 1 here: both capture sources deliver R16G16B16A16_FLOAT, which is
    // linear scRGB even when the display is in SDR mode. Negative components (colours outside
    // BT.709) are clamped, as in PSMain.
    float3 col = max(Src.Sample(Smp, suv).rgb, 0.0) * SrcScale;

    float3 outc = LinearToSrgb(col);
    [branch] if (DitherAmp > 0.0)
    {
        float n = Hash12(i.pos.xy) - Hash12(i.pos.xy + 17.0);
        outc += n * DitherAmp;
    }
    return float4(saturate(outc), 1);
}

// Cheapest of all: an 8-bit sRGB desktop copy going to an sRGB output with nothing to do to
// it on the way. Decoding to linear and encoding straight back is the identity, so there is
// no colour work left at all - just the texture read. No dither either: nothing has been
// requantised, so there are no steps to hide.
float4 PSBlit(VSOut i) : SV_Target
{
    float2 suv = CropMin + i.uv * (CropMax - CropMin);
    return float4(Src.Sample(Smp, suv).rgb, 1);
}

float4 PSCursor(VSOut i) : SV_Target
{
    return Src.Sample(Smp, i.uv);
}
";
}
