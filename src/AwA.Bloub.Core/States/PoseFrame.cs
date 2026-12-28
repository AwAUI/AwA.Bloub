using System;

namespace AwA.Bloub;

internal enum ClosureMode
{
    Blink = 0,
    Wink = 1,
    Reach = 2,
    Grin = 3,
    Peek = 4,
}

internal sealed class Pose : Face
{
    public Stance Stance { get; }

    public Pose(HeadGaze gaze, double gap, EyeShape leftEye, EyeShape rightEye, Stance stance)
        : base(gaze, gap, leftEye, rightEye)
    {
        Stance = stance;
    }
}

internal readonly struct AppearanceInput
{
    public HeadGaze Gaze { get; init; }
    public double Gap { get; init; }
    public EyeShape LeftEye { get; init; }
    public EyeShape RightEye { get; init; }
    public Stance? Stance { get; init; }
    public Func<double>? FootOffset { get; init; }
    public int? Direction { get; init; }
    public double Input { get; init; }
    public double IdleOffset { get; init; }
    public Func<double, bool>? SuppressBlink { get; init; }
    public Face Character { get; init; }
    public double? Level { get; init; }
    public Look Look { get; init; }
}

internal readonly struct MovementInput
{
    public double X { get; init; }
    public double Y { get; init; }
    public double Turn { get; init; }
    public double Squash { get; init; }
    public double Scale { get; init; }
    public double? Ground { get; init; }
    public bool Plant { get; init; }

    public MovementInput()
    {
        Scale = 1.0;
    }
}

internal sealed class PoseFrame
{
    internal const double BlinkClose = 0.36;
    internal const double BlinkHold = 0.09;
    internal const double BlinkOpen = 1.0 - BlinkClose;

    private const double TakeoverPeak = 0.23;
    private const double TakeoverRelease = 0.64;

    private const double LiftSmileBend = 0.08;
    private const double LiftSmileWidth = 0.06;
    private const double LiftRound = 0.14;
    private const double LiftHeight = 0.22;
    private const double LiftGap = 0.035;

    private const double BlinkMinWidth = 0.283;
    private const double BlinkHeight = 0.092;
    private const double BlinkWidthScale = 0.98;
    private const double BlinkTiltScale = 0.22;
    private const double SmileBlinkScale = 0.94;
    private const double SmileBlinkBend = 0.89;

    private static readonly EyeShape s_drowsyLid = FaceGeometry.Eye(0.417, 0.108, 0, -0.08, 0.019);
    private static readonly (EyeShape Left, EyeShape Right) s_winkLids = FaceGeometry.EyePair(0.404, 0.1, 8, 0.071, 0.044);
    private static readonly (EyeShape Left, EyeShape Right) s_narrowWinkLids = FaceGeometry.EyePair(0.29, 0.086, 5, 0.012, 0.052);
    private const double SleepGap = 0.582;
    private static readonly (EyeShape Left, EyeShape Right) s_sleepEyes = FaceGeometry.EyePair(0.433, 0.106, 0, -0.097, 0.018);

    private static readonly EyeShape s_reachLid = FaceGeometry.Eye(0.405, 0.105, 0, -0.028, 0.021);
    private static readonly EyeShape s_grinLid = FaceGeometry.Eye(0.411, 0.11, 0, 0.083, 0.007);
    private static readonly EyeShape s_peekLid = FaceGeometry.Eye(0.336, 0.096, 0, -0.026, 0.04);

    private readonly AppearanceInput _appearance;
    private readonly PerformanceProfile _profile;
    private readonly double _progress;
    private readonly double _duration;
    private readonly double _elapsed;
    private readonly double _takeover;
    private readonly Stance _baseStance;
    private readonly double _strength;
    private readonly double _displacement;
    private readonly double _keep;

    public HeadGaze Gaze { get; set; }
    public double Gap { get; set; }
    public EyeShape LeftEye { get; set; }
    public EyeShape RightEye { get; set; }
    public Stance Stance { get; set; }

    public Look Look => _appearance.Look;
    public BloubExpressionId Expression => _profile.Expression;
    public double? Level => _appearance.Level;
    public double Input => _appearance.Input;
    public double IdleOffset => _appearance.IdleOffset;
    public double Gain => _profile.Gain;
    public double Duration => _duration;

    public int Direction
        => _appearance.Direction ?? throw new InvalidOperationException("Only actions have a direction.");

    public PoseFrame(in AppearanceInput appearance, in PerformanceProfile profile, double progress, double duration, double elapsed, double takeover)
    {
        _appearance = appearance;
        _profile = profile;
        _progress = progress;
        _duration = duration;
        _elapsed = elapsed;
        _takeover = takeover;

        Gaze = appearance.Gaze;
        Gap = appearance.Gap;
        LeftEye = appearance.LeftEye;
        RightEye = appearance.RightEye;

        _baseStance = appearance.Stance ?? Stance.Neutral;
        Stance = _baseStance;
        _strength = appearance.Stance.HasValue ? Bump(0.0, TakeoverPeak, TakeoverRelease, 1.0) : 1.0;
        _displacement = takeover * _strength;
        _keep = 1.0 - _displacement;
    }

    public double Bump(double start, double peak, double release, double end)
        => BloubMath.Pulse(_progress, start, peak, release, end);

    public double Wave(double phase = 0.0, double cycles = 1.0)
        => (1.0 - Math.Cos(BloubConstants.Tau * (cycles * _progress + phase))) * 0.5;

    public void Move(in MovementInput m, double? groundWeightOverride = null)
    {
        double groundWeight = groundWeightOverride ?? (_appearance.Stance.HasValue ? _takeover : 1.0);
        if (m.Plant && _progress == 0.0) return;

        double offset = m.Plant ? (_appearance.FootOffset?.Invoke() ?? 0.0) : _baseStance.Y * _keep;
        double groundTarget = m.Ground ?? _baseStance.Ground;
        Stance = new Stance(
            X: m.X * Gain + _baseStance.X * _keep,
            Y: m.Y * Gain + offset,
            Turn: m.Turn * Gain + _baseStance.Turn * _keep,
            Squash: m.Squash * Gain + _baseStance.Squash * _keep,
            Scale: BloubMath.Lerp(1.0, m.Scale, Gain) * BloubMath.Lerp(_baseStance.Scale, 1.0, _displacement),
            Ground: m.Plant ? 1.0 : BloubMath.Lerp(_baseStance.Ground, groundTarget, groundWeight * _strength));
    }

    public void Aim(double yaw, double pitch, double weight = 1.0, double? roll = null)
    {
        double targetRoll = roll ?? Gaze.Roll;
        Gaze = new HeadGaze(
            BloubMath.Lerp(Gaze.Yaw, yaw, weight),
            BloubMath.Lerp(Gaze.Pitch, pitch, weight),
            BloubMath.Lerp(Gaze.Roll, targetRoll, weight));
    }

    public void ChangeEyes(Func<EyeShape, int, EyeShape> change)
    {
        LeftEye = change(LeftEye, 0);
        RightEye = change(RightEye, 1);
    }

    public void LiftEyes(double amount, double widen = 0.0)
    {
        ChangeEyes((shape, _) =>
        {
            if (Expression == BloubExpressionId.Smile)
            {
                return shape with
                {
                    Bend = shape.Bend * (1.0 + LiftSmileBend * amount),
                    Width = shape.Width * (1.0 + LiftSmileWidth * amount),
                };
            }
            bool round = Expression == BloubExpressionId.Surprise;
            return shape with
            {
                Width = shape.Width * (1.0 + (round ? LiftRound : widen) * amount),
                Height = shape.Height * (1.0 + (round ? LiftRound : LiftHeight) * amount),
            };
        });
        Gap += LiftGap * amount;
    }

    private EyeShape ClosedEye(in EyeShape shape, int index, ClosureMode mode)
    {
        if (mode == ClosureMode.Wink)
        {
            if (Expression is BloubExpressionId.Smile or BloubExpressionId.Drowsy or BloubExpressionId.Unsure)
            {
                var lid = index == 0 ? s_narrowWinkLids.Left : s_narrowWinkLids.Right;
                return lid with { Dy = shape.Dy + lid.Dy };
            }
            return index == 0 ? s_winkLids.Left : s_winkLids.Right;
        }
        if (mode == ClosureMode.Reach) return s_reachLid;
        if (mode == ClosureMode.Grin) return s_grinLid;
        if (mode == ClosureMode.Peek) return s_peekLid;

        if (_profile.Blink is not null)
        {
            var target = _profile.Blink(shape, index == 0 ? EyeSide.Left : EyeSide.Right);
            if (!BloubExpressions.ValidEye(in target))
            {
                throw new ArgumentOutOfRangeException(nameof(target), "Invalid blink target.");
            }
            return target;
        }
        if (Expression == BloubExpressionId.Smile)
        {
            return shape with
            {
                Width = shape.Width * SmileBlinkScale,
                Height = shape.Height * SmileBlinkScale,
                Bend = shape.Bend * SmileBlinkBend,
            };
        }
        if (Expression == BloubExpressionId.Drowsy)
        {
            return s_drowsyLid with { Dy = shape.Dy + s_drowsyLid.Dy };
        }
        return FaceGeometry.Eye(
            Math.Max(BlinkMinWidth, shape.Width * BlinkWidthScale),
            BlinkHeight,
            shape.Tilt * BlinkTiltScale,
            0.0,
            shape.Dy);
    }

    public void Shut(double amount, int which = -1, ClosureMode mode = ClosureMode.Blink)
    {
        if (amount <= 0.0) return;
        ChangeEyes((shape, idx) =>
            which == -1 || idx == which
                ? FaceGeometry.BlendEyes(shape, ClosedEye(shape, idx, mode), amount)
                : shape);
    }

    public double Blink(double peak, double blinkDuration, double? periodOverride = null)
    {
        double period = periodOverride ?? _duration;
        double clock = _elapsed % period;
        double start = peak - BlinkClose * blinkDuration;
        if (_appearance.SuppressBlink is not null && _appearance.SuppressBlink(start - clock))
        {
            return 0.0;
        }
        return BloubMath.Pulse(clock, start, peak, peak + BlinkHold * blinkDuration, peak + BlinkOpen * blinkDuration) * Look.Blink;
    }

    public void ScheduleBlink(double at, double blinkDuration)
    {
        BloubMath.CheckNumber(blinkDuration, nameof(blinkDuration), double.Epsilon, _duration);
        BloubMath.CheckNumber(at, nameof(at), blinkDuration * BlinkClose, _duration - blinkDuration * BlinkOpen);
        Shut(Blink(at, blinkDuration));
    }

    public void Rest()
    {
        LeftEye = s_sleepEyes.Left;
        RightEye = s_sleepEyes.Right;
        Gap = SleepGap;
    }

    public Pose ToPose() => new(Gaze, Gap, LeftEye, RightEye, Stance);
}
