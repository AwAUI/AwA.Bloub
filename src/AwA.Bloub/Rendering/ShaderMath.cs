using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using AwAUI.Graphics;

namespace AwA.Bloub.Rendering;

/// <summary>
/// Signed distance grid for a 512-sample body silhouette. Stable shapes share an immutable
/// grid. Intermediate shapes reuse a private grid for the duration of the transition.
/// </summary>
internal sealed class BodySdfCache
{
    public const int GridSize = 256;
    public const float Extent = 1.56f;
    private const float InvExtent2 = 1f / (2f * Extent);
    private const float ScaleToGrid = (GridSize - 1) * InvExtent2;
    public const float CellWorld = (2f * Extent) / (GridSize - 1);

    private static readonly ConditionalWeakTable<double[], BodySdfCache> s_cache = new();

    private readonly float[] _sdf = new float[GridSize * GridSize];
    private readonly float[] _radii = new float[BloubConstants.RadialSamples];
    public float MaxRadius { get; private set; }

    private BodySdfCache(double[] radii) => Build(radii);

    public static BodySdfCache For(double[] radii)
        => s_cache.GetValue(radii, static r => new BodySdfCache(r));

    public static BodySdfCache ForFrame(double[] radii, double[] target, ref BodySdfCache? transition)
    {
        if (ReferenceEquals(radii, target))
        {
            transition = null;
            return For(radii);
        }

        // At t=0 the frame can still refer to the previous preset.
        if (s_cache.TryGetValue(radii, out var previous)) return previous;
        if (transition is null) transition = new BodySdfCache(radii);
        else transition.Build(radii);
        return transition;
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void Build(double[] radii)
    {
        float maxR = 0f;
        for (int i = 0; i < radii.Length; i++)
        {
            float r = (float)radii[i];
            _radii[i] = r;
            if (r > maxR) maxR = r;
        }
        MaxRadius = maxR;

        ShaderMath.ParallelFor(0, GridSize, iy =>
        {
            float py = -Extent + iy * CellWorld;
            int rowOff = iy * GridSize;
            if (!ShaderMath.UseVectorMath)
            {
                for (int ix = 0; ix < GridSize; ix++)
                    _sdf[rowOff + ix] = ShaderMath.EdgeDistance(_radii, -Extent + ix * CellWorld, py);
                return;
            }
            for (int ix = 0; ix < GridSize; ix += 4)
            {
                var px = new Vector4(ix, ix + 1, ix + 2, ix + 3) * CellWorld - new Vector4(Extent);
                ShaderMath.EdgeDistance(_radii, px, py).CopyTo(_sdf, rowOff + ix);
            }
        });
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public float Sample(float px, float py)
    {
        float gx = (px + Extent) * ScaleToGrid;
        float gy = (py + Extent) * ScaleToGrid;
        if (gx <= 0f || gx >= GridSize - 1 || gy <= 0f || gy >= GridSize - 1)
        {
            return MathF.Sqrt(px * px + py * py) - MaxRadius;
        }
        int x0 = (int)gx;
        int y0 = (int)gy;
        float fx = gx - x0;
        float fy = gy - y0;
        int i00 = y0 * GridSize + x0;
        var s = _sdf;
        float d00 = s[i00];
        float d10 = s[i00 + 1];
        float d01 = s[i00 + GridSize];
        float d11 = s[i00 + GridSize + 1];
        float top = d00 + (d10 - d00) * fx;
        float bot = d01 + (d11 - d01) * fx;
        return top + (bot - top) * fy;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public float SampleWithGradient(float px, float py, out float gxOut, out float gyOut)
    {
        float gx = (px + Extent) * ScaleToGrid;
        float gy = (py + Extent) * ScaleToGrid;
        if (gx <= 1f || gx >= GridSize - 2 || gy <= 1f || gy >= GridSize - 2)
        {
            float r = MathF.Sqrt(px * px + py * py);
            float inv = r > 1e-6f ? 1f / r : 1f;
            gxOut = px * inv;
            gyOut = py * inv;
            return r - MaxRadius;
        }
        int x0 = (int)gx;
        int y0 = (int)gy;
        float fx = gx - x0;
        float fy = gy - y0;
        int i00 = y0 * GridSize + x0;
        var s = _sdf;
        float d00 = s[i00];
        float d10 = s[i00 + 1];
        float d01 = s[i00 + GridSize];
        float d11 = s[i00 + GridSize + 1];

        float top = d00 + (d10 - d00) * fx;
        float bot = d01 + (d11 - d01) * fx;
        gxOut = (d10 - d00) * (1f - fy) + (d11 - d01) * fy;
        gyOut = (d01 - d00) * (1f - fx) + (d11 - d10) * fx;
        return top + (bot - top) * fy;
    }
}

internal static class ShaderMath
{
    // NetWasm lowers Vector4 directly. Avoid software-emulated SIMD in scalar .NET runtimes.
    public static bool UseVectorMath => OperatingSystem.IsBrowser() || Vector.IsHardwareAccelerated;

    public const int SampleCount = BloubConstants.RadialSamples;
    public const int SampleMask = SampleCount - 1;
    public const float TauF = (float)BloubConstants.Tau;
    public const float InvTauF = 1f / TauF;
    public const float StepF = TauF / SampleCount;
    public static readonly float TurnCos = MathF.Cos(StepF);
    public static readonly float TurnSin = MathF.Sin(StepF);

    public const float AngleEpsilon = 1e-8f;
    public const float MinEdgeSquared = 1e-12f;
    public const float MinNormalLength = 1e-6f;
    public const float Band = 0.51f;
    public const int Span = 13;
    public const float AaWidth = 0.69f;

    // Fast LUTs (fit comfortably in L1/L2 cache, eliminating libm Pow/Exp/Sin/Cos in pixel loops!)
    private const int PowLutSize = 1024;
    private static readonly float[] s_pow24Lut = BuildPowLut(2.4f);

    private const int TrigBits = 12;
    private const int TrigSize = 1 << TrigBits; // 4096 entries (16 KB)
    private const int TrigMask = TrigSize - 1;
    private const float RadToTrig = TrigSize / TauF;
    private static readonly float[] s_sinLut = BuildSinLut();

    private const int ExpLutSize = 2048; // 8 KB covering exp(-x) for x in [0, 12]
    private const float ExpLutMax = 12f;
    private const float ExpLutScale = ExpLutSize / ExpLutMax;
    private static readonly float[] s_expNegLut = BuildExpNegLut();

    private static float[] BuildPowLut(float exp)
    {
        var lut = new float[PowLutSize + 1];
        for (int i = 0; i <= PowLutSize; i++) lut[i] = MathF.Pow(i / (float)PowLutSize, exp);
        return lut;
    }

    private static float[] BuildSinLut()
    {
        var lut = new float[TrigSize];
        for (int i = 0; i < TrigSize; i++) lut[i] = MathF.Sin(i * (TauF / TrigSize));
        return lut;
    }

    private static float[] BuildExpNegLut()
    {
        var lut = new float[ExpLutSize + 1];
        for (int i = 0; i <= ExpLutSize; i++) lut[i] = MathF.Exp(-i * (ExpLutMax / ExpLutSize));
        return lut;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float FastSin(float rad)
    {
        float pos = rad * RadToTrig;
        int i = (int)MathF.Floor(pos);
        float f = pos - i;
        float s0 = s_sinLut[i & TrigMask];
        float s1 = s_sinLut[(i + 1) & TrigMask];
        return s0 + (s1 - s0) * f;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float FastCos(float rad)
    {
        float pos = rad * RadToTrig + (TrigSize >> 2);
        int i = (int)MathF.Floor(pos);
        float f = pos - i;
        float s0 = s_sinLut[i & TrigMask];
        float s1 = s_sinLut[(i + 1) & TrigMask];
        return s0 + (s1 - s0) * f;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void FastSinCos(float rad, out float sin, out float cos)
    {
        float pos = rad * RadToTrig;
        int i = (int)MathF.Floor(pos);
        float f = pos - i;
        int i0 = i & TrigMask;
        int i1 = (i + 1) & TrigMask;
        sin = s_sinLut[i0] + (s_sinLut[i1] - s_sinLut[i0]) * f;
        int c0 = (i + (TrigSize >> 2)) & TrigMask;
        int c1 = (c0 + 1) & TrigMask;
        cos = s_sinLut[c0] + (s_sinLut[c1] - s_sinLut[c0]) * f;
    }

    /// <summary>Fast LUT for exp(-x) where x >= 0 (returns 0 for x >= 12).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float FastExpNeg(float x)
    {
        if (x <= 0f) return 1f;
        if (x >= ExpLutMax) return 0f;
        float pos = x * ExpLutScale;
        int i = (int)pos;
        float f = pos - i;
        return s_expNegLut[i] + (s_expNegLut[i + 1] - s_expNegLut[i]) * f;
    }

    /// <summary>Fast atan2(y, x) / (2π) in [0, 1) accurate to &lt; 0.00015 turns (10x tighter than 1/512 radial step).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float FastAtan2Turn(float y, float x)
    {
        float ax = MathF.Abs(x);
        float ay = MathF.Abs(y);
        float mn = ax < ay ? ax : ay;
        float mx = ax > ay ? ax : ay;
        if (mx < 1e-12f) return 0f;
        float a = mn / mx;
        float s = a * a;
        // Minimax rational approximation on [0, 1] in radians, converted to turns
        float r = ((-0.0464964749f * s + 0.15931422f) * s - 0.327622764f) * s * a + a;
        if (ay > ax) r = 1.57079637f - r;
        if (x < 0f) r = 3.14159274f - r;
        if (y < 0f) r = -r;
        float turn = r * InvTauF;
        return turn < 0f ? turn + 1f : turn;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float FastPow24(float x)
    {
        if (x <= 0f) return 0f;
        if (x >= 1f) return 1f;
        float pos = x * PowLutSize;
        int i = (int)pos;
        float f = pos - i;
        return s_pow24Lut[i] + (s_pow24Lut[i + 1] - s_pow24Lut[i]) * f;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float FastPow12(float x)
    {
        float x2 = x * x;
        float x4 = x2 * x2;
        return x4 * x4 * x4;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float FastPow16(float x)
    {
        float x2 = x * x;
        float x4 = x2 * x2;
        float x8 = x4 * x4;
        return x8 * x8;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float Sat(float x) => x < 0f ? 0f : (x > 1f ? 1f : x);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector3 Sat(Vector3 v) => Vector3.Clamp(v, Vector3.Zero, Vector3.One);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float Fract(float x) => x - MathF.Floor(x);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float SmoothStep(float e0, float e1, float x)
    {
        float t = Sat((x - e0) / (e1 - e0));
        return t * t * (3f - 2f * t);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float Coverage(float distance, float localPixel)
    {
        float w = AaWidth * localPixel;
        return 1f - SmoothStep(-w, w, distance);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector4 Gather(float[] radii, int x, int y, int z, int w, int k)
        => new(radii[(x + k) & SampleMask], radii[(y + k) & SampleMask],
               radii[(z + k) & SampleMask], radii[(w + k) & SampleMask]);

    // Four adjacent cells share the same angular step. Keep each cell's initial
    // polar angle and use the same 27-segment projection as the scalar form.
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    public static Vector4 EdgeDistance(float[] radii, Vector4 qx, float qy)
    {
        Vector4 index = new Vector4(
            MathF.Atan2(qy, qx.X + AngleEpsilon), MathF.Atan2(qy, qx.Y + AngleEpsilon),
            MathF.Atan2(qy, qx.Z + AngleEpsilon), MathF.Atan2(qy, qx.W + AngleEpsilon)) / StepF;
        Vector4 mid = new(MathF.Floor(index.X), MathF.Floor(index.Y), MathF.Floor(index.Z), MathF.Floor(index.W));
        int ix = (int)mid.X, iy = (int)mid.Y, iz = (int)mid.Z, iw = (int)mid.W;
        Vector4 r = Vector4.SquareRoot(qx * qx + new Vector4(qy * qy));
        Vector4 r0 = Gather(radii, ix, iy, iz, iw, 0);
        Vector4 r1 = Gather(radii, ix, iy, iz, iw, 1);
        Vector4 delta = r - (r0 + (r1 - r0) * (index - mid));
        var active = Vector4.LessThanOrEqual(Vector4.Abs(delta), new Vector4(Band));
        if (active == Vector4.Zero) return delta;

        Vector4 phase = (mid - new Vector4(Span) - index) * StepF;
        Vector4 ax = new(MathF.Cos(phase.X), MathF.Cos(phase.Y), MathF.Cos(phase.Z), MathF.Cos(phase.W));
        Vector4 ay = new(MathF.Sin(phase.X), MathF.Sin(phase.Y), MathF.Sin(phase.Z), MathF.Sin(phase.W));
        Vector4 rStart = Gather(radii, ix, iy, iz, iw, -Span);
        Vector4 aX = ax * rStart - r;
        Vector4 aY = ay * rStart;
        Vector4 nearest = delta * delta;
        for (int k = 1; k <= 2 * Span + 1; k++)
        {
            Vector4 nax = TurnCos * ax - TurnSin * ay;
            ay = TurnSin * ax + TurnCos * ay;
            ax = nax;
            Vector4 rk = Gather(radii, ix, iy, iz, iw, k - Span);
            Vector4 bX = ax * rk - r;
            Vector4 bY = ay * rk;
            Vector4 sx = bX - aX;
            Vector4 sy = bY - aY;
            Vector4 denom = Vector4.MaxNative(sx * sx + sy * sy, new Vector4(MinEdgeSquared));
            Vector4 t = Vector4.ClampNative(-(aX * sx + aY * sy) / denom, Vector4.Zero, Vector4.One);
            Vector4 ox = aX + sx * t;
            Vector4 oy = aY + sy * t;
            nearest = Vector4.MinNative(nearest, ox * ox + oy * oy);
            aX = bX;
            aY = bY;
        }
        return Vector4.ConditionalSelect(active, Vector4.CopySign(Vector4.SquareRoot(nearest), delta), delta);
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    public static float EdgeDistance(float[] radii, float qx, float qy)
    {
        float index = MathF.Atan2(qy, qx + AngleEpsilon) / StepF;
        int mid = (int)MathF.Floor(index);
        float frac = index - mid;
        float r = MathF.Sqrt(qx * qx + qy * qy);
        float r0 = radii[mid & SampleMask];
        float r1 = radii[(mid + 1) & SampleMask];
        float delta = r - (r0 + (r1 - r0) * frac);
        if (MathF.Abs(delta) > Band)
        {
            return delta;
        }

        int start = mid - Span;
        float phase = (start - index) * StepF;
        float ax = MathF.Cos(phase);
        float ay = MathF.Sin(phase);
        float rStart = radii[start & SampleMask];
        float aX = ax * rStart - r;
        float aY = ay * rStart;
        float nearest = delta * delta;
        float tc = TurnCos;
        float ts = TurnSin;

        for (int k = 1; k <= 2 * Span + 1; k++)
        {
            float nax = tc * ax - ts * ay;
            float nay = ts * ax + tc * ay;
            ax = nax;
            ay = nay;
            float rk = radii[(start + k) & SampleMask];
            float bX = ax * rk - r;
            float bY = ay * rk;
            float sx = bX - aX;
            float sy = bY - aY;
            float denom = sx * sx + sy * sy;
            if (denom < MinEdgeSquared) denom = MinEdgeSquared;
            float t = -(aX * sx + aY * sy) / denom;
            if (t < 0f) t = 0f;
            else if (t > 1f) t = 1f;
            float ox = aX + sx * t;
            float oy = aY + sy * t;
            float d2 = ox * ox + oy * oy;
            if (d2 < nearest) nearest = d2;
            aX = bX;
            aY = bY;
        }

        return (delta < 0f ? -1f : (delta > 0f ? 1f : 0f)) * MathF.Sqrt(nearest);
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    public static float DistanceToPath(float[] px, float[] py, int n, float qx, float qy, out float nx, out float ny, int step = 1)
    {
        bool inside = false;
        int lastIdx = ((n - 1) / step) * step;
        float ax = px[lastIdx];
        float ay = py[lastIdx];
        float nearest = 1e8f;
        float dx = 0f;
        float dy = 0f;

        for (int i = 0; i <= lastIdx; i += step)
        {
            float bx = px[i];
            float by = py[i];
            float ex = bx - ax;
            float ey = by - ay;
            float vx = qx - ax;
            float vy = qy - ay;
            float denom = ex * ex + ey * ey;
            if (denom < MinEdgeSquared) denom = MinEdgeSquared;
            float along = (vx * ex + vy * ey) / denom;
            if (along < 0f) along = 0f;
            else if (along > 1f) along = 1f;
            float ox = vx - ex * along;
            float oy = vy - ey * along;
            float sq = ox * ox + oy * oy;
            if (sq < nearest)
            {
                nearest = sq;
                dx = ox;
                dy = oy;
            }
            if ((ay > qy) != (by > qy) && vx < ex * vy / ey)
            {
                inside = !inside;
            }
            ax = bx;
            ay = by;
        }

        float dist = MathF.Sqrt(nearest);
        if (dist > MinNormalLength)
        {
            float inv = 1f / dist;
            nx = dx * inv;
            ny = dy * inv;
        }
        else
        {
            nx = 1f;
            ny = 0f;
        }
        return inside ? -dist : dist;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static byte ToByte(float v)
    {
        if (v <= 0f) return 0;
        if (v >= 1f) return 255;
        return (byte)(v * 255f + 0.5f);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static unsafe void WritePremulPtr(byte* dst, float pr, float pg, float pb, float a)
    {
        dst[0] = ToByte(pr);
        dst[1] = ToByte(pg);
        dst[2] = ToByte(pb);
        dst[3] = ToByte(a);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static unsafe void BlendPremulOverPtr(byte* dst, float sr, float sg, float sb, float sa)
    {
        if (sa <= 0f) return;
        if (sa >= 0.9995f)
        {
            dst[0] = ToByte(sr);
            dst[1] = ToByte(sg);
            dst[2] = ToByte(sb);
            dst[3] = 255;
            return;
        }
        float invA = 1f - sa;
        float dr = dst[0] * (1f / 255f);
        float dg = dst[1] * (1f / 255f);
        float db = dst[2] * (1f / 255f);
        float da = dst[3] * (1f / 255f);
        dst[0] = ToByte(sr + dr * invA);
        dst[1] = ToByte(sg + dg * invA);
        dst[2] = ToByte(sb + db * invA);
        dst[3] = ToByte(sa + da * invA);
    }

    public static readonly bool SingleThreaded = OperatingSystem.IsBrowser() || Environment.ProcessorCount <= 1;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void ParallelFor(int fromInclusive, int toExclusive, Action<int> body)
    {
        if (SingleThreaded || toExclusive - fromInclusive <= 1)
        {
            for (int i = fromInclusive; i < toExclusive; i++)
            {
                body(i);
            }
            return;
        }
        Parallel.For(fromInclusive, toExclusive, body);
    }

    public static int ResolveRenderSize(
        float width,
        float height,
        float renderScale = 1f,
        float qualityFactor = 1f,
        int desktopCap = 560,
        int browserCap = 448)
    {
        float dpr = Math.Clamp(float.IsFinite(renderScale) ? renderScale : 1f, 1f, 3f);
        float physSide = MathF.Min(width, height) * dpr;
        int cap = OperatingSystem.IsBrowser() ? browserCap : desktopCap;
        int px = (int)MathF.Ceiling(physSide * qualityFactor);
        return Math.Clamp(px, 48, cap);
    }
}
