using System;
using System.Collections.Generic;

namespace AwA.Bloub;

internal sealed class LoopRunner
{
    private const double TimeEpsilon = 1e-9;

    private readonly struct BlinkGuard
    {
        public double From { get; }
        public double Until { get; }
        public BlinkGuard(double from, double until) { From = from; Until = until; }
    }

    private readonly double _idleOffset;
    private readonly VoiceEnvelope _envelope;
    private readonly List<BlinkGuard> _guards = [];

    public Clip State { get; }
    public double StartedAt { get; }
    public double MorphEnd { get; }

    public LoopRunner(Clip state, double startedAt, double idleOffset, double? level = null)
    {
        State = state;
        StartedAt = startedAt;
        MorphEnd = startedAt + state.Morph;
        _idleOffset = idleOffset;
        _envelope = new VoiceEnvelope(startedAt, string.Equals(state.Id, "speak", StringComparison.Ordinal), level);
    }

    public VoiceSample VoiceAt(double now) => _envelope.At(now);
    public void SetLevel(double? value, double now) => _envelope.Set(value, now);

    public void Protect(double now, double? untilOverride = null)
    {
        double until = untilOverride ?? now;
        for (int i = _guards.Count - 1; i >= 0; i--)
        {
            if (_guards[i].Until + State.Duration < now)
            {
                _guards.RemoveAt(i);
            }
        }
        if (_guards.Count > 0 && _guards[^1].Until >= now)
        {
            var last = _guards[^1];
            _guards[^1] = new BlinkGuard(last.From, until);
        }
        else if (until > now)
        {
            _guards.Add(new BlinkGuard(now, until));
        }
    }

    public Pose SamplePose(double now, in AppearanceInput input, VoiceSample? voiceOverride = null)
    {
        var voice = voiceOverride ?? _envelope.At(now);
        var fullInput = input with
        {
            IdleOffset = _idleOffset,
            Level = voice.Level,
            Input = voice.Input,
            SuppressBlink = onset =>
            {
                double time = now + onset;
                for (int i = 0; i < _guards.Count; i++)
                {
                    if (time >= _guards[i].From - TimeEpsilon && time <= _guards[i].Until + TimeEpsilon)
                    {
                        return true;
                    }
                }
                return false;
            },
        };
        return State.SamplePose(now - StartedAt, in fullInput);
    }

    public LeftLoop Leave(double now)
    {
        Protect(now);
        var voice = _envelope.At(now);
        return new LeftLoop(this, voice);
    }
}

internal sealed class LeftLoop
{
    private readonly LoopRunner _loop;
    private readonly VoiceSample _frozenVoice;

    public LeftLoop(LoopRunner loop, VoiceSample frozenVoice)
    {
        _loop = loop;
        _frozenVoice = frozenVoice;
    }

    public Pose SamplePose(double time, in AppearanceInput input)
        => _loop.SamplePose(time, in input, _frozenVoice);

    public void Protect(double now, double until)
        => _loop.Protect(now, until);
}

internal delegate Pose CapturedPose(HeadGaze direction);

internal static class PoseSnapshot
{
    public static CapturedPose CapturePose(Pose pose, HeadGaze reference)
    {
        var gaze = pose.Gaze;
        return direction => new Pose(
            new HeadGaze(
                gaze.Yaw + (direction.Yaw - reference.Yaw),
                gaze.Pitch + (direction.Pitch - reference.Pitch),
                gaze.Roll + (direction.Roll - reference.Roll)),
            pose.Gap,
            pose.LeftEye,
            pose.RightEye,
            pose.Stance);
    }

    public static Pose BlendPoses(Pose from, Pose to, double t)
    {
        if (t == 0.0) return from;
        if (t == 1.0) return to;

        var a = from.Stance;
        var b = to.Stance;
        return new Pose(
            FaceGeometry.BlendGaze(from.Gaze, to.Gaze, t),
            BloubMath.Lerp(from.Gap, to.Gap, t),
            FaceGeometry.BlendEyes(from.LeftEye, to.LeftEye, t),
            FaceGeometry.BlendEyes(from.RightEye, to.RightEye, t),
            new Stance(
                BloubMath.Lerp(a.X, b.X, t),
                BloubMath.Lerp(a.Y, b.Y, t),
                BloubMath.Lerp(a.Turn, b.Turn, t),
                BloubMath.Lerp(a.Squash, b.Squash, t),
                BloubMath.Lerp(a.Scale, b.Scale, t),
                BloubMath.Lerp(a.Ground, b.Ground, t)));
    }

    public static Frame RenderFrame(Pose pose, FittedShape shape, double? size = null, Lean? lean = null)
    {
        var transform = BodyFit.BodyMotion(shape, pose.Stance, lean);
        if (!double.IsFinite(transform.X) || !double.IsFinite(transform.Y) ||
            !double.IsFinite(transform.ScaleX) || !double.IsFinite(transform.ScaleY) ||
            !double.IsFinite(transform.Roll))
        {
            throw new ArgumentOutOfRangeException(nameof(pose), "Body transform must be finite.");
        }

        Face face = size.HasValue
            ? FaceGeometry.OpticalFace(pose, size.Value * Math.Sqrt(transform.ScaleX * transform.ScaleY))
            : pose;

        return new Frame(transform, new Silhouette(shape.Radii), EyeProjection.FitEyes(face, shape));
    }
}
