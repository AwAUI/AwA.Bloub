using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using AwAUI;
using AwAUI.Graphics;

namespace AwA.Bloub.Rendering;

/// <summary>
/// Extreme-performance pure-managed parallel Plush renderer:
/// SIMD coat lookup, LUT/polynomial lighting, single-lookup precomputed brush dent gradient,
/// dedicated <see cref="MethodImplOptions.AggressiveOptimization"/> row/band workers (full JIT speed even in Debug!),
/// and lock-free Y-band parallel guard-hair rasterization.
/// </summary>
internal sealed unsafe class PlushMaterialRenderer : IDisposable
{
    private const float BodyScale = 0.905f;
    private const float FloorClearance = 0.165f;
    private const float ShadowOpacity = 0.43f;
    private const float EyePadding = 0.08f;
    private const double MinRise = 1e-6;

    private static readonly double MidSize = Math.Sqrt(220.0 * 560.0);
    private static readonly double Slope = (2.0 * Math.Log(0.9 / 0.1)) / Math.Log(560.0 / 220.0);

    private const float Wrap = 0.48f;
    private const float MidLight = 0.639f;
    private const float MidHeight = 0.525f;
    private static readonly Vector3 Luma = new(0.2126f, 0.7152f, 0.0722f);
    private const float LightGain = 0.37f;
    private const float MinLightGain = 0.24f;
    private const float HighlightRange = 0.46f;
    private const float ToneReserve = 0.06f;
    private const float Shoulder = 0.12f;
    private const float SpreadStart = 0.6f;
    private const float ContrastGain = 0.30f;
    private const float ShadowStart = 0.87f;
    private const float RecoveryBase = 0.4f;
    private const float RecoveryGain = 3f;
    private const float RecoveryLimit = 0.95f;
    private const float CubicWeight = 0.7f;
    private const float Epsilon = 1e-6f;
    private const float RimBase = 0.44f;
    private const float CombShade = 0.025f;
    private const float DentShade = 0.09f;
    private const float DentScatter = 0.24f;
    private const float RimSoftness = 0.09f;
    private const float CrownHeight = 1.26f;
    private const float DriftGain = 0.095f;

    private const float NapCoverage = 0.25f;
    private const float NapBias = -1.03f;
    private const float PileRadius = 1.055f;
    private const float EdgeAa = 0.81f;
    private const float MinAlpha = 0.001f;
    private const float PressLight = 0.115f;
    private const float DarkPressLimit = 0.26f;
    private const float PressSheen = 0.21f;
    private const float DentPress = 0.049f;
    private const float CombTilt = 0.23f;
    private const float CombGain = 0.48f;
    private const float MinLoftRadius = 0.0284f;
    private const float TuftGain = 0.18f;
    private const float TuftSlope = 0.50f;
    private const float LightReach = 0.044f;
    private const float CavityShade = 0.34f;
    private static readonly Vector3 ShadowTint = new(0.135f, 0.081f, 0.065f);

    private const float LiveWidth = 1.1f;
    private const float FullDetail = 880f;
    private const double DensityPower = 1.36;
    private const float NapWidth = 0.45f;
    private const float WidthPower = 4f;
    private const float GuardWidth = 0.00185f;
    private const float MinDetail = 18f;
    private const float SurfaceTurn = 0.84f;
    private const float PixelPad = 0.9f;
    private const float FlutterAmp = 0.0055f;
    private const float PuffAmp = 0.007f;
    private const float RootComb = 0.23f;
    private const float PressRetraction = 0.29f;
    private const float PressInset = 0.036f;
    private const float TipLoft = 0.047f;
    private const float TipScatter = 0.37f;
    private const float TipAlpha = 0.29f;
    private const float DensityFade = 0.12f;

    private const float TuftScale = 0.28f;
    private const float CrossGain = 0.63f;
    private const float MinContactPx = 1.5f;
    private const float NapContact = 0.12f;
    private const float FeltBevel = 0.042f;
    private const float EdgeSoftness = 1.12f;
    private const float IconSoftness = 0.652f;
    private const float GrainInset = 1.65f;
    private const float GrainScale = 177f;
    private const float GrainGain = 0.075f;
    private const float StitchWeight = 0.18f;

    private const int YBands = 8;
    private const int SegsPerStrand = 4;

    private struct GuardSeg
    {
        public float X0, Y0, W0, R0, G0, B0, A0;
        public float X1, Y1, W1, R1, G1, B1, A1;
    }

    private readonly struct DyeParams
    {
        public readonly Vector3 ColorMinusLuma;
        public readonly Vector3 RecoveryBend;
        public readonly float LumaVal;
        public readonly float Center;
        public readonly float Gain;
        public readonly float Contrast;
        public readonly float ShadowHighWeight;
        public readonly float ShadowChromaScale;
        public readonly float InvLumaMinusLow;
        public readonly float InvHighMinusLuma;
        public readonly bool HasRecovery;

        public DyeParams(Vector3 color)
        {
            LumaVal = Vector3.Dot(color, Luma);
            ColorMinusLuma = color - new Vector3(LumaVal);
            float low = MathF.Min(color.X, MathF.Min(color.Y, color.Z));
            float high = MathF.Max(color.X, MathF.Max(color.Y, color.Z));
            float weight = ShaderMath.SmoothStep(SpreadStart, 1f, high - low);
            Contrast = 1f + ContrastGain * weight;
            float w4 = low * low;
            w4 *= w4;
            Center = MathF.Max(ToneReserve, LumaVal - ToneReserve * w4);
            Gain = MathF.Max(MinLightGain, LightGain * ShaderMath.SmoothStep(-0.06f, 0.42f, LumaVal));
            ShadowHighWeight = ShaderMath.SmoothStep(ShadowStart, 1f, high);
            ShadowChromaScale = BloubMath.Lerp(1.7f, 0.8f, weight);
            InvLumaMinusLow = 1f / MathF.Max(LumaVal - low, Epsilon);
            InvHighMinusLuma = 1f / MathF.Max(high - LumaVal, Epsilon);

            float room = Vector3.Dot(Luma, color * (Vector3.One - color));
            float recovery = weight * MathF.Min(RecoveryLimit, RecoveryBase + RecoveryGain * room);
            HasRecovery = recovery > 1e-5f;
            if (HasRecovery)
            {
                Vector3 axis = Vector3.Clamp(2f * color - new Vector3(LumaVal + 0.5f * (high + low)), new Vector3(-1f), Vector3.One);
                Vector3 bend = Vector3.Lerp(axis, axis * axis * axis, CubicWeight);
                RecoveryBend = bend * recovery;
            }
            else
            {
                RecoveryBend = Vector3.Zero;
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public Vector3 Eval(float light, float detail)
        {
            float lc = light * Contrast;
            float span = lc > 0f ? HighlightRange * (1f - Center) : Center;
            float d = Gain * lc;
            float tone = Center + d * span / MathF.Sqrt(MathF.Max(Epsilon, span * span + d * d)) + Gain * detail * Contrast;
            float mid = BloubMath.Clamp(tone, Shoulder, 1f - Shoulder);
            float td = tone - mid;
            tone = mid + td * Shoulder / MathF.Sqrt(MathF.Max(Epsilon, Shoulder * Shoulder + td * td));

            float shadow = MathF.Max(0f, LumaVal - tone) * ShadowHighWeight;
            float chroma = 1f + ShadowChromaScale * shadow;
            float limit = MathF.Min(tone * InvLumaMinusLow, (1f - tone) * InvHighMinusLuma);
            Vector3 rgb = new Vector3(tone) + ColorMinusLuma * MathF.Min(chroma, limit);
            if (HasRecovery)
            {
                rgb += RecoveryBend * rgb * (Vector3.One - rgb);
            }
            return rgb;
        }
    }

    private readonly struct CoatRowCtx
    {
        public readonly IntPtr BaseAddr;
        public readonly int RowBytes;
        public readonly int BufSize;
        public readonly PlushCoatCache CoatCache;
        public readonly PlushProfile Profile;
        public readonly PlushBrush Brush;
        public readonly DyeParams Dye;
        public readonly Vector2 Drift;
        public readonly float Pixel, LocalPixel, HalfSize, Tx, Ty, InvSx, InvSy, Cos, Sin;
        public readonly float AspectX, AspectY, TimeF, DarkPress, ShadowX, ShadowY, ShadowScale, ShadowOp;
        public readonly float LightOffX, LightOffY, NapCovCompact;
        public readonly float OptOcc, OptBody, OptSheen, OptRim, OptFiber, OneMinusCompact;
        public readonly int CoatMip, ReliefMip;
        public readonly bool HasContact;

        public CoatRowCtx(
            IntPtr baseAddr, int rowBytes, int bufSize, PlushCoatCache coatCache, PlushProfile profile, PlushBrush brush,
            in DyeParams dye, Vector2 drift, float pixel, float localPixel, float halfSize, float tx, float ty,
            float invSx, float invSy, float cos, float sin, float aspectX, float aspectY, float timeF, float darkPress,
            float shadowX, float shadowY, float shadowScale, float shadowOp, float lightOffX, float lightOffY,
            float napCovCompact, float optOcc, float optBody, float optSheen, float optRim, float optFiber,
            float oneMinusCompact, int coatMip, int reliefMip, bool hasContact)
        {
            BaseAddr = baseAddr; RowBytes = rowBytes; BufSize = bufSize; CoatCache = coatCache;
            Profile = profile; Brush = brush; Dye = dye; Drift = drift;
            Pixel = pixel; LocalPixel = localPixel; HalfSize = halfSize; Tx = tx; Ty = ty;
            InvSx = invSx; InvSy = invSy; Cos = cos; Sin = sin;
            AspectX = aspectX; AspectY = aspectY; TimeF = timeF; DarkPress = darkPress;
            ShadowX = shadowX; ShadowY = shadowY; ShadowScale = shadowScale; ShadowOp = shadowOp;
            LightOffX = lightOffX; LightOffY = lightOffY; NapCovCompact = napCovCompact;
            OptOcc = optOcc; OptBody = optBody; OptSheen = optSheen; OptRim = optRim; OptFiber = optFiber;
            OneMinusCompact = oneMinusCompact; CoatMip = coatMip; ReliefMip = reliefMip; HasContact = hasContact;
        }
    }

    private readonly struct GuardEvalCtx
    {
        public readonly float[] Roots;
        public readonly GuardSeg[] Segs;
        public readonly uint[] YBounds;
        public readonly PlushProfile Profile;
        public readonly PlushBrush Brush;
        public readonly DyeParams Dye;
        public readonly Vector2 Drift;
        public readonly int BufSize;
        public readonly float CountF, VisDenom, Compact, WidthScale, Curvature, InvPixel, HalfSize, ExtrudeMin, PxScaleW;
        public readonly float Tx, Ty, Sx, Sy, Cos, Sin, AspectX, AspectY, TimeF;
        public readonly float OptOcc, OptBody, OptSheen, OptRim, OptFiber, OneMinusCompact;
        public readonly bool HasContact;

        public GuardEvalCtx(
            float[] roots, GuardSeg[] segs, uint[] yBounds, PlushProfile profile, PlushBrush brush, in DyeParams dye,
            Vector2 drift, int bufSize, float countF, float visDenom, float compact, float widthScale, float curvature,
            float invPixel, float halfSize, float extrudeMin, float pxScaleW, float tx, float ty, float sx, float sy,
            float cos, float sin, float aspectX, float aspectY, float timeF,
            float optOcc, float optBody, float optSheen, float optRim, float optFiber, float oneMinusCompact, bool hasContact)
        {
            Roots = roots; Segs = segs; YBounds = yBounds; Profile = profile; Brush = brush; Dye = dye;
            Drift = drift; BufSize = bufSize; CountF = countF; VisDenom = visDenom; Compact = compact;
            WidthScale = widthScale; Curvature = curvature; InvPixel = invPixel; HalfSize = halfSize;
            ExtrudeMin = extrudeMin; PxScaleW = pxScaleW; Tx = tx; Ty = ty; Sx = sx; Sy = sy;
            Cos = cos; Sin = sin; AspectX = aspectX; AspectY = aspectY; TimeF = timeF;
            OptOcc = optOcc; OptBody = optBody; OptSheen = optSheen; OptRim = optRim; OptFiber = optFiber;
            OneMinusCompact = oneMinusCompact; HasContact = hasContact;
        }
    }

    private readonly struct FeltEyeCtx
    {
        public readonly IntPtr BaseAddr;
        public readonly int RowBytes, BufSize, SMinX, SMaxX, Count;
        public readonly float[] Epx, Epy;
        public readonly Vector3 Tint;
        public readonly float Pixel, HalfSize, Tx, Ty, Cos, Sin, InvSx, InvSy, Pad, Compact;
        public readonly float BMinX, BMaxX, BMinY, BMaxY, DpxDx, DpyDx, DpxDy, DpyDy;
        public readonly float Fb00, Fb01, Fb10, Fb11, ArcX, ArcY, ArcZ, ArcW;
        public readonly float PoseX, PoseY, SeedX, SeedY, UvScaleX, UvScaleY, GrainDetail, MinDim;

        public FeltEyeCtx(
            IntPtr baseAddr, int rowBytes, int bufSize, int sMinX, int sMaxX, int count, float[] epx, float[] epy,
            Vector3 tint, float pixel, float halfSize, float tx, float ty, float cos, float sin, float invSx, float invSy,
            float pad, float compact, float bMinX, float bMaxX, float bMinY, float bMaxY,
            float dpxDx, float dpyDx, float dpxDy, float dpyDy, float fb00, float fb01, float fb10, float fb11,
            float arcX, float arcY, float arcZ, float arcW, float poseX, float poseY, float seedX, float seedY,
            float uvScaleX, float uvScaleY, float grainDetail, float minDim)
        {
            BaseAddr = baseAddr; RowBytes = rowBytes; BufSize = bufSize; SMinX = sMinX; SMaxX = sMaxX;
            Count = count; Epx = epx; Epy = epy; Tint = tint; Pixel = pixel; HalfSize = halfSize;
            Tx = tx; Ty = ty; Cos = cos; Sin = sin; InvSx = invSx; InvSy = invSy; Pad = pad; Compact = compact;
            BMinX = bMinX; BMaxX = bMaxX; BMinY = bMinY; BMaxY = bMaxY;
            DpxDx = dpxDx; DpyDx = dpyDx; DpxDy = dpxDy; DpyDy = dpyDy;
            Fb00 = fb00; Fb01 = fb01; Fb10 = fb10; Fb11 = fb11;
            ArcX = arcX; ArcY = arcY; ArcZ = arcZ; ArcW = arcW;
            PoseX = poseX; PoseY = poseY; SeedX = seedX; SeedY = seedY;
            UvScaleX = uvScaleX; UvScaleY = uvScaleY; GrainDetail = grainDetail; MinDim = minDim;
        }
    }

    private readonly PlushProfile _profile = new();
    private readonly PlushBrush _brush = new();
    private Bitmap? _bitmap;
    private int _bitmapSize;
    private long _lastRenderVersion = -1;
    private GuardSeg[] _guardSegs = [];
    private uint[] _segYBounds = [];
    private int _guardSegCount;
    private readonly float[][] _eyePx = [new float[BloubConstants.MaxPathPoints], new float[BloubConstants.MaxPathPoints]];
    private readonly float[][] _eyePy = [new float[BloubConstants.MaxPathPoints], new float[BloubConstants.MaxPathPoints]];

    public void ResetBrush()
    {
        _brush.Reset();
        _lastRenderVersion = -1;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector2 WindShift(float px, float py, float time, Vector2 drift)
    {
        float r = MathF.Min(1f, px * px + py * py);
        float wx = 0.004f * ShaderMath.FastSin(time * 2.3f - 4f * py) + 0.003f * ShaderMath.FastSin(time * 1.7f - 8f * py);
        float wy = -0.004f * ShaderMath.FastCos(time * 2.1f + 9f * px);
        return new Vector2((wx + drift.X * DriftGain) * r, (wy + drift.Y * DriftGain) * r);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector4 Volume(float px, float py, Vector4 prof)
    {
        float radius = prof.Z;
        float r2 = px * px + py * py;
        float q = ShaderMath.Sat(r2 / (radius * radius));
        float d = BloubMath.Lerp(1f, radius * radius, q);
        float slopef = q * prof.Y / radius;
        float sx = px + py * slopef;
        float sy = py - px * slopef;
        float z = MathF.Sqrt((1f - q) * d * d * d + RimSoftness * r2);
        Vector3 n = Vector3.Normalize(new Vector3(CrownHeight * sx, CrownHeight * sy, z));
        return new Vector4(n.X, n.Y, n.Z, prof.W * q * (2f - q));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector3 Lit(
        Vector4 surface, float tanX, float tanY, float height, float thin, float touchZ, float touchW,
        in DyeParams dye, float cos, float sin, float aspectX, float aspectY,
        float optOcc, float optBody, float optSheen, float optRim, float optFiber, float oneMinusCompact)
    {
        float sx = surface.X * aspectX;
        float sy = surface.Y * aspectY;
        float rnx = cos * sx - sin * sy;
        float rny = sin * sx + cos * sy;
        float invLen = 1f / MathF.Sqrt(rnx * rnx + rny * rny + surface.Z * surface.Z);
        float nx = rnx * invLen;
        float ny = rny * invLen;
        float nz = surface.Z * invLen;

        float broad = ShaderMath.Sat(((nx * PlushConstants.Key.X + ny * PlushConstants.Key.Y + nz * PlushConstants.Key.Z) + Wrap) * (1f / (1f + Wrap))) - MidLight;
        float rim = ShaderMath.FastPow24(ShaderMath.Sat(1f - nz));
        float back = ShaderMath.Sat(nx * PlushConstants.Fill.X + ny * PlushConstants.Fill.Y + nz * PlushConstants.Fill.Z);
        float nh = nx * PlushConstants.HalfVector.X + ny * PlushConstants.HalfVector.Y + nz * PlushConstants.HalfVector.Z;
        float nhFactor = (nh + PlushConstants.HalfVector.Z) / (1f + nz);
        float hxW = PlushConstants.HalfVector.X - nx * nhFactor;
        float hyW = PlushConstants.HalfVector.Y - ny * nhFactor;
        float hx = cos * hxW + sin * hyW;
        float hy = -sin * hxW + cos * hyW;
        float parallel2 = 0.5f * (hx * hx + hy * hy + tanX * (hx * hx - hy * hy) + tanY * (2f * hx * hy));
        float nhSat = ShaderMath.Sat(nh);
        float glint = ShaderMath.FastPow12(ShaderMath.Sat(1f - parallel2)) * nhSat * nhSat;

        float relief = (height - MidHeight) * (1f - DentScatter * touchZ);
        float shade = optOcc * surface.W + DentShade * touchZ + CombShade * touchW;
        float scatter = BloubMath.Lerp(RimBase, 1f, back) * (rim + thin * oneMinusCompact);
        float light = broad * optBody - shade + glint * optSheen + scatter * optRim;
        return dye.Eval(light, relief * optFiber);
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private static void RenderCoatRow(int iy, in CoatRowCtx c)
    {
        const float invTwoBorder = 0.5f / PlushConstants.CoatExtent;
        byte* row = (byte*)c.BaseAddr + (long)iy * c.RowBytes;
        float screenY = (iy + 0.5f - c.HalfSize) * c.Pixel;
        float wy = screenY - c.Ty;
        float screenX = (0.5f - c.HalfSize) * c.Pixel;
        float wx0 = screenX - c.Tx;
        float px = (c.Cos * wx0 + c.Sin * wy) * c.InvSx;
        float py = (-c.Sin * wx0 + c.Cos * wy) * c.InvSy;
        float dpx = c.Cos * c.Pixel * c.InvSx;
        float dpy = -c.Sin * c.Pixel * c.InvSy;

        for (int ix = 0; ix < c.BufSize; ix++, screenX += c.Pixel, px += dpx, py += dpy)
        {
            byte* dst = row + ix * 4;
            float coatR = 0f, coatG = 0f, coatB = 0f, coatA = 0f;
            if (px * px + py * py < 2.85f)
            {
                Vector4 stamp;
                Vector2 dentGrad;
                if (c.HasContact)
                {
                    stamp = c.Brush.SampleDeformationAndGrad(screenX, screenY, out dentGrad);
                }
                else
                {
                    stamp = Vector4.Zero;
                    dentGrad = Vector2.Zero;
                }

                float bendX = c.Cos * stamp.X + c.Sin * stamp.Y;
                float bendY = -c.Sin * stamp.X + c.Cos * stamp.Y;
                var wind = WindShift(px, py, c.TimeF, c.Drift);
                float matX = px - wind.X - CombGain * bendX + px * stamp.Z * DentPress;
                float matY = py - wind.Y - CombGain * bendY + py * stamp.Z * DentPress;
                float matLenSq = matX * matX + matY * matY;

                if (matLenSq < 2.72f)
                {
                    float matLen = MathF.Sqrt(matLenSq);
                    Vector4 prof = c.Profile.Sample(ShaderMath.FastAtan2Turn(matY, matX + ShaderMath.AngleEpsilon));
                    float diskScale = BloubMath.Lerp(1f, prof.X, ShaderMath.Sat(matLen / prof.X));
                    float invDisk = 1f / diskScale;
                    float diskX = matX * invDisk;
                    float diskY = matY * invDisk;
                    float diskR = matLen * invDisk;

                    if (diskR < PlushConstants.CoatExtent)
                    {
                        float diskPixel = c.LocalPixel / prof.X;
                        float uvx = 0.5f + diskX * invTwoBorder;
                        float uvy = 0.5f + diskY * invTwoBorder;
                        Vector4 texel = c.CoatCache.SampleNearestMip(uvx, uvy, c.CoatMip);
                        float aa = diskPixel * EdgeAa;
                        float cov = 1f - ShaderMath.SmoothStep(-aa, aa, diskR - PileRadius);
                        float blend = BloubMath.Lerp(c.NapCovCompact, 1f, ShaderMath.SmoothStep(0.045f, 0.22f, diskPixel));
                        float silkA = BloubMath.Lerp(texel.W, cov, blend);

                        if (silkA > MinAlpha)
                        {
                            float invTexA = 1f / MathF.Max(texel.W, MinAlpha);
                            float silkR = texel.X * invTexA;
                            float silkG = texel.Y * invTexA;
                            float silkB = texel.Z * invTexA;

                            Vector4 loc = c.CoatCache.SampleNearestMip(uvx, uvy, c.ReliefMip);
                            Vector4 ahead = c.CoatCache.SampleNearestMip(uvx + c.LightOffX, uvy + c.LightOffY, c.ReliefMip);
                            float loft = loc.Z / MathF.Max(MinAlpha, loc.W);
                            float slope = loft * ahead.W - ahead.Z;
                            float cavity = MathF.Max(0f, loft - silkB);
                            float raised = silkB + TuftGain * (silkB - loft) - cavity * CavityShade + slope * TuftSlope;
                            float thin = 1f - loc.W;

                            Vector4 surface = Volume(matX, matY, prof);
                            float sheen = 0f;
                            if (c.HasContact)
                            {
                                surface.X += (c.Cos * dentGrad.X + c.Sin * dentGrad.Y) - CombTilt * bendX;
                                surface.Y += (-c.Sin * dentGrad.X + c.Cos * dentGrad.Y) - CombTilt * bendY;
                                float facing = MathF.Max(0f, dentGrad.X * PlushConstants.LightX + dentGrad.Y * PlushConstants.LightY);
                                float ridge = ShaderMath.SmoothStep(0.035f, 0.4f, facing);
                                sheen = PressSheen * c.DarkPress * ridge * ShaderMath.SmoothStep(0.4f, 0.61f, raised);
                                raised += PressLight * facing;
                            }

                            Vector3 rgb = Lit(
                                surface, silkR * 2f - 1f, silkG * 2f - 1f, raised, thin, stamp.Z, stamp.W,
                                in c.Dye, c.Cos, c.Sin, c.AspectX, c.AspectY,
                                c.OptOcc, c.OptBody, c.OptSheen, c.OptRim, c.OptFiber, c.OneMinusCompact);
                            if (sheen > 0f) rgb = Vector3.Lerp(rgb, Vector3.One, sheen);
                            coatR = rgb.X * silkA;
                            coatG = rgb.Y * silkA;
                            coatB = rgb.Z * silkA;
                            coatA = silkA;
                        }
                    }
                }
            }

            if (c.ShadowOp > 0f && coatA < 0.999f)
            {
                float qx = (screenX - c.ShadowX) / c.ShadowScale;
                float qy = (screenY - c.ShadowY) / c.ShadowScale;
                float qx2 = qx * qx;
                float qy2 = qy * qy;
                if (qx2 < 4f && qy2 < 0.35f)
                {
                    float contactSh = 0.188f * ShaderMath.FastExpNeg(qx2 * 5.4f + qy2 * 140f);
                    float ambientSh = 0.119f * ShaderMath.FastExpNeg(qx2 * 2.15f + qy2 * 45f);
                    float ga = (ambientSh + contactSh) * c.ShadowOp;
                    float invC = 1f - coatA;
                    coatR += ShadowTint.X * ga * invC;
                    coatG += ShadowTint.Y * ga * invC;
                    coatB += ShadowTint.Z * ga * invC;
                    coatA += ga * invC;
                }
            }

            if (coatA <= 0f) *(uint*)dst = 0u;
            else ShaderMath.WritePremulPtr(dst, coatR, coatG, coatB, coatA);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private static void EvalGuardStrand(int i, in GuardEvalCtx c)
    {
        int segBase = i * SegsPerStrand;
        float visible = ShaderMath.SmoothStep(0f, c.VisDenom, c.CountF - i);
        if (visible <= 0.002f)
        {
            for (int k = 0; k < SegsPerStrand; k++) c.YBounds[segBase + k] = 0xFFFF0000u;
            return;
        }

        int o = i * PlushConstants.Stride;
        var roots = c.Roots;
        float rootX = roots[o];
        float rootY = roots[o + 1];
        float gX = roots[o + 2];
        float gY = roots[o + 3];
        float gZ = roots[o + 4];
        float gW = roots[o + 5];
        float traitX = roots[o + 6];
        float traitY = roots[o + 7];
        float traitZ = roots[o + 8];
        float traitW = roots[o + 9];

        Vector4 prof = c.Profile.Sample(traitW);
        float rootLen = MathF.Sqrt(rootX * rootX + rootY * rootY);
        float baseScale = prof.X / BloubMath.Lerp(prof.X, 1f, rootLen);
        float baseX = rootX * baseScale;
        float baseY = rootY * baseScale;

        Vector4 surface = Volume(baseX, baseY, prof);
        float gLen = MathF.Sqrt(gX * gX + gY * gY);
        float dirX = gX + (surface.X - rootX) * (gLen * SurfaceTurn);
        float dirY = gY + (surface.Y - rootY) * (gLen * SurfaceTurn);
        float napAx = dirY;
        float napAy = -dirX;
        dirX = BloubMath.Lerp(dirX, dirX * 0.72f + napAx * (gW - 0.5f) * 1.28f, c.Compact);
        dirY = BloubMath.Lerp(dirY, dirY * 0.72f + napAy * (gW - 0.5f) * 1.28f, c.Compact);

        var baseShift = WindShift(baseX, baseY, c.TimeF, c.Drift);
        Vector4 touch = Vector4.Zero;
        float combX = 0f, combY = 0f;
        if (c.HasContact)
        {
            float worldBaseX = c.Tx + (c.Cos * (baseX + baseShift.X) * c.Sx - c.Sin * (baseY + baseShift.Y) * c.Sy);
            float worldBaseY = c.Ty + (c.Sin * (baseX + baseShift.X) * c.Sx + c.Cos * (baseY + baseShift.Y) * c.Sy);
            touch = c.Brush.SampleDeformation(worldBaseX, worldBaseY);
            combX = c.Cos * touch.X + c.Sin * touch.Y;
            combY = -c.Sin * touch.X + c.Cos * touch.Y;
        }

        float flex = 0.52f + 0.73f * traitZ;
        float beat = c.TimeF * (1.24f + traitZ) + gW * ShaderMath.TauF;
        float flX = ShaderMath.FastSin(beat - baseY * 3f) * FlutterAmp;
        float flY = -ShaderMath.FastCos(beat * 1.17f + baseX * 4f) * FlutterAmp;
        float tipFlex = MathF.Min(1.35f, flex + 0.25f);
        float tipX = (combX * (0.85f + 0.31f * gW) - dirX * (PressRetraction * touch.Z)) * tipFlex;
        float tipY = (combY * (0.85f + 0.31f * gW) - dirY * (PressRetraction * touch.Z)) * tipFlex;
        float rootOffX = baseX + RootComb * combX - surface.X * PressInset * touch.Z;
        float rootOffY = baseY + RootComb * combY - surface.Y * PressInset * touch.Z;

        Span<float> pxArr = stackalloc float[SegsPerStrand + 1];
        Span<float> pyArr = stackalloc float[SegsPerStrand + 1];
        Span<float> wArr = stackalloc float[SegsPerStrand + 1];
        Span<float> aArr = stackalloc float[SegsPerStrand + 1];
        float loft0 = 0f, loft1 = 0f, nt0x = 1f, nt0y = 0f, nt1x = 1f, nt1y = 0f;
        float baseOpacity = (0.35f + 0.48f * traitZ) * visible;

        for (int k = 0; k <= SegsPerStrand; k++)
        {
            float t = k * (1f / SegsPerStrand);
            float loft = PlushCoatCache.EvaluateStrand(t, dirX, dirY, gZ, gW, traitX, c.Curvature, out float spx, out float spy, out float tanX, out float tanY);
            float puffScale = PuffAmp * ShaderMath.FastSin(c.TimeF * 2.45f - 0.73f * t);
            float looseX = (c.Drift.X * (0.29f + 0.17f * t) + flX + surface.X * puffScale) * flex;
            float looseY = (c.Drift.Y * (0.29f + 0.17f * t) + flY + surface.Y * puffScale) * flex;
            float fx = spx + rootOffX + baseShift.X + tipX * t + looseX * t * t;
            float fy = spy + rootOffY + baseShift.Y + tipY * t + looseY * t * t;

            if (k == 0 || k == SegsPerStrand)
            {
                float ftx = tanX + tipX + looseX * 2f * t;
                float fty = tanY + tipY + looseY * 2f * t;
                float invTLen = 1f / MathF.Max(PlushCoatCache.MinLength, MathF.Sqrt(ftx * ftx + fty * fty));
                if (k == 0) { loft0 = loft; nt0x = ftx * invTLen; nt0y = fty * invTLen; }
                else { loft1 = loft; nt1x = ftx * invTLen; nt1y = fty * invTLen; }
            }

            float width = traitY * c.WidthScale * (1f - PlushCoatCache.TipTaper * t * t);
            float sp = MathF.Max(width, c.ExtrudeMin);
            float cov = width / sp;

            float wx = c.Tx + (c.Cos * fx * c.Sx - c.Sin * fy * c.Sy);
            float wy = c.Ty + (c.Sin * fx * c.Sx + c.Cos * fy * c.Sy);
            pxArr[k] = wx * c.InvPixel + c.HalfSize;
            pyArr[k] = wy * c.InvPixel + c.HalfSize;
            wArr[k] = sp * c.PxScaleW;
            aArr[k] = baseOpacity * (1f - TipAlpha * t * t) * cov;
        }

        Vector3 cRoot = Lit(
            surface, nt0x * nt0x - nt0y * nt0y, 2f * nt0x * nt0y, loft0, 0f, touch.Z, touch.W,
            in c.Dye, c.Cos, c.Sin, c.AspectX, c.AspectY,
            c.OptOcc, c.OptBody, c.OptSheen, c.OptRim, c.OptFiber, c.OneMinusCompact);
        Vector3 cTip = Lit(
            surface, nt1x * nt1x - nt1y * nt1y, 2f * nt1x * nt1y, loft1 + TipLoft, TipScatter, touch.Z, touch.W,
            in c.Dye, c.Cos, c.Sin, c.AspectX, c.AspectY,
            c.OptOcc, c.OptBody, c.OptSheen, c.OptRim, c.OptFiber, c.OneMinusCompact);

        for (int k = 0; k < SegsPerStrand; k++)
        {
            float t0 = k * (1f / SegsPerStrand);
            float t1 = (k + 1) * (1f / SegsPerStrand);
            Vector3 c0 = Vector3.Lerp(cRoot, cTip, t0);
            Vector3 c1 = Vector3.Lerp(cRoot, cTip, t1);
            float maxW = MathF.Max(wArr[k], wArr[k + 1]) * 1.1f;
            int minY = Math.Max(0, (int)MathF.Floor(MathF.Min(pyArr[k], pyArr[k + 1]) - maxW));
            int maxY = Math.Min(c.BufSize - 1, (int)MathF.Ceiling(MathF.Max(pyArr[k], pyArr[k + 1]) + maxW));
            if (minY > maxY)
            {
                c.YBounds[segBase + k] = 0xFFFF0000u;
                continue;
            }
            c.YBounds[segBase + k] = (uint)minY | ((uint)maxY << 16);
            c.Segs[segBase + k] = new GuardSeg
            {
                X0 = pxArr[k], Y0 = pyArr[k], W0 = wArr[k], R0 = c0.X, G0 = c0.Y, B0 = c0.Z, A0 = aArr[k],
                X1 = pxArr[k + 1], Y1 = pyArr[k + 1], W1 = wArr[k + 1], R1 = c1.X, G1 = c1.Y, B1 = c1.Z, A1 = aArr[k + 1],
            };
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private static void RasterizeGuardBand(int band, int bandH, int bufSize, int total, IntPtr baseAddr, int rowBytes, GuardSeg[] segs, uint[] yBounds)
    {
        int bandY0 = band * bandH;
        int bandY1 = Math.Min(bufSize - 1, bandY0 + bandH - 1);
        if (bandY0 > bandY1) return;

        for (int i = 0; i < total; i++)
        {
            uint packed = yBounds[i];
            int sMinY = (int)(packed & 0xFFFFu);
            int sMaxY = (int)(packed >> 16);
            if (((sMaxY - bandY0) | (bandY1 - sMinY) | (sMaxY - sMinY)) < 0) continue;

            ref readonly var s = ref segs[i];
            int minY = sMinY > bandY0 ? sMinY : bandY0;
            int maxY = sMaxY < bandY1 ? sMaxY : bandY1;
            float dx = s.X1 - s.X0;
            float dy = s.Y1 - s.Y0;
            float len2 = dx * dx + dy * dy;
            float maxW = MathF.Max(s.W0, s.W1) * 1.1f;
            int minX = Math.Max(0, (int)MathF.Floor(MathF.Min(s.X0, s.X1) - maxW));
            int maxX = Math.Min(bufSize - 1, (int)MathF.Ceiling(MathF.Max(s.X0, s.X1) + maxW));
            if (minX > maxX) continue;
            float invLen2 = len2 > 1e-6f ? 1f / len2 : 0f;

            for (int iy = minY; iy <= maxY; iy++)
            {
                byte* row = (byte*)baseAddr + (long)iy * rowBytes;
                float pyOff = iy + 0.5f - s.Y0;
                for (int ix = minX; ix <= maxX; ix++)
                {
                    float pxOff = ix + 0.5f - s.X0;
                    float u = (pxOff * dx + pyOff * dy) * invLen2;
                    if (u < 0f || u > 1f) continue;
                    float qx = pxOff - dx * u;
                    float qy = pyOff - dy * u;
                    float w = s.W0 + (s.W1 - s.W0) * u;
                    float dist2 = qx * qx + qy * qy;
                    float wMax = w * 1.04f;
                    if (dist2 >= wMax * wMax) continue;

                    float vEdge = w > 1e-5f ? MathF.Sqrt(dist2) / w : 2f;
                    float fade = 1f - ShaderMath.SmoothStep(0.32f, 1.04f, vEdge);
                    float a = (s.A0 + (s.A1 - s.A0) * u) * fade;
                    if (a <= 0.002f) continue;

                    float r = (s.R0 + (s.R1 - s.R0) * u) * a;
                    float g = (s.G0 + (s.G1 - s.G0) * u) * a;
                    float b = (s.B0 + (s.B1 - s.B0) * u) * a;
                    ShaderMath.BlendPremulOverPtr(row + ix * 4, r, g, b, a);
                }
            }
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float FeltHash(float px, float py)
    {
        float hx = ShaderMath.Fract(px * 0.1031f);
        float hy = ShaderMath.Fract(py * 0.1030f);
        float hz = ShaderMath.Fract(px * 0.0973f);
        float d = hx * (hy + 33.33f) + hy * (hz + 33.33f) + hz * (hx + 33.33f);
        hx += d; hy += d; hz += d;
        return ShaderMath.Fract((hx + hy) * hz);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float FeltNoise(float px, float py)
    {
        float ix = MathF.Floor(px);
        float iy = MathF.Floor(py);
        float fx = px - ix;
        float fy = py - iy;
        fx = fx * fx * (3f - 2f * fx);
        fy = fy * fy * (3f - 2f * fy);
        float a = FeltHash(ix, iy);
        float b = FeltHash(ix + 1f, iy);
        float c = FeltHash(ix, iy + 1f);
        float d = FeltHash(ix + 1f, iy + 1f);
        return BloubMath.Lerp(BloubMath.Lerp(a, b, fx), BloubMath.Lerp(c, d, fx), fy);
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private static void RenderFeltEyeRow(int iy, in FeltEyeCtx c)
    {
        byte* row = (byte*)c.BaseAddr + (long)iy * c.RowBytes;
        float wy = (iy + 0.5f - c.HalfSize) * c.Pixel - c.Ty;

        for (int ix = c.SMinX; ix <= c.SMaxX; ix++)
        {
            float wx = (ix + 0.5f - c.HalfSize) * c.Pixel - c.Tx;
            float px = (c.Cos * wx + c.Sin * wy) * c.InvSx;
            float py = (-c.Sin * wx + c.Cos * wy) * c.InvSy;
            if (px < c.BMinX || px > c.BMaxX || py < c.BMinY || py > c.BMaxY) continue;

            float edge = ShaderMath.DistanceToPath(c.Epx, c.Epy, c.Count, px, py, out float dirX, out float dirY, step: 2);
            if (edge > c.Pad) continue;

            float outX = edge < 0f ? -dirX : dirX;
            float outY = edge < 0f ? -dirY : dirY;
            float gx = outX * c.DpxDx + outY * c.DpyDx;
            float gy = outX * c.DpxDy + outY * c.DpyDy;
            float edgePixel = MathF.Max(MathF.Sqrt(gx * gx + gy * gy), 1e-6f);

            float aa = BloubMath.Lerp(EdgeSoftness, IconSoftness, ShaderMath.SmoothStep(0.008f, 0.044f, edgePixel)) * edgePixel;
            float widthPx = c.MinDim / edgePixel;
            float resolved = ShaderMath.SmoothStep(1f, 2.4f, widthPx);
            float stitch = StitchWeight * (1f - resolved);
            float coverage = 1f - ShaderMath.SmoothStep(-aa, aa, edge - stitch * edgePixel);

            float facing = (gx * PlushConstants.LightX + gy * PlushConstants.LightY) / edgePixel;
            float away = 0.5f - 0.5f * facing;
            float cWidth = BloubMath.Lerp(0.025f, 0.072f, away);
            float cDepth = BloubMath.Lerp(0.10f, 0.225f, away) * (1f + c.Compact * NapContact);
            float spread = MathF.Max(cWidth, MinContactPx * edgePixel);
            float shadow = cDepth * (1f - ShaderMath.SmoothStep(0f, spread, edge));

            float alpha = coverage + shadow * (1f - coverage);
            if (alpha <= 0.001f) continue;

            float grain = 0f;
            if (c.GrainDetail > 0f && edge < 0f)
            {
                float dqx = px - c.PoseX;
                float dqy = py - c.PoseY;
                float qx = c.Fb00 * dqx + c.Fb01 * dqy;
                float qy = c.Fb10 * dqx + c.Fb11 * dqy;
                if (c.ArcW != 0f)
                {
                    qy += c.ArcX;
                    float ang = MathF.Atan2(qx * c.ArcZ, 1f - qy * c.ArcZ);
                    float t = BloubMath.Clamp(ang / c.ArcW, -1f, 1f);
                    ShaderMath.FastSinCos(t * c.ArcW, out float ts, out float tc);
                    float cyArc = (ts / (1f + tc)) * (ts / c.ArcZ);
                    float cxArc = ts / c.ArcZ;
                    float delX = qx - cxArc;
                    float delY = qy - cyArc;
                    qx = t * c.ArcY + (delX * tc + delY * ts);
                    qy = -delX * ts + delY * tc;
                }
                float uvx = qx * c.UvScaleX + c.SeedX;
                float uvy = qy * c.UvScaleY + c.SeedY;
                float tuft = FeltNoise(uvx * TuftScale, uvy * TuftScale);
                grain = FeltNoise(uvx + tuft * 1.7f, uvy * 0.62f + tuft * 1.7f) - 0.5f;
                grain += CrossGain * (FeltNoise(uvy * 0.94f - tuft * 1.3f, uvx * 0.59f - tuft * 1.3f) - 0.5f);
                grain *= ShaderMath.SmoothStep(0f, GrainInset * aa, -edge);
            }

            float bevel = ShaderMath.SmoothStep(-FeltBevel, 0f, edge);
            float relief = (0.051f * facing - 0.044f) * bevel;
            Vector3 thread = ShaderMath.Sat(c.Tint + new Vector3(resolved * relief + c.GrainDetail * GrainGain * grain));
            ShaderMath.BlendPremulOverPtr(row + ix * 4, thread.X * coverage, thread.Y * coverage, thread.Z * coverage, alpha);
        }
    }

    public void Draw(
        DrawingContext dc,
        Rect bounds,
        Frame frame,
        AvatarColors colors,
        double cssSize,
        double clock,
        bool still,
        bool brushEnabled,
        MaterialContact? contact,
        long renderVersion,
        float renderScale = 1f)
    {
        float drawSide = MathF.Min(bounds.Width, bounds.Height);
        if (drawSide <= 0.5f) return;

        int bufSize = ShaderMath.ResolveRenderSize(bounds.Width, bounds.Height, renderScale, qualityFactor: 1.0f, desktopCap: 480, browserCap: 360);
        if (_bitmap is not null && !_bitmap.IsDisposed && _bitmapSize == bufSize && _lastRenderVersion == renderVersion && !contact.HasValue)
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

        var coatCache = PlushCoatCache.Shared;
        var tr = frame.Transform;
        float scale = MathF.Sqrt((float)(tr.ScaleX * tr.ScaleY));
        float pixel = (float)(BloubConstants.ViewExtent / bufSize);
        float pixels = ((float)BloubConstants.ViewExtent * scale) / pixel;
        float sx = (float)tr.ScaleX * BodyScale;
        float sy = (float)tr.ScaleY * BodyScale;
        float invSx = 1f / sx;
        float invSy = 1f / sy;
        float localPixel = pixel / MathF.Min(sx, sy);
        float compact = (float)BloubMath.SizeWeight(cssSize * scale, MidSize, Slope);

        float floor = _profile.Update(frame.Body.Radii, in tr);
        _brush.Sample(brushEnabled, still, clock, contact, in tr);

        float tx = (float)tr.X;
        float ty = (float)tr.Y;
        float cos = MathF.Cos((float)tr.Roll);
        float sin = MathF.Sin((float)tr.Roll);
        float sqrtScene = MathF.Sqrt(sx * sy);
        float aspectX = sqrtScene / sx;
        float aspectY = sqrtScene / sy;
        float timeF = (float)clock;
        Vector2 drift = _brush.Drift;
        bool hasContact = _brush.HasField;

        Vector3 uColor = new(colors.Body.Rf, colors.Body.Gf, colors.Body.Bf);
        var dye = new DyeParams(uColor);
        float colorPeak = MathF.Max(uColor.X, MathF.Max(uColor.Y, uColor.Z));
        float darkPress = 1f - ShaderMath.SmoothStep(0f, DarkPressLimit, colorPeak);

        float optOcc = BloubMath.Lerp(0.209f, 0.125f, compact);
        float optBody = BloubMath.Lerp(1.185f, 0.896f, compact);
        float optSheen = BloubMath.Lerp(0.073f, 0.039f, compact);
        float optRim = BloubMath.Lerp(0.44f, 0.32f, compact);
        float optFiber = BloubMath.Lerp(1.78f, 1.6f, compact);
        float oneMinusCompact = 1f - compact;

        float shadowX = tx;
        float shadowY = ty + floor * BodyScale + FloorClearance * sy;
        float shadowScale = sx;
        float shadowOp = ShadowOpacity * oneMinusCompact * ShaderMath.Sat(sy);

        float coatTexelsPerRadius = PlushCoatCache.CoatSize / (2f * PlushConstants.CoatExtent);
        int coatMip = (int)MathF.Floor(MathF.Log2(MathF.Max(1e-5f, localPixel * coatTexelsPerRadius)) + NapBias * compact);
        int reliefMip = (int)MathF.Floor(MathF.Log2(MathF.Max(localPixel, MinLoftRadius) * coatTexelsPerRadius));
        float lightOffX = (cos * PlushConstants.LightX + sin * PlushConstants.LightY) * (LightReach / (2f * PlushConstants.CoatExtent));
        float lightOffY = (-sin * PlushConstants.LightX + cos * PlushConstants.LightY) * (LightReach / (2f * PlushConstants.CoatExtent));
        float halfSize = bufSize * 0.5f;
        IntPtr baseAddr = _bitmap.Address;
        int rowBytes = _bitmap.RowBytes;

        // PASS 1: Coat + ground shadow
        var coatCtx = new CoatRowCtx(
            baseAddr, rowBytes, bufSize, coatCache, _profile, _brush, in dye, drift,
            pixel, localPixel, halfSize, tx, ty, invSx, invSy, cos, sin,
            aspectX, aspectY, timeF, darkPress, shadowX, shadowY, shadowScale, shadowOp,
            lightOffX, lightOffY, compact * NapCoverage,
            optOcc, optBody, optSheen, optRim, optFiber, oneMinusCompact, coatMip, reliefMip, hasContact);
        ShaderMath.ParallelFor(0, bufSize, iy => RenderCoatRow(iy, in coatCtx));

        // PASS 2: Parallel live guard-hair evaluation + Y-band parallel unsafe rasterization
        if (pixels > MinDetail)
        {
            float projected = ShaderMath.Sat(pixels / FullDetail);
            float density = MathF.Pow(projected, (float)BloubMath.Lerp(DensityPower, 1.0, compact));
            float countF = PlushConstants.GuardCount * density * (float)BloubMath.Ease(pixels, MinDetail, 2.0 * MinDetail);
            int count = Math.Min(PlushConstants.GuardCount, (int)MathF.Ceiling(countF));
            if (count > 0)
            {
                int totalSegs = count * SegsPerStrand;
                if (_guardSegs.Length < totalSegs)
                {
                    _guardSegs = new GuardSeg[totalSegs];
                    _segYBounds = new uint[totalSegs];
                }
                _guardSegCount = totalSegs;

                float minimum = (NapWidth * (float)BloubConstants.ViewExtent) / (GuardWidth * pixels);
                float widthScale = MathF.Pow(MathF.Pow(LiveWidth, WidthPower) + MathF.Pow(minimum, WidthPower), 1f / WidthPower);
                float curvature = BloubMath.Lerp(1.12f, 0.74f, compact);
                float invPixel = 1f / pixel;
                var evalCtx = new GuardEvalCtx(
                    coatCache.GuardRoots, _guardSegs, _segYBounds, _profile, _brush, in dye, drift,
                    bufSize, countF, MathF.Max(1f, DensityFade * countF), compact, widthScale, curvature,
                    invPixel, halfSize, localPixel * PixelPad, MathF.Min(sx, sy) * invPixel,
                    tx, ty, sx, sy, cos, sin, aspectX, aspectY, timeF,
                    optOcc, optBody, optSheen, optRim, optFiber, oneMinusCompact, hasContact);
                ShaderMath.ParallelFor(0, count, i => EvalGuardStrand(i, in evalCtx));

                int bandH = (bufSize + YBands - 1) / YBands;
                var segs = _guardSegs;
                var yBounds = _segYBounds;
                int total = _guardSegCount;
                ShaderMath.ParallelFor(0, YBands, band => RasterizeGuardBand(band, bandH, bufSize, total, baseAddr, rowBytes, segs, yBounds));
            }
        }

        // PASS 3: Parallel textured felt eyes
        if (frame.Eyes.Count > 0)
        {
            DrawFeltEyes(baseAddr, rowBytes, bufSize, frame, colors.Eyes, pixel, compact);
        }

        _bitmap.Invalidate();
        float x0 = bounds.X + (bounds.Width - drawSide) * 0.5f;
        float y0 = bounds.Y + (bounds.Height - drawSide) * 0.5f;
        dc.DrawImage(_bitmap, new Rect(x0, y0, drawSide, drawSide), ImageSampling.Linear, 1f);
    }

    private void DrawFeltEyes(IntPtr baseAddr, int rowBytes, int bufSize, Frame frame, Rgb eyeRgb, float pixel, float compact)
    {
        var tr = frame.Transform;
        float sx = (float)tr.ScaleX;
        float sy = (float)tr.ScaleY;
        float invSx = 1f / sx;
        float invSy = 1f / sy;
        float tx = (float)tr.X;
        float ty = (float)tr.Y;
        float cos = MathF.Cos((float)tr.Roll);
        float sin = MathF.Sin((float)tr.Roll);
        float halfSize = bufSize * 0.5f;
        float pad = MathF.Max(EyePadding, (2f * pixel) / MathF.Min(sx, sy));

        float dpxDx = cos * pixel * invSx;
        float dpyDx = -sin * pixel * invSy;
        float dpxDy = sin * pixel * invSx;
        float dpyDy = cos * pixel * invSy;
        Vector3 tint = new(eyeRgb.Rf, eyeRgb.Gf, eyeRgb.Bf);

        int eyeCount = Math.Min(frame.Eyes.Count, 2);
        for (int e = 0; e < eyeCount; e++)
        {
            var eye = frame.Eyes[e];
            var pts = eye.Points;
            int n = Math.Min(pts.Count, BloubConstants.MaxPathPoints);
            if (n < 3) continue;

            var epx = _eyePx[e];
            var epy = _eyePy[e];
            float bMinX = float.PositiveInfinity, bMaxX = float.NegativeInfinity;
            float bMinY = float.PositiveInfinity, bMaxY = float.NegativeInfinity;
            for (int i = 0; i < n; i++)
            {
                float x = (float)pts[i].X;
                float y = (float)pts[i].Y;
                epx[i] = x;
                epy[i] = y;
                if (x < bMinX) bMinX = x;
                if (x > bMaxX) bMaxX = x;
                if (y < bMinY) bMinY = y;
                if (y > bMaxY) bMaxY = y;
            }
            bMinX -= pad; bMaxX += pad; bMinY -= pad; bMaxY += pad;

            int sMinX = bufSize, sMaxX = -1, sMinY = bufSize, sMaxY = -1;
            Span<(float X, float Y)> corners = [(bMinX, bMinY), (bMaxX, bMinY), (bMaxX, bMaxY), (bMinX, bMaxY)];
            for (int c = 0; c < 4; c++)
            {
                float wx = tx + (cos * corners[c].X * sx - sin * corners[c].Y * sy);
                float wy = ty + (sin * corners[c].X * sx + cos * corners[c].Y * sy);
                int ix = (int)MathF.Floor(wx / pixel + halfSize);
                int iy = (int)MathF.Floor(wy / pixel + halfSize);
                if (ix < sMinX) sMinX = ix;
                if (ix > sMaxX) sMaxX = ix;
                if (iy < sMinY) sMinY = iy;
                if (iy > sMaxY) sMaxY = iy;
            }
            sMinX = Math.Clamp(sMinX - 1, 0, bufSize - 1);
            sMaxX = Math.Clamp(sMaxX + 1, 0, bufSize - 1);
            sMinY = Math.Clamp(sMinY - 1, 0, bufSize - 1);
            sMaxY = Math.Clamp(sMaxY + 1, 0, bufSize - 1);

            var m = eye.Matrix;
            double det = m.A * m.D - m.B * m.C;
            double inv = Math.Abs(det) > double.Epsilon ? 1.0 / det : 0.0;
            float fb00 = (float)(m.D * inv);
            float fb10 = (float)(-m.B * inv);
            float fb01 = (float)(-m.C * inv);
            float fb11 = (float)(m.A * inv);

            var top = pts[0];
            var bot = pts[n / 2];
            double rise = ((top.X + bot.X - 2.0 * eye.X) * m.B - (top.Y + bot.Y - 2.0 * eye.Y) * m.A) * inv;
            double half = (eye.Width - eye.Height) * 0.5;
            bool curved = half > 0.0 && Math.Abs(rise) > MinRise;
            float arcX = (float)(rise * 0.5);
            float arcY = (float)half;
            float arcZ = curved ? (float)((2.0 * rise) / (half * half + rise * rise)) : 0f;
            float arcW = curved ? (float)(2.0 * Math.Atan(rise / half)) : 0f;
            float poseZ = (float)eye.Width;
            float poseW = (float)eye.Height;
            float uvScaleX = 0.28f * GrainScale / poseZ;
            float uvScaleY = 0.32f * GrainScale / poseW;
            float duvX = MathF.Sqrt((fb00 * dpxDx + fb01 * dpyDx) * (fb00 * dpxDx + fb01 * dpyDx) * uvScaleX * uvScaleX
                                  + (fb10 * dpxDx + fb11 * dpyDx) * (fb10 * dpxDx + fb11 * dpyDx) * uvScaleY * uvScaleY);
            float duvY = MathF.Sqrt((fb00 * dpxDy + fb01 * dpyDy) * (fb00 * dpxDy + fb01 * dpyDy) * uvScaleX * uvScaleX
                                  + (fb10 * dpxDy + fb11 * dpyDy) * (fb10 * dpxDy + fb11 * dpyDy) * uvScaleY * uvScaleY);
            float grainDetail = 1f - ShaderMath.SmoothStep(0.77f, 1.78f, MathF.Max(duvX, duvY));

            var eyeCtx = new FeltEyeCtx(
                baseAddr, rowBytes, bufSize, sMinX, sMaxX, n, epx, epy, tint,
                pixel, halfSize, tx, ty, cos, sin, invSx, invSy, pad, compact,
                bMinX, bMaxX, bMinY, bMaxY, dpxDx, dpyDx, dpxDy, dpyDy,
                fb00, fb01, fb10, fb11, arcX, arcY, arcZ, arcW,
                (float)eye.X, (float)eye.Y, e == 0 ? 13.71f : 79.17f, e == 0 ? 37.83f : 11.59f,
                uvScaleX, uvScaleY, grainDetail, MathF.Min(poseZ, poseW));
            ShaderMath.ParallelFor(sMinY, sMaxY + 1, iy => RenderFeltEyeRow(iy, in eyeCtx));
        }
    }

    public void Dispose()
    {
        _bitmap?.Dispose();
        _bitmap = null;
    }
}
