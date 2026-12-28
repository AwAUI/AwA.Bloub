using System;

namespace AwA.Bloub;

internal sealed class PlaybackEngine
{
    private readonly struct Departure
    {
        public LeftLoop? Loop { get; }
        public CapturedPose? Snapshot { get; }
        public bool HasGesture { get; }

        public Departure(LeftLoop loop) { Loop = loop; Snapshot = null; HasGesture = false; }
        public Departure(CapturedPose snapshot, bool hasGesture) { Loop = null; Snapshot = snapshot; HasGesture = hasGesture; }
    }

    private readonly struct ExpressionFade
    {
        public double Start { get; }
        public Face? FromFace { get; }
        public CapturedPose? FromSnapshot { get; }

        public ExpressionFade(double start, Face fromFace) { Start = start; FromFace = fromFace; FromSnapshot = null; }
        public ExpressionFade(double start, CapturedPose fromSnapshot) { Start = start; FromFace = null; FromSnapshot = fromSnapshot; }
    }

    private sealed class ActiveGesture
    {
        public required Clip Clip { get; init; }
        public required double StartedAt { get; set; }
        public required double Duration { get; init; }
        public required int Direction { get; init; }
        public required Face Character { get; init; }
        public (CapturedPose Pose, double Duration)? Interrupted { get; init; }
        public double? AudioTime { get; set; }
    }

    private struct BaseSample
    {
        public Pose Base;
        public VoiceSample Voice;
        public FittedShape Silhouette;
    }

    private readonly double _idleOffset;
    private readonly AppearanceTween<FittedShape> _shapes;
    private readonly AppearanceTween<HeadGaze> _gaze;
    private Face _character;
    private ExpressionFade? _expressionFade;
    private Look _look = Look.Natural;
    private double _targetX;
    private Lean? _lean;
    private LoopRunner _active;
    private Departure? _departure;
    private ActiveGesture? _gesture;

    public PlaybackEngine(Clip state, FittedShape shape, Face face, double now = 0.0, double idleOffset = 0.0)
    {
        _idleOffset = idleOffset;
        _shapes = new AppearanceTween<FittedShape>(shape, ShapeProfiles.BlendShapes);
        _gaze = new AppearanceTween<HeadGaze>(face.Gaze, (a, b, t) => FaceGeometry.BlendGaze(a, b, t));
        _character = face;
        _active = new LoopRunner(state, now, idleOffset);
    }

    private Departure? OutgoingAt(double now) => now < _active.MorphEnd ? _departure : null;

    private static bool HasCapturedGesture(Departure? outgoing)
        => outgoing is { Snapshot: not null, HasGesture: true };

    private ActiveGesture? GestureAt(double now)
        => _gesture is not null && (_gesture.AudioTime ?? now) < _gesture.StartedAt + _gesture.Duration
            ? _gesture
            : null;

    private ExpressionFade? FadeAt(double now)
        => _expressionFade is { } f && now < f.Start + BloubConstants.AppearanceDuration ? f : null;

    private AppearanceInput AppearanceAt(double now, Face? rest = null)
    {
        var r = rest ?? _character;
        return new AppearanceInput
        {
            Character = r,
            LeftEye = r.LeftEye,
            RightEye = r.RightEye,
            Gap = r.Gap,
            Gaze = _gaze.At(now),
            Look = _look,
        };
    }

    private Pose StateAt(double now, Face rest, Departure? previous, VoiceSample? voiceOverride = null)
    {
        var voice = voiceOverride ?? _active.VoiceAt(now);
        var input = AppearanceAt(now, rest);
        var arriving = _active.SamplePose(now, in input, voice);
        if (!previous.HasValue) return arriving;

        var dep = previous.Value;
        var leaving = dep.Snapshot is not null
            ? dep.Snapshot(arriving.Gaze)
            : dep.Loop!.SamplePose(now, in input);
        return PoseSnapshot.BlendPoses(leaving, arriving, BloubMath.Ease(now, _active.StartedAt, _active.MorphEnd));
    }

    private Pose LoopAt(double now, Departure? previous, VoiceSample? voiceOverride = null)
    {
        var voice = voiceOverride ?? _active.VoiceAt(now);
        var arriving = StateAt(now, _character, previous, voice);
        var fade = FadeAt(now);
        if (!fade.HasValue) return arriving;

        var f = fade.Value;
        bool interrupted = f.FromSnapshot is not null;
        var leaving = interrupted
            ? f.FromSnapshot!(arriving.Gaze)
            : StateAt(now, f.FromFace!, previous, voice);
        return PoseSnapshot.BlendPoses(leaving, arriving, AppearanceTween<Face>.Weight(now, f.Start, interrupted));
    }

    private BaseSample BaseAt(double now)
    {
        var voice = _active.VoiceAt(now);
        var basePose = LoopAt(now, OutgoingAt(now), voice);
        return new BaseSample { Base = basePose, Voice = voice, Silhouette = _shapes.At(now) };
    }

    private Pose VisibleAt(double now, in BaseSample sample)
    {
        var action = GestureAt(now);
        if (action is null) return sample.Base;

        double elapsed = (action.AudioTime ?? now) - action.StartedAt;
        double phase = elapsed / action.Duration;
        var basePose = sample.Base;
        var silhouette = sample.Silhouette;
        var accentInput = new AppearanceInput
        {
            Gaze = basePose.Gaze,
            Gap = basePose.Gap,
            LeftEye = basePose.LeftEye,
            RightEye = basePose.RightEye,
            Stance = basePose.Stance,
            FootOffset = () => BodyFit.FootOffset(silhouette, basePose.Stance, _lean),
            Look = _look,
            Direction = action.Direction,
            Character = action.Character,
            Level = sample.Voice.Level,
            Input = sample.Voice.Input,
        };
        var accent = action.Clip.SamplePose(phase * action.Clip.Duration, in accentInput);

        if (action.Interrupted is { } interrupted && elapsed < interrupted.Duration)
        {
            double u = BloubMath.Ramp(elapsed, 0.0, interrupted.Duration);
            return PoseSnapshot.BlendPoses(interrupted.Pose(basePose.Gaze), accent, u * u * (3.0 - 2.0 * u));
        }
        return accent;
    }

    private int? FixedDirection(Clip clip, ActionDirection? side)
    {
        if (clip.Direction == DirectionPolicy.None) return 1;
        if (side.HasValue) return side.Value == ActionDirection.Left ? -1 : 1;
        if (_active.State.Follow && _targetX != 0.0) return _targetX < 0.0 ? -1 : 1;
        return null;
    }

    public void Play(Clip clip, double now, ActionDirection? side = null, (double Start, double Time)? audio = null)
        => PlayInternal(clip, now, side, audio);

    private BaseSample? PlayInternal(Clip clip, double now, ActionDirection? side = null, (double Start, double Time)? audio = null)
    {
        if (!_active.State.AllowActions) return null;

        var playing = GestureAt(now);
        if (string.Equals(_active.State.Id, "speak", StringComparison.Ordinal) &&
            string.Equals(clip.Id, "nod", StringComparison.Ordinal) &&
            ReferenceEquals(playing?.Clip, clip))
        {
            return null;
        }

        double duration = clip.DurationFor(_character);
        if (!double.IsFinite(duration) || duration <= 0.0)
        {
            throw new ArgumentOutOfRangeException(nameof(clip), "Invalid action duration.");
        }

        var previous = OutgoingAt(now);
        bool releasing = HasCapturedGesture(previous);
        bool handoff = clip.Morph > 0.0 && (releasing || playing is not null);
        int? direction = FixedDirection(clip, side);
        BaseSample? frame = null;
        (CapturedPose Pose, double Duration)? interrupted = null;

        if (!direction.HasValue || handoff)
        {
            var computed = BaseAt(now);
            var visible = VisibleAt(now, in computed);
            bool facingLeft = visible.Gaze.Yaw < 0.0;
            bool turnLeft = clip.Direction == DirectionPolicy.Opposite ? !facingLeft : facingLeft;
            direction ??= turnLeft ? -1 : 1;
            if (releasing)
            {
                computed.Base = LoopAt(now, null, computed.Voice);
            }
            if (handoff)
            {
                double remaining = releasing ? _active.MorphEnd - now : 0.0;
                interrupted = (
                    PoseSnapshot.CapturePose(visible, computed.Base.Gaze),
                    Math.Min(Math.Max(clip.Morph, remaining), duration * clip.HandoffLimit));
            }
            frame = computed;
        }

        if (releasing)
        {
            _departure = null;
        }

        var protection = clip.ProtectBlink;
        double until = protection.HasValue ? now + duration * protection.Value.Until + protection.Value.Tail : now;
        _active.Protect(now, until);
        if (previous is { Loop: not null })
        {
            previous.Value.Loop.Protect(now, until);
        }

        _gesture = new ActiveGesture
        {
            Clip = clip,
            Duration = duration,
            Direction = direction.Value,
            Character = _character,
            Interrupted = interrupted,
            StartedAt = audio?.Start ?? now,
            AudioTime = audio?.Time,
        };
        return frame;
    }

    public void SyncAccent(double now, double? time, double? onset)
    {
        if (_gesture?.AudioTime is { } prevAudio)
        {
            if (!time.HasValue)
            {
                double elapsed = prevAudio - _gesture.StartedAt;
                _gesture.StartedAt = now - elapsed;
                _gesture.AudioTime = null;
            }
            else if (time.Value < prevAudio)
            {
                _gesture = null;
            }
            else
            {
                _gesture.AudioTime = time.Value;
            }
        }
        if (time.HasValue && onset.HasValue && GestureAt(now) is null)
        {
            Play(BuiltInActions.Nod, now, null, (onset.Value, time.Value));
        }
    }

    public void SetState(Clip next, double now, double? level)
    {
        var incoming = new LoopRunner(next, now, _idleOffset, level);
        var previous = OutgoingAt(now);
        var playing = GestureAt(now);
        if (playing is not null || previous.HasValue || FadeAt(now)?.FromSnapshot is not null)
        {
            if (next.Morph > 0.0)
            {
                var cur = BaseAt(now);
                var visible = VisibleAt(now, in cur);
                var incomingInput = AppearanceAt(now);
                var incomingGaze = incoming.SamplePose(now, in incomingInput).Gaze;
                _departure = new Departure(PoseSnapshot.CapturePose(visible, incomingGaze), playing is not null || HasCapturedGesture(previous));
            }
            else
            {
                _departure = null;
            }
            _expressionFade = null;
        }
        else
        {
            _departure = next.Morph > 0.0 ? new Departure(_active.Leave(now)) : null;
        }
        _gesture = null;
        _active = incoming;
    }

    public void SetLook(Look next, double? horizontal = null, Lean? tilt = null)
    {
        _look = next;
        _targetX = horizontal ?? (next.Mix > 0.0 ? next.Yaw : 0.0);
        _lean = tilt;
    }

    public void SetShape(FittedShape shape, double? now) => _shapes.Redirect(shape, now);

    public void SetFace(Face next, double? now)
    {
        if (ReferenceEquals(next, _character)) return;

        if (!BloubExpressions.SameExpression(_character, next))
        {
            if (!now.HasValue)
            {
                _expressionFade = null;
            }
            else if (!FadeAt(now.Value).HasValue)
            {
                _expressionFade = new ExpressionFade(now.Value, _character);
            }
            else
            {
                var prev = OutgoingAt(now.Value);
                var captured = PoseSnapshot.CapturePose(LoopAt(now.Value, prev), StateAt(now.Value, next, prev).Gaze);
                _expressionFade = new ExpressionFade(now.Value, captured);
            }
        }
        if (_character.Gaze != next.Gaze)
        {
            _gaze.Redirect(next.Gaze, now);
        }
        _character = next;
    }

    public void SetLevel(double? next, double now) => _active.SetLevel(next, now);

    public Frame Sample(double now, double? size = null, Clip? action = null, ActionDirection? side = null)
    {
        var frame = (action is not null ? PlayInternal(action, now, side) : null) ?? BaseAt(now);
        return PoseSnapshot.RenderFrame(VisibleAt(now, in frame), frame.Silhouette, size, _lean);
    }
}
