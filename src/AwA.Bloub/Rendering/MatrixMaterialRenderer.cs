using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using AwAUI;
using AwAUI.Graphics;

namespace AwA.Bloub.Rendering;

/// <summary>
/// Extreme-performance parallel port of Bloub's Matrix finish using cached 256×256 body SDF,
/// rim-only bevel evaluation, fast Exp/Pow LUTs, and a dedicated <see cref="MethodImplOptions.AggressiveOptimization"/>
/// row worker (full JIT speed even in Debug!).
/// </summary>
internal sealed unsafe class MatrixMaterialRenderer : IDisposable
{
    private const float BodyScale = 0.972f;
    private const float Columns = 56f;
    private const float MinPitch = 2.3f;
    private const double IconGrid = 6.0;
    private const double FullGrid = 16.0;
    private const double MinPixels = 1.4;
    private const double FullPixels = 3.1;
    private const float EyePadding = 0.12f;
    private const float OutlinePadding = 0.28f;

    private static readonly Vector3 CoolWhite = new(0.69f, 0.84f, 1f);
    private static readonly Vector3 Ice = new(0.32f, 0.73f, 1f);
    private const double InkFade = 0.34;
    private const double SilverLow = 0.66;
    private const double SilverHigh = 0.92;
    private const double InkChroma = 0.045;
    private const double FullChroma = 0.08;
    private const double PastelChroma = 0.16;
    private const double LightFloor = 0.68;
    private const double PanelFloor = 0.4;

    private const float DiodeRadius = 0.342f;
    private const float DiodeAa = 0.68f;
    private const float LensTilt = 0.12f;
    private const float LensGain = 0.23f;
    private const float LensPower = 15f;

    private const float Rim = 0.034f;
    private const float Trim = 0.009f;
    private const float Thickness = 0.027f;
    private const float ShadowWidth = 0.065f;
    private const float ShadowDepth = 0.27f;
    private const float GlassInset = 0.03f;
    private const float EdgeFalloff = 0.10f;
    private static readonly Vector3 Graphite = new(0.034f, 0.037f, 0.066f);
    private static readonly Vector3 Metal = new(0.43f, 0.44f, 0.52f);
    private static readonly Vector2 Light = new(-0.52f, -0.85f);
    private static readonly Vector2 Reflection = new(-0.32f, -0.95f);
    private const float ReflectionBias = 0.38f;
    private const float ReflectionSharpness = 10f;
    private const float ReflectionStrength = 0.29f;
    private const float GlassTint = 0.064f;
    private const float GlassReflection = 0.088f;
    private const float PanelGlow = 0.039f;
    private const float LampTint = 0.044f;
    private const float LampBase = 0.031f;
    private const float LampFalloff = 0.22f;
    private const float LampCoverage = 0.38f;
    private const float BezelTint = 0.15f;
    private const float BezelShade = 0.25f;
    private const float EdgeLight = 0.42f;
    private const float Graze = 0.19f;
    private const float Glint = 0.21f;
    private const float Recess = 0.52f;
    private const float Shell = 0.31f;
    private const float Side = 0.048f;

    private const float CellFilter = 0.76f;
    private const float LitRadius = 0.389f;
    private const float BloomRadius = 0.12f;
    private const float BloomGain = 0.21f;
    private const float NearGain = 0.092f;
    private const float NearRadius = 0.044f;
    private const float EmitterGain = 0.99f;
    private const float CoreGain = 0.61f;
    private const float CoreFalloff = 9f;
    private const float EdgeGain = 0.235f;
    private const float IconHighlight = 0.64f;
    private const float MinStrokePx = 0.13f;

    private readonly struct EyeBox(float minX, float maxX, float minY, float maxY)
    {
        public readonly float MinX = minX, MaxX = maxX, MinY = minY, MaxY = maxY;
    }

    private readonly struct RowCtx
    {
        public readonly IntPtr BaseAddr;
        public readonly int RowBytes, BufSize, EyeCount;
        public readonly BodySdfCache Sdf;
        public readonly int[] EyeCounts;
        public readonly EyeBox[] EyeBounds;
        public readonly float[][] EyePx, EyePy;
        public readonly Vector3 EmitColor, PeakVec, MetalBase, PanelBase, SitesBase, SideColor, IconBlend;
        public readonly float HalfSize, Pixel, Tx, Ty, Cos, Sin, InvScaleX, InvScaleY, Roll;
        public readonly float LocalPixel, Reach, OuterLimit, RimZone;
        public readonly float Pitch, InvPitch, GridY, Sampling, Detail, EyeW, EyeStrokeBias;

        public RowCtx(
            IntPtr baseAddr, int rowBytes, int bufSize, int eyeCount, BodySdfCache sdf,
            int[] eyeCounts, EyeBox[] eyeBounds, float[][] eyePx, float[][] eyePy,
            Vector3 emitColor, Vector3 peakVec, Vector3 metalBase, Vector3 panelBase, Vector3 sitesBase, Vector3 sideColor, Vector3 iconBlend,
            float halfSize, float pixel, float tx, float ty, float cos, float sin, float invScaleX, float invScaleY, float roll,
            float localPixel, float reach, float outerLimit, float rimZone,
            float pitch, float invPitch, float gridY, float sampling, float detail, float eyeW, float eyeStrokeBias)
        {
            BaseAddr = baseAddr; RowBytes = rowBytes; BufSize = bufSize; EyeCount = eyeCount; Sdf = sdf;
            EyeCounts = eyeCounts; EyeBounds = eyeBounds; EyePx = eyePx; EyePy = eyePy;
            EmitColor = emitColor; PeakVec = peakVec; MetalBase = metalBase; PanelBase = panelBase;
            SitesBase = sitesBase; SideColor = sideColor; IconBlend = iconBlend;
            HalfSize = halfSize; Pixel = pixel; Tx = tx; Ty = ty; Cos = cos; Sin = sin;
            InvScaleX = invScaleX; InvScaleY = invScaleY; Roll = roll;
            LocalPixel = localPixel; Reach = reach; OuterLimit = outerLimit; RimZone = rimZone;
            Pitch = pitch; InvPitch = invPitch; GridY = gridY; Sampling = sampling; Detail = detail;
            EyeW = eyeW; EyeStrokeBias = eyeStrokeBias;
        }
    }

    private Bitmap? _bitmap;
    private int _bitmapSize;
    private long _lastRenderVersion = -1;
    private readonly float[][] _eyePx = [new float[BloubConstants.MaxPathPoints], new float[BloubConstants.MaxPathPoints]];
    private readonly float[][] _eyePy = [new float[BloubConstants.MaxPathPoints], new float[BloubConstants.MaxPathPoints]];
    private readonly int[] _eyeCounts = new int[2];
    private readonly EyeBox[] _eyeBounds = new EyeBox[2];

    private static Vector3 ComputeEmission(Rgb color)
    {
        double peak = Math.Max(color.R, Math.Max(color.G, color.B));
        double low = Math.Min(color.R, Math.Min(color.G, color.B));
        double value = (peak + low) * 0.5;
        double spread = peak - low;
        double ink = 1.0 - BloubMath.Ease(spread, 0.0, InkChroma);
        double black = ink * (1.0 - BloubMath.Ease(value, 0.0, InkFade));
        double white = ink * BloubMath.Ease(value, 1.0 - InkFade, 1.0);
        double silver = (1.0 - black - white) * BloubMath.Lerp(SilverLow, SilverHigh, value);
        double chroma = BloubMath.Ease(spread, 0.0, FullChroma);
        double gain = peak == 0.0 ? 0.0 : BloubMath.Lerp(LightFloor, 1.0, peak) / peak;
        double pastel = low * (1.0 - BloubMath.Ease(spread, 0.0, PastelChroma));

        float Channel(double c, float cw, float ic)
        {
            double neutral = cw * black + ic * white + silver;
            double dye = c * gain - (peak - c) * pastel;
            return (float)BloubMath.Lerp(neutral, dye, chroma);
        }

        return new Vector3(
            Channel(color.R, CoolWhite.X, Ice.X),
            Channel(color.G, CoolWhite.Y, Ice.Y),
            Channel(color.B, CoolWhite.Z, Ice.Z));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float Disk(float r, float radius, float gridY)
    {
        float w = DiodeAa * gridY;
        return 1f - ShaderMath.SmoothStep(radius - w, radius + w, r);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float Lens(float uvx, float uvy)
    {
        float hx = uvx + LensTilt;
        float hy = uvy + LensTilt;
        return 1f + LensGain * ShaderMath.FastExpNeg(LensPower * (hx * hx + hy * hy));
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private static void RenderRow(int iy, in RowCtx c)
    {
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
            if (edge > c.OuterLimit)
            {
                *(uint*)dst = 0u;
                continue;
            }

            float outR, outG, outB, outA;
            if (edge < c.RimZone)
            {
                float uvx = ShaderMath.Fract(px * c.InvPitch + 0.5f) - 0.5f;
                float uvy = ShaderMath.Fract(py * c.InvPitch + 0.5f) - 0.5f;
                float r = MathF.Sqrt(uvx * uvx + uvy * uvy);
                float cx = px - uvx * c.Pitch;
                float cy = py - uvy * c.Pitch;
                float sweep = (Reflection.X * px + Reflection.Y * py) - ReflectionBias - c.Roll;
                float gLight = ShaderMath.SmoothStep(0f, 1f, sweep) + ReflectionStrength * ShaderMath.FastExpNeg(ReflectionSharpness * sweep * sweep);
                Vector3 panel = c.PanelBase + new Vector3(GlassReflection * gLight + PanelGlow * ShaderMath.SmoothStep(0f, 1f, -(Reflection.X * px + Reflection.Y * py)));
                float visible = -edge >= EdgeFalloff ? 1f : ShaderMath.SmoothStep(GlassInset, EdgeFalloff, -edge);
                float lamp = Disk(r, DiodeRadius, c.GridY) * Lens(uvx, uvy);
                float contrast = 1f + LampFalloff * (Reflection.X * cx + Reflection.Y * cy);
                panel += c.SitesBase * (contrast * visible * BloubMath.Lerp(LampCoverage, lamp, c.Sampling));
                if (-edge < EdgeFalloff)
                {
                    panel *= BloubMath.Lerp(Recess, 1f, ShaderMath.SmoothStep(0f, EdgeFalloff, -edge));
                }
                outR = panel.X; outG = panel.Y; outB = panel.Z; outA = 1f;
            }
            else
            {
                edge = c.Sdf.SampleWithGradient(px, py, out float gbx, out float gby);
                float gsx = c.Cos * gbx * c.InvScaleX - c.Sin * gby * c.InvScaleY;
                float gsy = c.Sin * gbx * c.InvScaleX + c.Cos * gby * c.InvScaleY;
                float nLen = MathF.Sqrt(gsx * gsx + gsy * gsy);
                if (nLen < ShaderMath.AngleEpsilon) nLen = ShaderMath.AngleEpsilon;
                float nx = gsx / nLen;
                float ny = gsy / nLen;

                float facing = nx * Light.X + ny * Light.Y;
                float light = BezelShade + EdgeLight * (0.5f + 0.5f * facing) + Glint * ShaderMath.FastPow16(MathF.Abs(facing));
                Vector3 finish = c.MetalBase * (light + Graze * MathF.Abs(facing));
                float outer = edge - Rim;
                float trim = ShaderMath.Coverage(outer + Trim, c.LocalPixel) - ShaderMath.Coverage(edge - Trim, c.LocalPixel);
                finish = Vector3.Min(finish + trim * light * c.MetalBase, Vector3.One);

                float bodyCov = ShaderMath.Coverage(edge, c.LocalPixel);
                Vector3 color = finish;
                if (bodyCov > 0f)
                {
                    float uvx = ShaderMath.Fract(px * c.InvPitch + 0.5f) - 0.5f;
                    float uvy = ShaderMath.Fract(py * c.InvPitch + 0.5f) - 0.5f;
                    float r = MathF.Sqrt(uvx * uvx + uvy * uvy);
                    float cx = px - uvx * c.Pitch;
                    float cy = py - uvy * c.Pitch;
                    float sweep = (Reflection.X * px + Reflection.Y * py) - ReflectionBias - c.Roll;
                    float gLight = ShaderMath.SmoothStep(0f, 1f, sweep) + ReflectionStrength * ShaderMath.FastExpNeg(ReflectionSharpness * sweep * sweep);
                    Vector3 panel = c.PanelBase + new Vector3(GlassReflection * gLight + PanelGlow * ShaderMath.SmoothStep(0f, 1f, -(Reflection.X * px + Reflection.Y * py)));
                    float visible = ShaderMath.SmoothStep(GlassInset, EdgeFalloff, -edge);
                    float lamp = Disk(r, DiodeRadius, c.GridY) * Lens(uvx, uvy);
                    float contrast = 1f + LampFalloff * (Reflection.X * cx + Reflection.Y * cy);
                    panel += c.SitesBase * (contrast * visible * BloubMath.Lerp(LampCoverage, lamp, c.Sampling));
                    panel *= BloubMath.Lerp(Recess, 1f, ShaderMath.SmoothStep(0f, EdgeFalloff, -edge));
                    color = Vector3.Lerp(finish, panel, bodyCov);
                }

                float side = outer;
                if (outer > -c.LocalPixel && outer < Thickness + ShadowWidth)
                {
                    float s2 = c.Sdf.Sample(px, py - Thickness) - Rim;
                    if (s2 < side) side = s2;
                }
                Vector3 casing = Vector3.Lerp(c.SideColor, finish * Shell, 1f - MathF.Max(0f, ny));
                color = Vector3.Lerp(casing, color, ShaderMath.Coverage(outer, c.LocalPixel));
                float mask = ShaderMath.Coverage(side, c.LocalPixel);
                float shadow = ShadowDepth * (1f - ShaderMath.SmoothStep(-ShadowWidth, ShadowWidth, side));
                outR = color.X * mask;
                outG = color.Y * mask;
                outB = color.Z * mask;
                outA = mask + (1f - mask) * shadow;
            }

            for (int e = 0; e < c.EyeCount; e++)
            {
                var eb = c.EyeBounds[e];
                if (px < eb.MinX || px > eb.MaxX || py < eb.MinY || py > eb.MaxY) continue;
                int n = c.EyeCounts[e];
                if (n < 3) continue;

                float uvx = ShaderMath.Fract(px * c.InvPitch + 0.5f) - 0.5f;
                float uvy = ShaderMath.Fract(py * c.InvPitch + 0.5f) - 0.5f;
                float ox = uvx * c.Pitch * c.Detail;
                float oy = uvy * c.Pitch * c.Detail;
                float eyeEdge = ShaderMath.DistanceToPath(c.EyePx[e], c.EyePy[e], n, px - ox, py - oy, out float enx, out float eny, step: 2);
                float signEdge = eyeEdge < 0f ? -1f : (eyeEdge > 0f ? 1f : 0f);
                float shell = MathF.Max(0f, eyeEdge + signEdge * (enx * ox + eny * oy));
                float power = 1f - ShaderMath.SmoothStep(-c.EyeW, c.EyeW, eyeEdge - c.EyeStrokeBias);
                float r = MathF.Sqrt(uvx * uvx + uvy * uvy);
                float near = 1f - ShaderMath.SmoothStep(0f, NearRadius, shell);
                float bloom = 1f - ShaderMath.SmoothStep(0f, BloomRadius, shell);
                float glow = BloomGain * bloom * bloom + NearGain * near;
                float led = power * BloubMath.Lerp(1f, Disk(r, LitRadius, c.GridY), c.Detail);
                float hot = CoreGain * power * BloubMath.Lerp(1f, ShaderMath.FastExpNeg(CoreFalloff * r * r), c.Detail);
                Vector3 eLight = Vector3.Lerp(c.EmitColor * (EmitterGain * Lens(uvx, uvy)), c.PeakVec, ShaderMath.Sat(hot + EdgeGain * power));
                eLight = Vector3.Lerp(c.IconBlend, eLight, c.Detail);
                Vector3 eRgb = Vector3.Lerp(c.EmitColor * glow, eLight, led);
                float eAlpha = glow + led * (1f - glow);

                float invE = 1f - eAlpha;
                outR = eRgb.X + outR * invE;
                outG = eRgb.Y + outG * invE;
                outB = eRgb.Z + outB * invE;
                outA = eAlpha + outA * invE;
            }

            ShaderMath.WritePremulPtr(dst, outR, outG, outB, outA);
        }
    }

    public void Draw(DrawingContext dc, Rect bounds, Frame frame, AvatarColors colors, double cssSize, long renderVersion, float renderScale = 1f)
    {
        float drawSide = MathF.Min(bounds.Width, bounds.Height);
        if (drawSide <= 0.5f) return;

        int bufSize = ShaderMath.ResolveRenderSize(bounds.Width, bounds.Height, renderScale, qualityFactor: 1.0f, desktopCap: 560, browserCap: 448);
        if (_bitmap is not null && !_bitmap.IsDisposed && _bitmapSize == bufSize && _lastRenderVersion == renderVersion)
        {
            float cx0 = bounds.X + (bounds.Width - drawSide) * 0.5f;
            float cy0 = bounds.Y + (bounds.Height - drawSide) * 0.5f;
            dc.DrawImage(_bitmap, new Rect(cx0, cy0, drawSide, drawSide), ImageSampling.Linear, 1f);
            return;
        }
        _lastRenderVersion = renderVersion;

        if (_bitmap is null || _bitmap.IsDisposed || _bitmapSize != bufSize)
        {
            _bitmap?.Dispose();
            _bitmap = new Bitmap(new PixelSize(bufSize, bufSize), PixelFormat.Rgba8888);
            _bitmapSize = bufSize;
        }

        var sdf = BodySdfCache.For(frame.Body.Radii);
        var tr = frame.Transform;
        float pixel = (float)(BloubConstants.ViewExtent / bufSize);
        float scaleX = (float)tr.ScaleX * BodyScale;
        float scaleY = (float)tr.ScaleY * BodyScale;
        float invScaleX = 1f / scaleX;
        float invScaleY = 1f / scaleY;
        float roll = (float)tr.Roll;
        float cos = MathF.Cos(roll);
        float sin = MathF.Sin(roll);
        float localPixel = pixel / MathF.Min(scaleX, scaleY);
        float reach = sdf.MaxRadius + OutlinePadding + (float)BloubConstants.EdgeMarginPixels * localPixel;

        Vector3 emitColor = ComputeEmission(colors.Body);
        double maxBody = Math.Max(colors.Body.R, Math.Max(colors.Body.G, colors.Body.B));
        Vector3 uColor = emitColor * (float)BloubMath.Lerp(PanelFloor, 1.0, maxBody);

        float pitch = MathF.Sqrt((2f / Columns) * (2f / Columns) +
            MathF.Pow((MinPitch * (float)BloubConstants.ViewExtent) / ((float)cssSize * BodyScale), 2f));
        float gridY = localPixel / pitch;
        float sampling = (float)BloubMath.Ease(pitch / localPixel, MinPixels, FullPixels);
        float detail = (float)BloubMath.Ease(1.0 / pitch, IconGrid, FullGrid) * sampling;

        var eyes = frame.Eyes;
        int eyeCount = Math.Min(eyes.Count, 2);
        float eyePad = EyePadding + localPixel;
        for (int e = 0; e < eyeCount; e++)
        {
            var pts = eyes[e].Points;
            int n = Math.Min(pts.Count, BloubConstants.MaxPathPoints);
            _eyeCounts[e] = n;
            float minX = float.PositiveInfinity, maxX = float.NegativeInfinity;
            float minY = float.PositiveInfinity, maxY = float.NegativeInfinity;
            var pxArr = _eyePx[e];
            var pyArr = _eyePy[e];
            for (int i = 0; i < n; i++)
            {
                float x = (float)pts[i].X;
                float y = (float)pts[i].Y;
                pxArr[i] = x;
                pyArr[i] = y;
                if (x < minX) minX = x;
                if (x > maxX) maxX = x;
                if (y < minY) minY = y;
                if (y > maxY) maxY = y;
            }
            _eyeBounds[e] = new EyeBox(minX - eyePad, maxX + eyePad, minY - eyePad, maxY + eyePad);
        }

        Vector3 peakVec = new(MathF.Max(emitColor.X, MathF.Max(emitColor.Y, emitColor.Z)));
        var ctx = new RowCtx(
            _bitmap.Address, _bitmap.RowBytes, bufSize, eyeCount, sdf,
            _eyeCounts, _eyeBounds, _eyePx, _eyePy,
            emitColor, peakVec, Metal + uColor * BezelTint, Graphite + uColor * GlassTint,
            new Vector3(LampBase) + uColor * LampTint, Graphite + uColor * Side,
            Vector3.Lerp(emitColor, peakVec, IconHighlight),
            bufSize * 0.5f, pixel, (float)tr.X, (float)tr.Y, cos, sin, invScaleX, invScaleY, roll,
            localPixel, reach, Rim + Thickness + ShadowWidth + localPixel, -ShaderMath.AaWidth * localPixel - 0.005f,
            pitch, 1f / pitch, gridY, sampling, detail,
            BloubMath.Lerp(ShaderMath.AaWidth * localPixel, CellFilter * pitch, detail),
            (1f - detail) * MinStrokePx * localPixel);

        ShaderMath.ParallelFor(0, bufSize, iy => RenderRow(iy, in ctx));

        _bitmap.Invalidate();
        float x0 = bounds.X + (bounds.Width - drawSide) * 0.5f;
        float y0 = bounds.Y + (bounds.Height - drawSide) * 0.5f;
        dc.DrawImage(_bitmap, new Rect(x0, y0, drawSide, drawSide), ImageSampling.Linear, 1f);
    }

    public void Dispose()
    {
        _bitmap?.Dispose();
        _bitmap = null;
    }
}
