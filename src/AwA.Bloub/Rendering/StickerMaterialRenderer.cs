using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using AwAUI;
using AwAUI.Graphics;

namespace AwA.Bloub.Rendering;

/// <summary>
/// Extreme-performance parallel port of Bloub's holographic Sticker finish using:
/// cached 256×256 body SDF, per-frame 256-entry iridescence 1D LUT, fast Exp LUT,
/// and dedicated <see cref="MethodImplOptions.AggressiveOptimization"/> row worker (full JIT speed even in Debug!).
/// </summary>
internal sealed unsafe class StickerMaterialRenderer : IDisposable
{
    private const float BodyScale = 0.923f;
    private const float OutlinePadding = 0.28f;
    private static readonly Rgb InkRgb = new(0.102, 0.073, 0.195);
    private static readonly Vector3 InkVec = new(0.102f, 0.073f, 0.195f);

    private const float PaperWidth = 0.103f;
    private const float FoldDepth = 0.185f;
    private const float FoldClearance = 0.09f;
    private static readonly float FoldAngle = (float)BloubMath.Radians(35.0);
    private static readonly float FoldNx = MathF.Cos(FoldAngle);
    private static readonly float FoldNy = MathF.Sin(FoldAngle);
    private static readonly float[] FoldProjection = BuildFoldProjection();
    private const float FoldFlex = 0.012f;
    private const float FoldFrequency = 1.6f;

    private static readonly (float Degrees, float Fraction, float Radius, float Phase)[] StarDefs =
    [
        (219f, 0.713f, 0.093f, 0f),
        (235f, 0.759f, 0.041f, 1f),
        (111f, 0.700f, 0.072f, 2f),
    ];

    private static readonly Vector3 Pink = new(1f, 0.53f, 0.77f);
    private static readonly Vector3 Lilac = new(0.78f, 0.68f, 1f);
    private static readonly Vector3 Sky = new(0.53f, 0.84f, 1f);
    private static readonly Vector3 Mint = new(0.51f, 1f, 0.87f);
    private static readonly Vector3 Honey = new(1f, 0.90f, 0.63f);
    private static readonly Vector3 Rose = new(1f, 0.62f, 0.75f);
    private static readonly Vector3 PaperCol = new(1f, 0.997f, 1f);
    private static readonly Vector3 PaperEdge = new(0.785f, 0.765f, 0.863f);
    private static readonly Vector3 ShadowCol = new(0.11f, 0.063f, 0.235f);
    private static readonly Vector3 Pearl = new(0.81f, 0.78f, 1f);
    private static readonly Vector3 HueAxis = new(0.57735027f);
    private static readonly Vector3 Silver = new(0.69f, 0.72f, 0.79f);

    private static readonly Vector2 Spectrum = new(0.39f, 0.29f);
    private static readonly Vector2 ShineDir = new(0.92f, 0.39f);
    private const float Drift = 0.095f;
    private const float Tilt = 0.43f;
    private const float GlintSpeed = 1.08f;
    private const float GlintRange = 0.54f;
    private const float GlintCenter = -0.42f;
    private const float GlintTilt = 1.35f;
    private const float Gloss = 0.49f;

    private const float HueSweep = 1.12f;
    private const float SilverTint = 0.32f;
    private const float SilverChroma = 0.035f;
    private const float SilverContrast = 0.54f;
    private const float SilverLiftLimit = 0.05f;
    private const float ShadowFade = 0.12f;
    private const float OpalMix = 0.074f;
    private const float PearlLight = 0.062f;
    private const float FullChroma = 0.16f;
    private const float InkFade = 0.32f;
    private const float InkHighlight = 0.14f;
    private const float InkWeight = 0.027f;
    private const float MinInkPx = 0.64f;
    private const float EdgeWidth = 0.018f;
    private const float EdgeShine = 0.5f;

    private const float DotPitch = 0.05f;
    private const float DotSize = 0.28f;
    private const float DotInk = 0.19f;
    private static readonly Vector2 DotSlope = new(0.31f, 0.95f);

    private const float StarGap = 0.015f;
    private const float MinGapPx = 0.75f;
    private const float StarStroke = 0.011f;
    private const float StarStretch = 1.18f;
    private const float StarCurve = 1.35f;
    private const float StarPulse = 0.075f;
    private const float StarSpeed = 2.15f;

    private static readonly Vector2 CastOffset = new(0.008f, 0.045f);
    private static readonly float CastOffsetLen = CastOffset.Length();
    private const float CastSpread = 0.095f;
    private const float CastDepth = 0.23f;
    private const float ContactDepth = 0.28f;
    private const float ContactSpread = 0.034f;
    private const float PaperLip = 0.014f;
    private const float PaperBevel = 0.012f;

    private const float FoldShadow = 0.46f;
    private const float FoldSpread = 0.106f;
    private const float FoldSoftness = 0.06f;
    private const float FoldTint = 0.19f;
    private const float FoldRange = 0.36f;
    private const float FoldBright = 0.089f;
    private const float FoldDark = 0.032f;
    private const float FoldRim = 0.009f;
    private const float BackLight = 0.32f;
    private const float CreaseShade = 0.28f;
    private const float EdgeTint = 0.66f;
    private const float EdgeGlint = 0.68f;

    // 256-entry per-color 1D Iridescence LUT covering hue in [-0.5, 1.5]
    private const int IriLutSize = 256;
    private const float IriMinT = -0.5f;
    private const float IriScale = (IriLutSize - 1) / 2.0f;

    private readonly struct StarInfo(float x, float y, float r, float fade)
    {
        public readonly float X = x, Y = y, R = r, Fade = fade;
    }

    private readonly struct RowCtx
    {
        public readonly IntPtr BaseAddr;
        public readonly int RowBytes, BufSize, EyeCount;
        public readonly BodySdfCache Sdf;
        public readonly Vector3[] IriLut;
        public readonly Vector3 BackBase;
        public readonly StarInfo S0, S1, S2;
        public readonly int[] EyeCounts;
        public readonly Vector3[] EyeCenters;
        public readonly float[][] EyePx, EyePy;
        public readonly float HalfSize, Pixel, Tx, Ty, Cos, Sin, InvScaleX, InvScaleY;
        public readonly float LocalPixel, Reach, FoldCrease, CutLimit, CastFoldDot;
        public readonly float InkThick, HueOffset, ShineOffset, DotFade, DotWidth, StarGapVal, StarEyeReach;

        public RowCtx(
            IntPtr baseAddr, int rowBytes, int bufSize, int eyeCount, BodySdfCache sdf, Vector3[] iriLut,
            Vector3 backBase, StarInfo s0, StarInfo s1, StarInfo s2,
            int[] eyeCounts, Vector3[] eyeCenters, float[][] eyePx, float[][] eyePy,
            float halfSize, float pixel, float tx, float ty, float cos, float sin, float invScaleX, float invScaleY,
            float localPixel, float reach, float foldCrease, float cutLimit, float castFoldDot,
            float inkThick, float hueOffset, float shineOffset, float dotFade, float dotWidth, float starGapVal, float starEyeReach)
        {
            BaseAddr = baseAddr; RowBytes = rowBytes; BufSize = bufSize; EyeCount = eyeCount; Sdf = sdf;
            IriLut = iriLut; BackBase = backBase; S0 = s0; S1 = s1; S2 = s2;
            EyeCounts = eyeCounts; EyeCenters = eyeCenters; EyePx = eyePx; EyePy = eyePy;
            HalfSize = halfSize; Pixel = pixel; Tx = tx; Ty = ty; Cos = cos; Sin = sin;
            InvScaleX = invScaleX; InvScaleY = invScaleY; LocalPixel = localPixel; Reach = reach;
            FoldCrease = foldCrease; CutLimit = cutLimit; CastFoldDot = castFoldDot;
            InkThick = inkThick; HueOffset = hueOffset; ShineOffset = shineOffset;
            DotFade = dotFade; DotWidth = dotWidth; StarGapVal = starGapVal; StarEyeReach = starEyeReach;
        }
    }

    private Bitmap? _bitmap;
    private BodySdfCache? _transitionSdf;
    private int _bitmapSize;
    private long _lastRenderVersion = -1;
    private readonly Vector3[] _iriLut = new Vector3[IriLutSize];
    private Rgb _iriLutColor;
    private bool _hasIriLut;
    private readonly float[][] _eyePx = [new float[BloubConstants.MaxPathPoints], new float[BloubConstants.MaxPathPoints]];
    private readonly float[][] _eyePy = [new float[BloubConstants.MaxPathPoints], new float[BloubConstants.MaxPathPoints]];
    private readonly int[] _eyeCounts = new int[2];
    private readonly Vector3[] _eyeCenters = new Vector3[2];
    private readonly FlatMaterialRenderer _flatEyes = new();

    private static float[] BuildFoldProjection()
    {
        var arr = new float[BloubConstants.RadialSamples];
        for (int i = 0; i < arr.Length; i++)
        {
            arr[i] = MathF.Cos((i * ShaderMath.TauF) / BloubConstants.RadialSamples - FoldAngle);
        }
        return arr;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float Bell(float x, float width)
    {
        float t = x / width;
        return ShaderMath.FastExpNeg(t * t);
    }

    private void EnsureIridescenceLut(Rgb bodyColor)
    {
        if (_hasIriLut && _iriLutColor == bodyColor) return;
        _hasIriLut = true;
        _iriLutColor = bodyColor;

        Vector3 uColor = new(bodyColor.Rf, bodyColor.Gf, bodyColor.Bf);
        float high = MathF.Max(uColor.X, MathF.Max(uColor.Y, uColor.Z));
        float low = MathF.Min(uColor.X, MathF.Min(uColor.Y, uColor.Z));
        float spread = high - low;
        float value = (high + low) * 0.5f;
        float silverW = ShaderMath.SmoothStep(0f, InkFade, MathF.Min(value, 1f - value));
        float middle = (0.46f + 0.59f) * 0.5f;
        float anchor = BloubMath.Clamp(value, 0.46f, 0.59f);
        float pivot = BloubMath.Lerp(anchor, middle, ShaderMath.SmoothStep(0f, SilverChroma, spread));
        float tone = MathF.Min((value - pivot) * SilverContrast, SilverLiftLimit);
        float weight = tone < 0f ? ShaderMath.SmoothStep(0f, ShadowFade, value) : silverW;
        float toneWeight = tone * weight;
        Vector3 neutral = HueAxis * Vector3.Dot(HueAxis, uColor);
        Vector3 diff = uColor - neutral;
        Vector3 cross = Vector3.Cross(HueAxis, uColor);
        float intensity = BloubMath.Lerp(0.595f, 0.812f, spread);
        float chromaW = ShaderMath.SmoothStep(0f, FullChroma, spread);

        for (int i = 0; i < IriLutSize; i++)
        {
            float t = IriMinT + i / IriScale;
            Vector3 color = Vector3.Lerp(Pink, Lilac, ShaderMath.SmoothStep(0.015f, 0.32f, t));
            color = Vector3.Lerp(color, Sky, ShaderMath.SmoothStep(0.23f, 0.51f, t));
            color = Vector3.Lerp(color, Mint, ShaderMath.SmoothStep(0.43f, 0.69f, t));
            color = Vector3.Lerp(color, Honey, ShaderMath.SmoothStep(0.615f, 0.86f, t));
            color = Vector3.Lerp(color, Rose, ShaderMath.SmoothStep(0.78f, 1f, t));

            Vector3 ink = Vector3.Lerp(color, PaperCol, value * InkHighlight);
            Vector3 metal = Vector3.Lerp(ink, Vector3.Lerp(Silver, color, SilverTint), silverW) + new Vector3(toneWeight);
            if (chromaW <= 0.001f)
            {
                _iriLut[i] = metal;
            }
            else
            {
                float phase = (t - 0.5f) * HueSweep;
                Vector3 pigment = neutral + diff * MathF.Cos(phase) + cross * MathF.Sin(phase);
                Vector3 dye = Vector3.Lerp(PaperCol, ShaderMath.Sat(pigment), intensity + PearlLight * MathF.Cos(ShaderMath.TauF * t));
                _iriLut[i] = Vector3.Lerp(metal, Vector3.Lerp(dye, color, OpalMix), chromaW);
            }
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector3 SampleIri(Vector3[] lut, float hue)
    {
        float pos = (hue - IriMinT) * IriScale;
        if (pos <= 0f) return lut[0];
        if (pos >= IriLutSize - 1) return lut[IriLutSize - 1];
        int i = (int)pos;
        return Vector3.Lerp(lut[i], lut[i + 1], pos - i);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector3 ApplyStar(Vector3 foilCol, in StarInfo star, float px, float py, in RowCtx c)
    {
        if (star.Fade <= 0f) return foilCol;
        float qx = MathF.Abs(px - star.X);
        float qy = MathF.Abs(py - star.Y) / StarStretch;
        float bound = star.R + StarStroke + c.LocalPixel;
        if (qx > bound || qy > bound) return foilCol;

        float cv = star.R * StarCurve;
        float tipX = MathF.Max(qx, qy) - star.R;
        float tipY = MathF.Min(qx, qy);
        float sd = tipX * cv > tipY * (cv - star.R)
            ? MathF.Sqrt(tipX * tipX + tipY * tipY)
            : MathF.Sqrt((cv - star.R) * (cv - star.R) + cv * cv) - MathF.Sqrt((qx - cv) * (qx - cv) + (qy - cv) * (qy - cv));
        float stroke = ShaderMath.Coverage(sd - StarStroke, c.LocalPixel);
        if (stroke <= 0f) return foilCol;

        float nearestSq = c.StarEyeReach * c.StarEyeReach;
        for (int side = 0; side < c.EyeCount; side++)
        {
            int n = c.EyeCounts[side];
            var ec = c.EyeCenters[side];
            float edx = px - ec.X;
            float edy = py - ec.Y;
            float lim = ec.Z + c.StarEyeReach;
            if (n == 0 || edx * edx + edy * edy > lim * lim) continue;
            var epx = c.EyePx[side];
            var epy = c.EyePy[side];
            int lastIdx = ((n - 1) / 2) * 2;
            float ax = epx[lastIdx], ay = epy[lastIdx];
            for (int i = 0; i <= lastIdx; i += 2)
            {
                float bx = epx[i], by = epy[i];
                float ex = bx - ax, ey = by - ay;
                float denom = MathF.Max(ex * ex + ey * ey, ShaderMath.MinEdgeSquared);
                float t = BloubMath.Clamp(((px - ax) * ex + (py - ay) * ey) / denom, 0f, 1f);
                float ox = px - ax - ex * t;
                float oy = py - ay - ey * t;
                float d2 = ox * ox + oy * oy;
                if (d2 < nearestSq) nearestSq = d2;
                ax = bx; ay = by;
            }
        }
        float pMask = 1f - ShaderMath.Coverage(MathF.Sqrt(nearestSq) - c.StarGapVal, c.LocalPixel);
        Vector3 starPrint = Vector3.Lerp(Vector3.Lerp(foilCol, InkVec, stroke), PaperCol, ShaderMath.Coverage(sd, c.LocalPixel));
        return Vector3.Lerp(foilCol, starPrint, star.Fade * pMask);
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private static void RenderRow(int iy, in RowCtx c)
    {
        const float invDotPitch = 1f / DotPitch;
        byte* row = (byte*)c.BaseAddr + (long)iy * c.RowBytes;
        float wy = (iy + 0.5f - c.HalfSize) * c.Pixel - c.Ty;
        float wx0 = (0.5f - c.HalfSize) * c.Pixel - c.Tx;
        float px = (c.Cos * wx0 + c.Sin * wy) * c.InvScaleX;
        float py = (-c.Sin * wx0 + c.Cos * wy) * c.InvScaleY;
        float dpx = c.Cos * c.Pixel * c.InvScaleX;
        float dpy = -c.Sin * c.Pixel * c.InvScaleY;

        for (int ix = 0; ix < c.BufSize; ix++, px += dpx, py += dpy)
        {
            byte* dst = row + ix * 4;
            if (MathF.Abs(px) > c.Reach || MathF.Abs(py) > c.Reach)
            {
                *(uint*)dst = 0u;
                continue;
            }

            float edge = c.Sdf.Sample(px, py);
            float crease = px * FoldNx + py * FoldNy - c.FoldCrease;
            float cut = MathF.Max(edge - PaperWidth, crease);
            if (cut > c.CutLimit)
            {
                *(uint*)dst = 0u;
                continue;
            }

            float shadow = 0f;
            if (cut > -c.LocalPixel && cut < CastSpread + CastOffsetLen)
            {
                float castEdge = MathF.Max(
                    c.Sdf.Sample(px - CastOffset.X, py - CastOffset.Y) - PaperWidth,
                    crease - c.CastFoldDot);
                shadow = CastDepth * (1f - ShaderMath.SmoothStep(-CastSpread, CastSpread, castEdge));
                shadow += ContactDepth * (1f - ShaderMath.SmoothStep(0f, ContactSpread, cut));
            }

            float lip = cut - PaperLip * ShaderMath.SmoothStep(0f, 1f, py);
            float alpha = ShaderMath.Coverage(lip, c.LocalPixel);
            if (alpha <= 0f && shadow <= 0f)
            {
                *(uint*)dst = 0u;
                continue;
            }

            Vector3 color;
            if (alpha > 0f)
            {
                Vector3 stock = Vector3.Lerp(PaperEdge, PaperCol, ShaderMath.SmoothStep(0f, PaperBevel, PaperWidth - edge));
                float inkCov = ShaderMath.Coverage(edge - c.InkThick, c.LocalPixel);
                if (inkCov > 0f)
                {
                    float innerCov = ShaderMath.Coverage(edge, c.LocalPixel);
                    Vector3 printCol = InkVec;
                    if (innerCov > 0f)
                    {
                        float hue = (px * Spectrum.X + py * Spectrum.Y) + c.HueOffset;
                        Vector3 foilCol = SampleIri(c.IriLut, hue);

                        if (c.DotFade > 0f)
                        {
                            float amount = ShaderMath.SmoothStep(0.09f, 0.79f, px * DotSlope.X + py * DotSlope.Y);
                            if (amount > 0f)
                            {
                                float uvx = px * invDotPitch;
                                float uvy = py * invDotPitch;
                                float rowIdx = MathF.Floor(uvy);
                                uvx += 0.5f * (rowIdx - 2f * MathF.Floor(rowIdx * 0.5f));
                                float fx = ShaderMath.Fract(uvx) - 0.5f;
                                float fy = ShaderMath.Fract(uvy) - 0.5f;
                                float d = MathF.Sqrt(fx * fx + fy * fy);
                                float dots = 1f - ShaderMath.SmoothStep(-c.DotWidth, c.DotWidth, d - DotSize * amount);
                                foilCol = Vector3.Lerp(foilCol, InkVec, DotInk * dots * amount * c.DotFade);
                            }
                        }

                        float shine = (px * ShineDir.X + py * ShineDir.Y) + c.ShineOffset;
                        float ribbon = 0.81f * Bell(shine, 0.037f)
                                     + 0.64f * Bell(shine + 0.147f, 0.101f)
                                     + 0.38f * Bell(shine - 0.54f, 0.019f)
                                     + 0.47f * Bell(shine - 0.66f, 0.17f);
                        float edgeGlow = edge > -0.10f ? EdgeShine * Bell(edge + EdgeWidth, EdgeWidth) : 0f;
                        foilCol = Vector3.Lerp(foilCol, PaperCol, ShaderMath.Sat(Gloss * ribbon + edgeGlow));

                        foilCol = ApplyStar(foilCol, in c.S0, px, py, in c);
                        foilCol = ApplyStar(foilCol, in c.S1, px, py, in c);
                        foilCol = ApplyStar(foilCol, in c.S2, px, py, in c);

                        printCol = Vector3.Lerp(InkVec, foilCol, innerCov);
                    }
                    color = Vector3.Lerp(stock, printCol, inkCov);
                }
                else
                {
                    color = stock;
                }

                if (crease >= -FoldRange && crease <= c.LocalPixel)
                {
                    float rx = px - 2f * crease * FoldNx;
                    float ry = py - 2f * crease * FoldNy;
                    float fEdge = c.Sdf.Sample(rx, ry) - PaperWidth;
                    float fShadow = 1f - ShaderMath.SmoothStep(-FoldSoftness, FoldSpread, fEdge);
                    color = Vector3.Lerp(color, ShadowCol, FoldShadow * fShadow);
                    float fCov = ShaderMath.Coverage(fEdge, c.LocalPixel);
                    if (fCov > 0f)
                    {
                        Vector3 back = Vector3.Lerp(c.BackBase, PaperCol, ShaderMath.SmoothStep(0f, FoldBright, -crease));
                        back = Vector3.Lerp(back, ShadowCol, CreaseShade * Bell(crease, FoldDark));
                        back = Vector3.Lerp(back, Pearl, EdgeTint * Bell(fEdge + FoldDark, FoldDark));
                        back = Vector3.Lerp(back, PaperCol, EdgeGlint * Bell(fEdge, FoldRim));
                        color = Vector3.Lerp(color, back, fCov);
                    }
                }

                color = Vector3.Lerp(PaperEdge, color, ShaderMath.Coverage(cut, c.LocalPixel));
            }
            else
            {
                color = Vector3.Zero;
            }

            float shade = (1f - alpha) * shadow;
            ShaderMath.WritePremulPtr(
                dst,
                color.X * alpha + ShadowCol.X * shade,
                color.Y * alpha + ShadowCol.Y * shade,
                color.Z * alpha + ShadowCol.Z * shade,
                alpha + shade);
        }
    }

    public void Draw(DrawingContext dc, Rect bounds, Frame frame, AvatarScene scene, double clock, long renderVersion, float renderScale = 1f)
    {
        float drawSide = MathF.Min(bounds.Width, bounds.Height);
        if (drawSide <= 0.5f) return;

        int bufSize = ShaderMath.ResolveRenderSize(bounds.Width, bounds.Height, renderScale, qualityFactor: 1.0f, desktopCap: 560, browserCap: 448);
        if (_bitmap is not null && !_bitmap.IsDisposed && _bitmapSize == bufSize && _lastRenderVersion == renderVersion)
        {
            float cx0 = bounds.X + (bounds.Width - drawSide) * 0.5f;
            float cy0 = bounds.Y + (bounds.Height - drawSide) * 0.5f;
            dc.DrawImage(_bitmap, new Rect(cx0, cy0, drawSide, drawSide), ImageSampling.Linear, 1f);
            _flatEyes.DrawEyesOnly(dc, bounds, frame, InkRgb, BodyScale);
            return;
        }
        _lastRenderVersion = renderVersion;

        if (_bitmap is null || _bitmap.IsDisposed || _bitmapSize != bufSize)
        {
            _bitmap?.Dispose();
            _bitmap = new Bitmap(new PixelSize(bufSize, bufSize), PixelFormat.Rgba8888);
            _bitmapSize = bufSize;
        }

        var colors = scene.Colors;
        EnsureIridescenceLut(colors.Body);

        var radiiD = frame.Body.Radii;
        var sdf = BodySdfCache.ForFrame(radiiD, scene.Shape.Radii, ref _transitionSdf);

        float foldReach = 0f;
        for (int i = 0; i < radiiD.Length; i++)
        {
            float proj = (float)radiiD[i] * FoldProjection[i];
            if (proj > foldReach) foldReach = proj;
        }

        var eyes = frame.Eyes;
        int eyeCount = Math.Min(eyes.Count, 2);
        float foldFace = 0f;
        for (int e = 0; e < eyeCount; e++)
        {
            var eye = eyes[e];
            var pts = eye.Points;
            int n = Math.Min(pts.Count, BloubConstants.MaxPathPoints);
            _eyeCounts[e] = n;
            var pxArr = _eyePx[e];
            var pyArr = _eyePy[e];
            float maxExtentSq = 0f;
            for (int i = 0; i < n; i++)
            {
                float x = (float)pts[i].X;
                float y = (float)pts[i].Y;
                pxArr[i] = x;
                pyArr[i] = y;
                float proj = x * FoldNx + y * FoldNy;
                if (proj > foldFace) foldFace = proj;
                float dx = x - (float)eye.X;
                float dy = y - (float)eye.Y;
                float d2 = dx * dx + dy * dy;
                if (d2 > maxExtentSq) maxExtentSq = d2;
            }
            _eyeCenters[e] = new Vector3((float)eye.X, (float)eye.Y, MathF.Sqrt(maxExtentSq));
        }

        float foldEdge = foldReach + PaperWidth;
        float clockF = (float)clock;
        var tr = frame.Transform;
        float roll = (float)tr.Roll;
        float depth = FoldDepth + FoldFlex * MathF.Sin(clockF * FoldFrequency + roll);
        float foldCrease = MathF.Max(foldEdge - depth, (foldEdge + foldFace + FoldClearance) * 0.5f);

        float pixel = (float)(BloubConstants.ViewExtent / bufSize);
        float scaleX = (float)tr.ScaleX * BodyScale;
        float scaleY = (float)tr.ScaleY * BodyScale;
        float invScaleX = 1f / scaleX;
        float invScaleY = 1f / scaleY;
        float cos = MathF.Cos(roll);
        float sin = MathF.Sin(roll);
        float localPixel = pixel / MathF.Min(scaleX, scaleY);
        float reach = sdf.MaxRadius + OutlinePadding + (float)BloubConstants.EdgeMarginPixels * localPixel;

        StarInfo MakeStar(int i)
        {
            var sd = StarDefs[i];
            float ang = (float)BloubMath.Radians(sd.Degrees);
            int idx = (int)MathF.Round((ang / ShaderMath.TauF) * BloubConstants.RadialSamples) & ShaderMath.SampleMask;
            float r = sd.Fraction * (float)radiiD[idx];
            float sr = sd.Radius * (1f + StarPulse * MathF.Sin(StarSpeed * clockF + sd.Phase));
            return new StarInfo(MathF.Cos(ang) * r, MathF.Sin(ang) * r, sr, ShaderMath.SmoothStep(1.5f, 4f, sr / localPixel));
        }

        Vector3 uColor = new(colors.Body.Rf, colors.Body.Gf, colors.Body.Bf);
        Vector3 backBase = Vector3.Lerp(Pearl, ShaderMath.Sat(uColor + new Vector3(BackLight)), FoldTint);
        float glintShift = MathF.Sin(clockF * GlintSpeed);
        float dotFootprint = localPixel / DotPitch;
        float starGap = MathF.Max(StarGap, MinGapPx * localPixel);

        var ctx = new RowCtx(
            _bitmap.Address, _bitmap.RowBytes, bufSize, eyeCount, sdf, _iriLut, backBase,
            MakeStar(0), MakeStar(1), MakeStar(2),
            _eyeCounts, _eyeCenters, _eyePx, _eyePy,
            bufSize * 0.5f, pixel, (float)tr.X, (float)tr.Y, cos, sin, invScaleX, invScaleY,
            localPixel, reach, foldCrease, CastSpread + CastOffsetLen + localPixel,
            CastOffset.X * FoldNx + CastOffset.Y * FoldNy,
            MathF.Max(InkWeight, MathF.Min(PaperWidth * 0.5f, localPixel * MinInkPx)),
            0.5f - Drift * glintShift - Tilt * roll,
            -GlintCenter - GlintRange * glintShift - GlintTilt * roll,
            1f - ShaderMath.SmoothStep(0.19f, 0.5f, dotFootprint),
            dotFootprint * ShaderMath.AaWidth,
            starGap, starGap + ShaderMath.AaWidth * localPixel);

        ShaderMath.ParallelFor(0, bufSize, iy => RenderRow(iy, in ctx));

        _bitmap.Invalidate();
        float x0 = bounds.X + (bounds.Width - drawSide) * 0.5f;
        float y0 = bounds.Y + (bounds.Height - drawSide) * 0.5f;
        dc.DrawImage(_bitmap, new Rect(x0, y0, drawSide, drawSide), ImageSampling.Linear, 1f);
        _flatEyes.DrawEyesOnly(dc, bounds, frame, InkRgb, BodyScale);
    }

    public void Dispose()
    {
        _bitmap?.Dispose();
        _bitmap = null;
        _transitionSdf = null;
    }
}
