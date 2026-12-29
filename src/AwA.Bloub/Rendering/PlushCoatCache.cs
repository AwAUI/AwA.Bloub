using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Threading;

namespace AwA.Bloub.Rendering;

/// <summary>
/// Process-wide lazily baked SIMD-packed (<see cref="Vector4"/>[]) mipmapped plush coat texture + deterministic LCG guard-hair groom.
/// </summary>
internal sealed class PlushCoatCache
{
    public const int CoatSize = 512;
    private const int BakedSegments = 5;
    private const float BakedWidth = 1.59f;

    public const float WaveFrequency = 8.5f;
    public const float WaveAmpX = 0.024f;
    public const float WaveAmpY = 0.013f;
    public const float TipFrequency = 1.69f;
    public const float BendLimit = 0.365f;
    public const float TipTaper = 0.84f;
    public const float LoftGain = 0.165f;
    public const float LoftWave = 0.025f;
    public const float LoftFrequency = 11f;
    public const float MinLength = 1e-7f;

    private static readonly Lazy<PlushCoatCache> s_shared = new(() => new PlushCoatCache(), LazyThreadSafetyMode.ExecutionAndPublication);
    public static PlushCoatCache Shared => s_shared.Value;

    /// <summary>SIMD-packed premultiplied RGBA mipmap levels (level 0 = 512×512 down to 1×1).</summary>
    private readonly Vector4[][] _mips;
    private readonly int[] _mipSizes;

    /// <summary>Precomputed 10,800 live guard hair roots matching <c>roots(GUARDS, "guard")</c>.</summary>
    public readonly float[] GuardRoots;

    private PlushCoatCache()
    {
        var baseMip = new Vector4[CoatSize * CoatSize];
        BakeUndercoat(baseMip);
        BakeFiberLayer(baseMip, GenerateRoots(PlushConstants.UnderfurCount, LayerKind.Underfur));
        BakeFiberLayer(baseMip, GenerateRoots(PlushConstants.PileCount, LayerKind.Pile));

        int levels = 0;
        for (int s = CoatSize; s >= 1; s >>= 1) levels++;
        _mips = new Vector4[levels][];
        _mipSizes = new int[levels];
        _mips[0] = baseMip;
        _mipSizes[0] = CoatSize;

        for (int lvl = 1; lvl < levels; lvl++)
        {
            int prevSize = _mipSizes[lvl - 1];
            int curSize = Math.Max(1, prevSize >> 1);
            var prev = _mips[lvl - 1];
            var cur = new Vector4[curSize * curSize];
            for (int y = 0; y < curSize; y++)
            {
                int sy0 = y * 2;
                int sy1 = Math.Min(sy0 + 1, prevSize - 1);
                int r0 = sy0 * prevSize;
                int r1 = sy1 * prevSize;
                int dr = y * curSize;
                for (int x = 0; x < curSize; x++)
                {
                    int sx0 = x * 2;
                    int sx1 = Math.Min(sx0 + 1, prevSize - 1);
                    cur[dr + x] = 0.25f * (prev[r0 + sx0] + prev[r0 + sx1] + prev[r1 + sx0] + prev[r1 + sx1]);
                }
            }
            _mips[lvl] = cur;
            _mipSizes[lvl] = curSize;
        }

        GuardRoots = GenerateRoots(PlushConstants.GuardCount, LayerKind.Guard);
    }

    private enum LayerKind { Underfur, Pile, Guard }

    private static float[] GenerateRoots(int count, LayerKind layer)
    {
        uint seed = layer switch
        {
            LayerKind.Underfur => 562u,
            LayerKind.Pile => 8955u,
            _ => 17348u,
        };
        double layerLen = layer switch
        {
            LayerKind.Underfur => 0.455,
            LayerKind.Pile => 0.93,
            _ => 1.11,
        };
        double layerWid = layer switch
        {
            LayerKind.Underfur => 1.38,
            LayerKind.Pile => 1.0,
            _ => 0.76,
        };
        bool live = layer == LayerKind.Guard;
        double depthStep = (Math.Sqrt(5.0) - 1.0) * 0.5;

        double Rand()
        {
            seed = unchecked(seed * 1664525u + 1013904223u);
            return seed / 4294967296.0;
        }

        var output = new float[count * PlushConstants.Stride];
        int offset = 0;

        for (int i = 0; i < count; i++)
        {
            double t = live ? (((i + 0.5) * depthStep) % 1.0) : (i + Rand()) / count;
            double depth = t * (live ? 0.235 + 0.765 * t : 0.46 + 0.54 * t);
            double z = Math.Sqrt(depth);
            double r = Math.Sqrt(1.0 - depth);
            double turn = 1.0 - Rand();
            double angleOnDisk = turn * BloubConstants.Tau;
            double x = Math.Cos(angleOnDisk) * r;
            double y = Math.Sin(angleOnDisk) * r;

            double m = x + 0.063 * Math.Sin(3 * x - 4 * y) + 0.019 * Math.Cos(15 * y + 6 * x);
            double n = -y + 0.054 * Math.Cos(5 * x + y) + 0.018 * Math.Sin(11 * x - 12 * y);
            double flow = 0.52 * Math.Sin(9 * m - 6 * n) + 0.33 * Math.Cos(14 * n + 5 * m) + 0.18 * Math.Sin(22 * m + 17 * n);
            double locks = 0.62 * Math.Cos(32 * m - 15 * n + 3 * flow) + 0.38 * Math.Sin(51 * n + 23 * m + 2 * flow);
            double wisps = Math.Sin(83 * m + 17 * n + 4 * locks) * Math.Cos(61 * n - 39 * m) + 0.43 * Math.Cos(133 * m + 94 * n);
            double tuft = 0.74 * locks + 0.26 * wisps;
            double wave = 0.245 * flow + 0.14 * tuft;
            double loft = 0.05 * flow + 0.11 * tuft;

            double vx = x * (0.46 + 0.54 * r) + (0.24 + 0.48 * flow) * z;
            double vy = y * r * r + (1.22 + 0.18 * Math.Cos(3 * x)) * z;
            bool flyaway = live && Rand() < 0.035;
            double sLen = flyaway ? 1.34 : layerLen;
            double sWid = flyaway ? 0.47 : layerWid;
            double spread = flyaway ? 1.28 : 0.55;
            double angle = Math.Atan2(vy, vx) - wave - (Rand() - 0.5) * spread;
            double bend = 0.058 * tuft + 0.049 * flow + (Rand() - 0.5) * 0.16;
            double length = (0.068 + 0.088 * Rand() + 0.047 * Rand()) * (0.766 + 0.294 * r * r);
            double reach = length * (1.0 + loft) * sLen;
            double width = (0.00119 + 0.00248 * Rand()) * sWid;
            double shade = 0.05 * flow + 0.055 * locks + 0.024 * wisps + 0.38 * loft + 0.333 * (Rand() - 0.5);
            double phase = Rand();
            double flex = Rand();
            double flex7 = flex * flex;
            flex7 = flex7 * flex7 * flex7 * flex;

            output[offset++] = (float)x;
            output[offset++] = (float)y;
            output[offset++] = (float)(reach * Math.Cos(angle));
            output[offset++] = (float)(reach * Math.Sin(angle));
            output[offset++] = (float)bend;
            output[offset++] = (float)phase;
            output[offset++] = (float)(0.427 + 0.49 * shade + 0.096 * flex7);
            output[offset++] = (float)width;
            output[offset++] = (float)flex;
            output[offset++] = (float)turn;
        }
        return output;
    }

    private static void BakeUndercoat(Vector4[] buf)
    {
        for (int iy = 0; iy < CoatSize; iy++)
        {
            float vy = ((iy + 0.5f) / CoatSize) * 2f - 1f;
            int rowOff = iy * CoatSize;
            for (int ix = 0; ix < CoatSize; ix++)
            {
                float vx = ((ix + 0.5f) / CoatSize) * 2f - 1f;
                float r = MathF.Sqrt(vx * vx + vy * vy) * PlushConstants.CoatExtent;
                float a = 1f - ShaderMath.SmoothStep(-0.07f, 0.012f, r - 1f);
                if (a <= 0f) continue;
                buf[rowOff + ix] = new Vector4(0.5f * a, 0.5f * a, 0.485f * a, a);
            }
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float EvaluateStrand(
        float t,
        float dirX, float dirY,
        float guideZ, float guideW,
        float traitX,
        float curvature,
        out float pathX, out float pathY,
        out float tanX, out float tanY)
    {
        float acrossX = dirY * curvature;
        float acrossY = -dirX * curvature;
        float phase = guideW * ShaderMath.TauF;
        float phi = t * WaveFrequency + phase;
        float arch = 0.5f * ShaderMath.TauF * t;
        float tip = phi * TipFrequency;
        ShaderMath.FastSinCos(arch, out float sinArch, out float cosArch);
        ShaderMath.FastSinCos(phi, out float sinPhi, out float cosPhi);
        ShaderMath.FastSinCos(tip, out float sinTip, out float cosTip);
        float bend = guideZ * sinArch
                   + WaveAmpX * (sinPhi - ShaderMath.FastSin(phase))
                   + WaveAmpY * t * sinTip;
        float turn = guideZ * 0.5f * ShaderMath.TauF * cosArch
                   + WaveAmpX * WaveFrequency * cosPhi
                   + WaveAmpY * (sinTip + t * WaveFrequency * TipFrequency * cosTip);
        float limit = 1f / (1f + MathF.Abs(bend) / BendLimit);
        float limit2 = limit * limit;
        tanX = dirX + acrossX * turn * limit2;
        tanY = dirY + acrossY * turn * limit2;
        pathX = dirX * t + acrossX * bend * limit;
        pathY = dirY * t + acrossY * bend * limit;
        return traitX + LoftGain * t + LoftWave * ShaderMath.FastSin(phase + t * LoftFrequency);
    }

    private static void BakeFiberLayer(Vector4[] buf, float[] roots)
    {
        int count = roots.Length / PlushConstants.Stride;
        float texel = (2f * PlushConstants.CoatExtent) / CoatSize;
        float invBorder = 0.5f / PlushConstants.CoatExtent;
        Span<float> cx = stackalloc float[BakedSegments + 1];
        Span<float> cy = stackalloc float[BakedSegments + 1];
        Span<float> spanW = stackalloc float[BakedSegments + 1];
        Span<Vector4> col = stackalloc Vector4[BakedSegments + 1];

        for (int s = 0; s < count; s++)
        {
            int o = s * PlushConstants.Stride;
            float rootX = roots[o];
            float rootY = roots[o + 1];
            float gX = roots[o + 2];
            float gY = roots[o + 3];
            float gZ = roots[o + 4];
            float gW = roots[o + 5];
            float traitX = roots[o + 6];
            float traitY = roots[o + 7];

            for (int k = 0; k <= BakedSegments; k++)
            {
                float t = k / (float)BakedSegments;
                float loft = EvaluateStrand(t, gX, gY, gZ, gW, traitX, 1f, out float px, out float py, out float tx, out float ty);
                float tLen = MathF.Max(MinLength, MathF.Sqrt(tx * tx + ty * ty));
                float nx = tx / tLen;
                float ny = ty / tLen;
                float width = traitY * BakedWidth * (1f - TipTaper * t * t);
                float sp = MathF.Max(width, texel);
                float cov = width / sp;

                cx[k] = ((rootX + px) * invBorder + 0.5f) * CoatSize;
                cy[k] = ((rootY + py) * invBorder + 0.5f) * CoatSize;
                spanW[k] = sp * invBorder * CoatSize;
                col[k] = new Vector4(
                    (nx * nx - ny * ny) * 0.5f + 0.5f,
                    (2f * nx * ny) * 0.5f + 0.5f,
                    ShaderMath.Sat(loft),
                    (0.92f - 0.29f * t * t) * cov);
            }

            for (int k = 0; k < BakedSegments; k++)
            {
                RasterizeBakedSegment(buf, CoatSize, cx[k], cy[k], spanW[k], col[k], cx[k + 1], cy[k + 1], spanW[k + 1], col[k + 1]);
            }
        }
    }

    private static void RasterizeBakedSegment(
        Vector4[] buf, int size,
        float x0, float y0, float w0, Vector4 c0,
        float x1, float y1, float w1, Vector4 c1)
    {
        float dx = x1 - x0;
        float dy = y1 - y0;
        float len2 = dx * dx + dy * dy;
        float maxW = MathF.Max(w0, w1) * 1.1f;
        int minX = Math.Max(0, (int)MathF.Ceiling(MathF.Min(x0, x1) - maxW - 0.5f));
        int maxX = Math.Min(size - 1, (int)MathF.Floor(MathF.Max(x0, x1) + maxW - 0.5f));
        int minY = Math.Max(0, (int)MathF.Ceiling(MathF.Min(y0, y1) - maxW - 0.5f));
        int maxY = Math.Min(size - 1, (int)MathF.Floor(MathF.Max(y0, y1) + maxW - 0.5f));
        float invLen2 = len2 > 1e-6f ? 1f / len2 : 0f;

        for (int iy = minY; iy <= maxY; iy++)
        {
            float py = iy + 0.5f;
            int rowOff = iy * size;
            for (int ix = minX; ix <= maxX; ix++)
            {
                float px = ix + 0.5f;
                float u = ((px - x0) * dx + (py - y0) * dy) * invLen2;
                if (u < 0f || u > 1f) continue;
                float qx = x0 + dx * u;
                float qy = y0 + dy * u;
                float dist = MathF.Sqrt((px - qx) * (px - qx) + (py - qy) * (py - qy));
                float w = w0 + (w1 - w0) * u;
                float vEdge = w > 1e-5f ? dist / w : 2f;
                if (vEdge >= 1.04f) continue;
                float fade = 1f - ShaderMath.SmoothStep(0.48f, 1.04f, vEdge);
                Vector4 c = Vector4.Lerp(c0, c1, u);
                float a = c.W * fade;
                if (a <= 0.0005f) continue;

                int idx = rowOff + ix;
                buf[idx] = new Vector4(c.X * a, c.Y * a, c.Z * a, a) + buf[idx] * (1f - a);
            }
        }
    }

    /// <summary>SIMD trilinear mipmap sample of the baked premultiplied coat texture.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Vector4 SampleLod(float u, float v, float lod)
    {
        if (u < 0f || u > 1f || v < 0f || v > 1f) return Vector4.Zero;
        int maxLvl = _mips.Length - 1;
        float clamped = BloubMath.Clamp(lod, 0f, maxLvl);
        int l0 = (int)clamped;
        int l1 = Math.Min(l0 + 1, maxLvl);
        float frac = clamped - l0;
        var s0 = SampleLevel(l0, u, v);
        if (frac <= 0.01f || l0 == l1) return s0;
        var s1 = SampleLevel(l1, u, v);
        return Vector4.Lerp(s0, s1, frac);
    }

    /// <summary>Fast nearest-mip SIMD bilinear sample (for low-frequency tuft relief).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public Vector4 SampleNearestMip(float u, float v, int level)
    {
        if (u < 0f || u > 1f || v < 0f || v > 1f) return Vector4.Zero;
        return SampleLevel(Math.Clamp(level, 0, _mips.Length - 1), u, v);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private Vector4 SampleLevel(int level, float u, float v)
    {
        int size = _mipSizes[level];
        var data = _mips[level];
        float fx = u * size - 0.5f;
        float fy = v * size - 0.5f;
        int x0 = (int)MathF.Floor(fx);
        int y0 = (int)MathF.Floor(fy);
        float tx = fx - x0;
        float ty = fy - y0;
        int x1 = x0 + 1;
        int y1 = y0 + 1;

        // Only a half-texel strip at the boundary needs clamping.
        if ((uint)x0 >= (uint)(size - 1) || (uint)y0 >= (uint)(size - 1))
        {
            x0 = Math.Max(0, x0);
            x1 = Math.Min(size - 1, x1);
            y0 = Math.Max(0, y0);
            y1 = Math.Min(size - 1, y1);
        }

        int r0 = y0 * size;
        int r1 = y1 * size;
        Vector4 top = data[r0 + x0] + (data[r0 + x1] - data[r0 + x0]) * tx;
        Vector4 bot = data[r1 + x0] + (data[r1 + x1] - data[r1 + x0]) * tx;
        return top + (bot - top) * ty;
    }
}
