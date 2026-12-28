using System;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace AwA.Bloub.Rendering;

internal static class PlushConstants
{
    public const int FieldResolution = 52;
    public const float CoatExtent = 1.34f;
    public const float FieldExtent = 1.6f;
    public const float CombRange = 0.23f;
    public const float DentRange = 1.36f;
    public const float ByteMax = 255f;
    public const float FieldZero = 128f;
    public const float FieldSpan = 127f;

    public const int Stride = 10;
    public const int UnderfurCount = 9664;
    public const int PileCount = 20536;
    public const int GuardCount = 10800;

    public const float LightX = -0.55919f;
    public const float LightY = -0.82904f;
    public static readonly Vector2 Light2 = new(LightX, LightY);
    public static readonly Vector3 Key = Vector3.Normalize(new Vector3(LightX, LightY, 1.12f));
    public static readonly Vector3 HalfVector = Vector3.Normalize(Key + new Vector3(0f, 0f, 1f));
    public static readonly Vector3 Fill = Vector3.Normalize(new Vector3(-LightX, -LightY, -0.16f));
}

internal sealed class PlushProfile
{
    private const int N = BloubConstants.RadialSamples;
    private const int Mask = N - 1;
    private const double Step = BloubConstants.Tau / N;
    private const int Span = 10;
    private const int Window = 2 * Span + 1;
    private const double HalfOcclusionCurvature = 4.0;

    private static readonly float[] s_x = BuildTrig(true);
    private static readonly float[] s_y = BuildTrig(false);

    private readonly float[] _samples = new float[N * 4];
    private readonly double[] _surface = new double[N];
    private readonly double[] _scratch = new double[N];
    private double[]? _previous;

    private static float[] BuildTrig(bool isCos)
    {
        var arr = new float[N];
        for (int i = 0; i < N; i++)
        {
            double a = i * Step;
            arr[i] = (float)(isCos ? Math.Cos(a) : Math.Sin(a));
        }
        return arr;
    }

    private static void Smooth(double[] input, double[] output)
    {
        double sum = 0.0;
        for (int i = -Span; i <= Span; i++)
        {
            sum += input[(i + N) & Mask];
        }
        for (int i = 0; i < N; i++)
        {
            output[i] = sum / Window;
            sum += input[(i + Span + 1) & Mask] - input[(i - Span + N) & Mask];
        }
    }

    public float Update(double[] radii, in Transform transform)
    {
        if (!ReferenceEquals(_previous, radii))
        {
            Smooth(radii, _surface);
            Smooth(_surface, _scratch);
            Smooth(_scratch, _surface);

            for (int i = 0; i < N; i++)
            {
                double r = _surface[i];
                double left = _surface[(i - 1 + N) & Mask];
                double right = _surface[(i + 1) & Mask];
                double slope = (right - left) / (2.0 * Step);
                double second = (right + left - 2.0 * r) / (Step * Step);
                double speed2 = r * r + slope * slope;
                double hollow = Math.Max(0.0, r * second - speed2 - slope * slope);
                int k = i * 4;
                _samples[k] = (float)radii[i];
                _samples[k + 1] = (float)slope;
                _samples[k + 2] = (float)r;
                _samples[k + 3] = hollow > 0.0
                    ? (float)(hollow / (hollow + HalfOcclusionCurvature * speed2 * Math.Sqrt(speed2)))
                    : 0f;
            }
            _previous = radii;
        }

        float dx = (float)(Math.Sin(transform.Roll) * transform.ScaleX);
        float dy = (float)(Math.Cos(transform.Roll) * transform.ScaleY);
        float floor = 0f;
        for (int i = 0; i < N; i++)
        {
            float proj = (float)radii[i] * (s_x[i] * dx + s_y[i] * dy);
            if (proj > floor) floor = proj;
        }
        return floor;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Vector4 Sample(float turn)
    {
        float index = ShaderMath.Fract(turn) * N;
        int i = (int)index;
        float f = index - i;
        int ia = (i & Mask) * 4;
        int ib = ((i + 1) & Mask) * 4;
        var s = _samples;
        float r0 = s[ia] + (s[ib] - s[ia]) * f;
        float r1 = s[ia + 1] + (s[ib + 1] - s[ia + 1]) * f;
        float r2 = s[ia + 2] + (s[ib + 2] - s[ia + 2]) * f;
        float r3 = s[ia + 3] + (s[ib + 3] - s[ia + 3]) * f;
        if (r0 < 1e-5f) r0 = 1e-5f;
        if (r2 < 1e-5f) r2 = 1e-5f;
        return new Vector4(r0, r1, r2, r3);
    }
}

/// <summary>
/// Extreme-performance float32 damped spring coat brush with precomputed dent gradient field
/// (eliminating 4 extra texture lookups per pixel during brushing!).
/// </summary>
internal sealed class PlushBrush
{
    private const float CombStiffness = 156f;
    private const float CombDamping = 17.5f;
    private const float PressStiffness = 545f;
    private const float PressDamping = 26f;
    private const double LagStiffness = 205.0;
    private const double LagDamping = 14.0;

    private const float MaxTravel = 0.21f;
    private const float MaxSpeed = 2.9f;
    private const double MinStroke = 1e-7;
    private const double MaxStroke = 1.15;
    private const double FieldTtl = 1.2;
    private const float StrokeStep = 0.055f;
    private const double ReleaseRate = 7.0;
    private const float StrokeEpsilon = 0.001f;
    private const float FullSpeed = 4.4f;
    private const float StrokeAcceleration = 49f;
    private const float StrokeAttenuation = 1.88f;
    private const float StrokeRadiusSquared = 0.27f;
    private const float StrokeFalloff = 23f;
    private const float PressFalloff = 10.8f;
    private const float SweepGain = 1.25f;
    private const float DentGain = 0.9f;
    private const float SpreadGain = 6.4f;
    private const float OpacityGain = 5.6f;
    private const float PressSpread = 0.63f;
    private const double RollLever = 0.8;
    private const double DriftLimit = 0.38;
    private const double DriftEpsilon = 0.0001;
    private const double InitialStep = 1.0 / 60.0;
    private const double MaxStep = 2.0;
    private const float DentSlope = 1.11f;

    private const int Res = PlushConstants.FieldResolution;
    private const int Count = Res * Res;
    private const int NodeStride = 6;
    private const float Cell = (2f * PlushConstants.FieldExtent) / Res;
    private const float InvTwoExtent = 1f / (2f * PlushConstants.FieldExtent);

    private float[]? _state;
    private Vector4[]? _field;      // Pre-unpacked (combX, combY, dentZ, combOpacity)
    private Vector2[]? _dentGrad;   // Precomputed (dz/dx, dz/dy) * DentSlope per cell
    private MaterialContact? _previous;
    private double? _clock;
    private double _touched = double.NegativeInfinity;
    private double _pressed = double.NegativeInfinity;
    private double _goalX;
    private double _goalY;
    private double _vx;
    private double _vy;
    private Vector2 _drift;

    public bool HasField => _field is not null;
    public Vector2 Drift => _drift;

    public void Reset()
    {
        _state = null;
        _field = null;
        _dentGrad = null;
        _previous = null;
        _clock = null;
        _touched = double.NegativeInfinity;
        _pressed = double.NegativeInfinity;
        _goalX = 0;
        _goalY = 0;
        _vx = 0;
        _vy = 0;
        _drift = Vector2.Zero;
    }

    private static (float Xx, float Xv, float Vx, float Vv) SpringF(float stiffness, float damping, float dt)
    {
        float decay = damping * 0.5f;
        float freq = MathF.Sqrt(stiffness - decay * decay);
        float env = MathF.Exp(-decay * dt);
        (float sVal, float cVal) = MathF.SinCos(freq * dt);
        float c = env * cVal;
        float s = (env * sVal) / freq;
        return (c + decay * s, s, -stiffness * s, c - decay * s);
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void Advance(float dt, float x, float y, float dx, float dy, float force)
    {
        var comb = SpringF(CombStiffness, CombDamping, dt);
        var dent = SpringF(PressStiffness, PressDamping, dt);
        float distance = dx * dx + dy * dy;
        float length = MathF.Sqrt(distance);
        float speed = MathF.Min(1f, length / (StrokeEpsilon + dt * FullSpeed));
        float direction = (SweepGain * speed) / MathF.Sqrt(StrokeEpsilon * StrokeEpsilon + distance);
        float strength = (StrokeAcceleration * dt) / (1f + StrokeAttenuation * length);
        float invDist = distance > 0f ? 1f / distance : 0f;

        var state = _state!;
        var field = _field!;

        for (int iy = 0; iy < Res; iy++)
        {
            float py = (iy + 0.5f) * Cell - PlushConstants.FieldExtent - y;
            float py2 = py * py;
            int rowBase = iy * Res;
            for (int ix = 0; ix < Res; ix++)
            {
                int i = rowBase + ix;
                float px = (ix + 0.5f) * Cell - PlushConstants.FieldExtent - x;
                int j = i * NodeStride;
                float vx = state[j + 3];
                float vy = state[j + 4];
                float vz = state[j + 5];

                if (distance > 0f)
                {
                    float t = ShaderMath.Sat(-(px * dx + py * dy) * invDist);
                    float rx = px + t * dx;
                    float ry = py + t * dy;
                    float r2 = rx * rx + ry * ry;
                    if (r2 < StrokeRadiusSquared)
                    {
                        float influence = ShaderMath.FastExpNeg(r2 * StrokeFalloff) * strength;
                        vx += (dx * direction + rx * speed * SpreadGain) * influence;
                        vy += (dy * direction + ry * speed * SpreadGain) * influence;
                        vz += DentGain * influence * speed;
                    }
                }

                float depth = force > 0f ? force * ShaderMath.FastExpNeg((px * px + py2) * PressFalloff) : 0f;
                float tx = PressSpread * px * depth;
                float ty = PressSpread * py * depth;
                float a = state[j] - tx;
                float b = state[j + 1] - ty;
                float z = state[j + 2] - depth;
                float nextX = BloubMath.Clamp(tx + a * comb.Xx + vx * comb.Xv, -MaxTravel, MaxTravel);
                float nextY = BloubMath.Clamp(ty + b * comb.Xx + vy * comb.Xv, -MaxTravel, MaxTravel);
                float nextZ = depth + z * dent.Xx + vz * dent.Xv;
                state[j] = nextX;
                state[j + 1] = nextY;
                state[j + 2] = nextZ;
                state[j + 3] = BloubMath.Clamp(a * comb.Vx + vx * comb.Vv, -MaxSpeed, MaxSpeed);
                state[j + 4] = BloubMath.Clamp(b * comb.Vx + vy * comb.Vv, -MaxSpeed, MaxSpeed);
                state[j + 5] = z * dent.Vx + vz * dent.Vv;

                field[i] = new Vector4(
                    nextX,
                    nextY,
                    nextZ,
                    ShaderMath.Sat(MathF.Sqrt(nextX * nextX + nextY * nextY) * OpacityGain));
            }
        }

        // Precompute dent gradient (centered difference across 2 cells ≈ 0.123 radii ≈ 2*DENT_STEP)
        var grad = _dentGrad!;
        for (int iy = 0; iy < Res; iy++)
        {
            int ym = Math.Max(0, iy - 1) * Res;
            int yp = Math.Min(Res - 1, iy + 1) * Res;
            int yc = iy * Res;
            for (int ix = 0; ix < Res; ix++)
            {
                int xm = Math.Max(0, ix - 1);
                int xp = Math.Min(Res - 1, ix + 1);
                float dzx = (field[yc + xp].Z - field[yc + xm].Z) * DentSlope;
                float dzy = (field[yp + ix].Z - field[ym + ix].Z) * DentSlope;
                grad[yc + ix] = new Vector2(dzx, dzy);
            }
        }
    }

    private Vector2 UpdateLag(in Transform scene, double dt)
    {
        double x = scene.X + scene.Roll * RollLever;
        double y = scene.Y;
        double a = _drift.X + (_goalX - x);
        double b = _drift.Y + (_goalY - y);
        _goalX = x;
        _goalY = y;
        if (dt == 0.0 || (a == 0.0 && b == 0.0 && _vx == 0.0 && _vy == 0.0))
        {
            return Vector2.Zero;
        }

        double decay = LagDamping * 0.5;
        double freq = Math.Sqrt(LagStiffness - decay * decay);
        double env = Math.Exp(-decay * dt);
        double c = env * Math.Cos(freq * dt);
        double s = (env * Math.Sin(freq * dt)) / freq;
        double xx = c + decay * s;
        double xv = s;
        double vx = -LagStiffness * s;
        double vv = c - decay * s;

        double dx = BloubMath.Clamp(a * xx + _vx * xv, -DriftLimit, DriftLimit);
        double dy = BloubMath.Clamp(b * xx + _vy * xv, -DriftLimit, DriftLimit);
        _vx = a * vx + _vx * vv;
        _vy = b * vx + _vy * vv;
        if (Math.Abs(dx) + Math.Abs(dy) + (Math.Abs(_vx) + Math.Abs(_vy)) / LagDamping < DriftEpsilon)
        {
            _vx = 0.0;
            _vy = 0.0;
            return Vector2.Zero;
        }
        return new Vector2((float)dx, (float)dy);
    }

    public void Sample(bool enabled, bool still, double clock, MaterialContact? contact, in Transform scene)
    {
        if (!enabled)
        {
            Reset();
            return;
        }
        if (still)
        {
            _previous = null;
            return;
        }
        if (_clock == clock) return;

        double dt = _clock.HasValue ? Math.Min(clock - _clock.Value, MaxStep) : InitialStep;
        _drift = UpdateLag(in scene, _clock.HasValue ? dt : 0.0);
        _clock = clock;

        double x = contact?.X ?? 0.0;
        double y = contact?.Y ?? 0.0;
        double dx = contact.HasValue && _previous.HasValue ? x - _previous.Value.X : 0.0;
        double dy = contact.HasValue && _previous.HasValue ? y - _previous.Value.Y : 0.0;
        double dist2 = dx * dx + dy * dy;
        bool sweep = dist2 > MinStroke && dist2 < MaxStroke;

        if (contact is { Pressed: true })
        {
            _pressed = clock;
        }
        _previous = contact;
        double force = contact.HasValue ? Math.Max(0.0, 1.0 - (clock - _pressed) * ReleaseRate) : 0.0;

        if (clock - _touched >= FieldTtl)
        {
            _state = null;
            _field = null;
            _dentGrad = null;
        }

        if (force > 0.0 || sweep)
        {
            _touched = clock;
            _state ??= new float[Count * NodeStride];
            _field ??= new Vector4[Count];
            _dentGrad ??= new Vector2[Count];
        }

        if (_state is not null && _field is not null)
        {
            Advance(
                sweep ? MathF.Min((float)dt, StrokeStep) : (float)dt,
                (float)x, (float)y,
                sweep ? (float)dx : 0f, sweep ? (float)dy : 0f,
                (float)force);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Vector4 SampleDeformation(float x, float y)
    {
        var field = _field;
        if (field is null) return Vector4.Zero;

        float fx = BloubMath.Clamp((x * InvTwoExtent + 0.5f) * Res - 0.5f, 0f, Res - 1f);
        float fy = BloubMath.Clamp((y * InvTwoExtent + 0.5f) * Res - 0.5f, 0f, Res - 1f);
        int x0 = (int)fx;
        int y0 = (int)fy;
        int x1 = x0 + 1 < Res ? x0 + 1 : x0;
        int y1 = y0 + 1 < Res ? y0 + 1 : y0;
        float tx = fx - x0;
        float ty = fy - y0;
        int r0 = y0 * Res;
        int r1 = y1 * Res;
        Vector4 top = field[r0 + x0] + (field[r0 + x1] - field[r0 + x0]) * tx;
        Vector4 bot = field[r1 + x0] + (field[r1 + x1] - field[r1 + x0]) * tx;
        return top + (bot - top) * ty;
    }

    /// <summary>Single lookup returning both deformation AND precomputed dent gradient (replaces 5 field lookups with 1!).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Vector4 SampleDeformationAndGrad(float x, float y, out Vector2 dentGrad)
    {
        var field = _field;
        var grad = _dentGrad;
        if (field is null || grad is null)
        {
            dentGrad = Vector2.Zero;
            return Vector4.Zero;
        }

        float fx = BloubMath.Clamp((x * InvTwoExtent + 0.5f) * Res - 0.5f, 0f, Res - 1f);
        float fy = BloubMath.Clamp((y * InvTwoExtent + 0.5f) * Res - 0.5f, 0f, Res - 1f);
        int x0 = (int)fx;
        int y0 = (int)fy;
        int x1 = x0 + 1 < Res ? x0 + 1 : x0;
        int y1 = y0 + 1 < Res ? y0 + 1 : y0;
        float tx = fx - x0;
        float ty = fy - y0;
        int r0 = y0 * Res;
        int r1 = y1 * Res;
        Vector4 top = field[r0 + x0] + (field[r0 + x1] - field[r0 + x0]) * tx;
        Vector4 bot = field[r1 + x0] + (field[r1 + x1] - field[r1 + x0]) * tx;
        Vector2 gTop = grad[r0 + x0] + (grad[r0 + x1] - grad[r0 + x0]) * tx;
        Vector2 gBot = grad[r1 + x0] + (grad[r1 + x1] - grad[r1 + x0]) * tx;
        dentGrad = gTop + (gBot - gTop) * ty;
        return top + (bot - top) * ty;
    }
}
