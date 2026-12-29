using System;
using System.Collections.Generic;

namespace AwA.Bloub;

/// <summary>Built-in continuous avatar states.</summary>
public enum BloubStateId
{
    Idle = 0,
    Listen = 1,
    Think = 2,
    Work = 3,
    Speak = 4,
    Sleep = 5,
}

/// <summary>Built-in one-shot avatar gesture actions.</summary>
public enum BloubActionId
{
    Nod = 0,
    Shake = 1,
    Tilt = 2,
    Glance = 3,
    Startle = 4,
    Hop = 5,
    Laugh = 6,
    Wink = 7,
    Peek = 8,
    Stretch = 9,
}

/// <summary>Public timing metadata for a built-in continuous state.</summary>
public sealed record StateInfo(BloubStateId Id, string Key, double Duration, double Poster, bool Follow);

/// <summary>Public timing metadata for a built-in one-shot action.</summary>
public sealed class ActionInfo
{
    private readonly Clip _clip;

    public BloubActionId Id { get; }
    public string Key { get; }
    public double Duration => _clip.Duration;
    /// <summary>Automatic side selection. Only Shake, Glance and Peek accept a side override.</summary>
    public DirectionPolicy Direction => _clip.Direction;

    internal ActionInfo(BloubActionId id, Clip clip)
    {
        Id = id;
        Key = clip.Id;
        _clip = clip;
    }

    public double DurationFor(Face face) => _clip.DurationFor(face);
    public double PosterFor(Face? face = null) => _clip.PosterFor(face);
}

/// <summary>User-defined continuous behavior created with <see cref="BloubStates.Define"/>.</summary>
public sealed class CustomState
{
    public string Name { get; }
    internal Clip Clip { get; }

    internal CustomState(string name, Clip clip)
    {
        Name = name;
        Clip = clip;
    }
}

/// <summary>User-defined one-shot gesture created with <see cref="BloubActions.Define"/>.</summary>
public sealed class CustomAction
{
    public string Name { get; }
    internal Clip Clip { get; }

    internal CustomAction(string name, Clip clip)
    {
        Name = name;
        Clip = clip;
    }
}

/// <summary>State selection accepting a <see cref="BloubStateId"/>, state key string, or <see cref="CustomState"/>.</summary>
public readonly struct StateValue : IEquatable<StateValue>
{
    private readonly BloubStateId? _id;
    private readonly string? _key;
    private readonly CustomState? _custom;

    public StateValue(BloubStateId id) { _id = id; _key = null; _custom = null; }
    public StateValue(string key) { _id = null; _key = key; _custom = null; }
    public StateValue(CustomState custom) { _id = null; _key = null; _custom = custom; }

    public bool IsDefault => _id is null && _key is null && _custom is null;

    public static implicit operator StateValue(BloubStateId id) => new(id);
    public static implicit operator StateValue(string key) => new(key);
    public static implicit operator StateValue(CustomState custom) => new(custom);

    internal Clip Resolve()
    {
        if (_id is { } id) return BloubStates.ResolveClip(id);
        if (_key is not null) return BloubStates.ResolveClip(_key);
        if (_custom is not null) return _custom.Clip;
        return BloubStates.ResolveClip(BloubStates.Default);
    }

    public bool Equals(StateValue other)
        => _id == other._id && string.Equals(_key, other._key, StringComparison.Ordinal) && ReferenceEquals(_custom, other._custom);

    public override bool Equals(object? obj) => obj is StateValue other && Equals(other);
    public override int GetHashCode() => HashCode.Combine(_id, _key, _custom);
    public static bool operator ==(StateValue left, StateValue right) => left.Equals(right);
    public static bool operator !=(StateValue left, StateValue right) => !left.Equals(right);
}

/// <summary>Action selection accepting a <see cref="BloubActionId"/>, action key string, or <see cref="CustomAction"/>.</summary>
public readonly struct ActionValue : IEquatable<ActionValue>
{
    private readonly BloubActionId? _id;
    private readonly string? _key;
    private readonly CustomAction? _custom;

    public ActionValue(BloubActionId id) { _id = id; _key = null; _custom = null; }
    public ActionValue(string key) { _id = null; _key = key; _custom = null; }
    public ActionValue(CustomAction custom) { _id = null; _key = null; _custom = custom; }

    public static implicit operator ActionValue(BloubActionId id) => new(id);
    public static implicit operator ActionValue(string key) => new(key);
    public static implicit operator ActionValue(CustomAction custom) => new(custom);

    /// <summary>Validate a gesture request before queuing it for a later display tick.</summary>
    public void Validate(ActionDirection? direction = null) => Resolve(direction);

    internal Clip Resolve(ActionDirection? direction = null)
    {
        if (direction is not (null or ActionDirection.Left or ActionDirection.Right))
            throw new ArgumentOutOfRangeException(nameof(direction));
        if (_id is { } id) return BloubActions.ResolveClip(id);
        if (_key is not null) return BloubActions.ResolveClip(_key);
        if (_custom is not null) return _custom.Clip;
        throw new ArgumentException("Expected a built-in action ID or custom action.");
    }

    public bool Equals(ActionValue other)
        => _id == other._id && string.Equals(_key, other._key, StringComparison.Ordinal) && ReferenceEquals(_custom, other._custom);

    public override bool Equals(object? obj) => obj is ActionValue other && Equals(other);
    public override int GetHashCode() => HashCode.Combine(_id, _key, _custom);
    public static bool operator ==(ActionValue left, ActionValue right) => left.Equals(right);
    public static bool operator !=(ActionValue left, ActionValue right) => !left.Equals(right);
}

/// <summary>Motion pose helper exposed to custom state and action callbacks.</summary>
public class MotionPose
{
    private readonly PoseFrame _frame;
    internal Stance? PendingMovement;

    internal MotionPose(PoseFrame frame) => _frame = frame;

    public double? Level => _frame.Level;
    public double Input => _frame.Input;
    public HeadGaze Gaze => _frame.Gaze;
    public EyeShape LeftEye => _frame.LeftEye;
    public EyeShape RightEye => _frame.RightEye;

    public double Gap
    {
        get => _frame.Gap;
        set => _frame.Gap = BloubMath.CheckNumber(value, nameof(Gap), double.Epsilon, BloubConstants.MaxEyeGap);
    }

    public double Wave(double phase = 0.0, double cycles = 1.0) => _frame.Wave(phase, cycles);
    public double Bump(double start, double peak, double release, double end) => _frame.Bump(start, peak, release, end);

    public void Move(
        double? x = null,
        double? y = null,
        double? turn = null,
        double? squash = null,
        double? scale = null,
        double? ground = null)
    {
        var prev = PendingMovement ?? Stance.Neutral;
        var next = new Stance(
            x ?? prev.X,
            y ?? prev.Y,
            turn ?? prev.Turn,
            squash ?? prev.Squash,
            scale ?? prev.Scale,
            ground ?? prev.Ground);
        if (!double.IsFinite(next.X) || !double.IsFinite(next.Y) || !double.IsFinite(next.Turn) ||
            !double.IsFinite(next.Squash) || !double.IsFinite(next.Scale) || !double.IsFinite(next.Ground) ||
            next.Squash <= -1.0 || next.Scale <= 0.0 || next.Ground < 0.0 || next.Ground > 1.0)
        {
            throw new ArgumentOutOfRangeException(nameof(Move), "Invalid body movement in pose.");
        }
        PendingMovement = next;
    }

    public void Aim(GazePatch target, double weight = 1.0)
    {
        BloubMath.CheckNumber(weight, nameof(weight), 0.0, 1.0);
        var g = BloubExpressions.PatchGaze(_frame.Gaze, target);
        _frame.Aim(g.Yaw, g.Pitch, weight, g.Roll);
    }

    public void Eye(EyeSide side, EyePatch patch, double weight = 1.0)
    {
        BloubMath.CheckNumber(weight, nameof(weight), 0.0, 1.0);
        int which = side == EyeSide.Both ? -1 : (side == EyeSide.Left ? 0 : 1);
        _frame.ChangeEyes((e, i) => which == -1 || which == i ? FaceGeometry.BlendEyes(e, BloubExpressions.PatchEye(e, patch), weight) : e);
    }

    public void Close(EyeSide side, double amount)
    {
        BloubMath.CheckNumber(amount, nameof(amount), 0.0, 1.0);
        int which = side == EyeSide.Both ? -1 : (side == EyeSide.Left ? 0 : 1);
        _frame.Shut(amount, which);
    }
}

/// <summary>Pose tools for custom continuous states.</summary>
public sealed class StatePose : MotionPose
{
    private readonly PoseFrame _frame;
    internal StatePose(PoseFrame frame) : base(frame) => _frame = frame;

    /// <summary>Schedule a blink at <paramref name="at"/> seconds with <paramref name="duration"/> seconds length within the loop.</summary>
    public void Blink(double at, double duration) => _frame.ScheduleBlink(at, duration);
}

/// <summary>Pose tools for custom one-shot actions.</summary>
public sealed class ActionPose : MotionPose
{
    private readonly PoseFrame _frame;
    internal ActionPose(PoseFrame frame) : base(frame) => _frame = frame;

    /// <summary>Horizontal direction sign (-1 for left, +1 for right).</summary>
    public int Direction => _frame.Direction;
}

/// <summary>Options for <see cref="BloubStates.Define"/>.</summary>
public sealed class StateOptions
{
    public string? Name { get; init; }
    public required double Duration { get; init; }
    public double Enter { get; init; } = 0.3;
    public double PosterAt { get; init; }
    public bool Follow { get; init; }
    public bool AllowActions { get; init; } = true;
    public required Action<double, StatePose> Pose { get; init; }
}

/// <summary>Options for <see cref="BloubActions.Define"/>.</summary>
public sealed class ActionOptions
{
    public string? Name { get; init; }
    public required double Duration { get; init; }
    public double Handoff { get; init; } = 0.2;
    public double Takeover { get; init; }
    public DirectionPolicy Direction { get; init; } = DirectionPolicy.Same;
    public BlinkProtection? ProtectBlink { get; init; }
    public bool Adapt { get; init; }
    public required Action<double, ActionPose> Pose { get; init; }
}

/// <summary>Built-in continuous states and custom state authoring.</summary>
public static class BloubStates
{
    public const BloubStateId Default = BloubStateId.Idle;

    private static readonly Clip[] s_clips =
    [
        BuiltInStates.Idle,
        BuiltInStates.Listen,
        BuiltInStates.Think,
        BuiltInStates.Work,
        BuiltInStates.Speak,
        BuiltInStates.Sleep,
    ];

    public static readonly IReadOnlyList<StateInfo> All =
    [
        new(BloubStateId.Idle, BuiltInStates.Idle.Id, BuiltInStates.Idle.Duration, BuiltInStates.Idle.PosterFor(), BuiltInStates.Idle.Follow),
        new(BloubStateId.Listen, BuiltInStates.Listen.Id, BuiltInStates.Listen.Duration, BuiltInStates.Listen.PosterFor(), BuiltInStates.Listen.Follow),
        new(BloubStateId.Think, BuiltInStates.Think.Id, BuiltInStates.Think.Duration, BuiltInStates.Think.PosterFor(), BuiltInStates.Think.Follow),
        new(BloubStateId.Work, BuiltInStates.Work.Id, BuiltInStates.Work.Duration, BuiltInStates.Work.PosterFor(), BuiltInStates.Work.Follow),
        new(BloubStateId.Speak, BuiltInStates.Speak.Id, BuiltInStates.Speak.Duration, BuiltInStates.Speak.PosterFor(), BuiltInStates.Speak.Follow),
        new(BloubStateId.Sleep, BuiltInStates.Sleep.Id, BuiltInStates.Sleep.Duration, BuiltInStates.Sleep.PosterFor(), BuiltInStates.Sleep.Follow),
    ];

    private static readonly Dictionary<string, Clip> s_byKey = BuildLookup();

    private static Dictionary<string, Clip> BuildLookup()
    {
        var map = new Dictionary<string, Clip>(StringComparer.OrdinalIgnoreCase);
        foreach (var clip in s_clips) map[clip.Id] = clip;
        return map;
    }

    internal static Clip ResolveClip(BloubStateId id)
    {
        int idx = (int)id;
        if ((uint)idx >= (uint)s_clips.Length) throw new ArgumentOutOfRangeException(nameof(id), id, "Unknown state id.");
        return s_clips[idx];
    }

    internal static Clip ResolveClip(string key)
        => s_byKey.TryGetValue(key, out var clip) ? clip : throw new ArgumentException($"Invalid state '{key}'.", nameof(key));

    /// <summary>Define a reusable custom continuous state.</summary>
    public static CustomState Define(StateOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(options.Pose);
        BloubMath.CheckNumber(options.Duration, nameof(options.Duration), double.Epsilon);
        BloubMath.CheckNumber(options.Enter, nameof(options.Enter), 0.0);
        BloubMath.CheckNumber(options.PosterAt, nameof(options.PosterAt), 0.0, options.Duration);
        if (options.PosterAt >= options.Duration)
        {
            throw new ArgumentOutOfRangeException(nameof(options.PosterAt), "PosterAt must be strictly less than Duration.");
        }

        var handler = options.Pose;
        var clip = new Clip(
            id: "custom",
            duration: options.Duration,
            morph: options.Enter,
            poster: options.PosterAt / options.Duration,
            follow: options.Follow,
            allowActions: options.AllowActions,
            poseHandler: (progress, frame) =>
            {
                var tools = new StatePose(frame);
                handler(progress, tools);
                if (!BloubExpressions.ValidGaze(frame.Gaze) || !BloubExpressions.ValidEye(frame.LeftEye) || !BloubExpressions.ValidEye(frame.RightEye))
                {
                    throw new ArgumentOutOfRangeException(nameof(options.Pose), "Invalid gaze or eye in pose().");
                }
                if (tools.PendingMovement is { } m)
                {
                    frame.Move(new MovementInput { X = m.X, Y = m.Y, Turn = m.Turn, Squash = m.Squash, Scale = m.Scale, Ground = m.Ground }, 1.0);
                }
            });

        return new CustomState(options.Name ?? "custom", clip);
    }
}

/// <summary>Built-in one-shot gesture actions and custom action authoring.</summary>
public static class BloubActions
{
    private static readonly Clip[] s_clips =
    [
        BuiltInActions.Nod,
        BuiltInActions.Shake,
        BuiltInActions.Tilt,
        BuiltInActions.Glance,
        BuiltInActions.Startle,
        BuiltInActions.Hop,
        BuiltInActions.Laugh,
        BuiltInActions.Wink,
        BuiltInActions.Peek,
        BuiltInActions.Stretch,
    ];

    public static readonly IReadOnlyList<ActionInfo> All =
    [
        new(BloubActionId.Nod, BuiltInActions.Nod),
        new(BloubActionId.Shake, BuiltInActions.Shake),
        new(BloubActionId.Tilt, BuiltInActions.Tilt),
        new(BloubActionId.Glance, BuiltInActions.Glance),
        new(BloubActionId.Startle, BuiltInActions.Startle),
        new(BloubActionId.Hop, BuiltInActions.Hop),
        new(BloubActionId.Laugh, BuiltInActions.Laugh),
        new(BloubActionId.Wink, BuiltInActions.Wink),
        new(BloubActionId.Peek, BuiltInActions.Peek),
        new(BloubActionId.Stretch, BuiltInActions.Stretch),
    ];

    private static readonly Dictionary<string, Clip> s_byKey = BuildLookup();

    private static Dictionary<string, Clip> BuildLookup()
    {
        var map = new Dictionary<string, Clip>(StringComparer.OrdinalIgnoreCase);
        foreach (var clip in s_clips) map[clip.Id] = clip;
        return map;
    }

    internal static Clip ResolveClip(BloubActionId id)
    {
        int idx = (int)id;
        if ((uint)idx >= (uint)s_clips.Length) throw new ArgumentOutOfRangeException(nameof(id), id, "Unknown action id.");
        return s_clips[idx];
    }

    internal static Clip ResolveClip(string key)
        => s_byKey.TryGetValue(key, out var clip) ? clip : throw new ArgumentException($"Invalid action '{key}'.", nameof(key));

    /// <summary>Define a reusable custom one-shot gesture action.</summary>
    public static CustomAction Define(ActionOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(options.Pose);
        BloubMath.CheckNumber(options.Duration, nameof(options.Duration), double.Epsilon);
        BloubMath.CheckNumber(options.Handoff, nameof(options.Handoff), 0.0);
        BloubMath.CheckNumber(options.Takeover, nameof(options.Takeover), 0.0, 1.0);
        if (options.Direction is not (DirectionPolicy.None or DirectionPolicy.Same or DirectionPolicy.Opposite))
            throw new ArgumentOutOfRangeException(nameof(options.Direction));
        if (options.ProtectBlink is { } pb)
        {
            BloubMath.CheckNumber(pb.Until, nameof(pb.Until), 0.0, 1.0);
            BloubMath.CheckNumber(pb.Tail, nameof(pb.Tail), 0.0);
        }

        var handler = options.Pose;
        var clip = new Clip(
            id: "custom",
            duration: options.Duration,
            morph: options.Handoff,
            poster: 0.0,
            loop: false,
            direction: options.Direction,
            adapt: options.Adapt,
            takeover: options.Takeover,
            protectBlink: options.ProtectBlink,
            poseHandler: (progress, frame) =>
            {
                var tools = new ActionPose(frame);
                handler(progress, tools);
                if (!BloubExpressions.ValidGaze(frame.Gaze) || !BloubExpressions.ValidEye(frame.LeftEye) || !BloubExpressions.ValidEye(frame.RightEye))
                {
                    throw new ArgumentOutOfRangeException(nameof(options.Pose), "Invalid gaze or eye in pose().");
                }
                if (tools.PendingMovement is { } m)
                {
                    frame.Move(new MovementInput { X = m.X, Y = m.Y, Turn = m.Turn, Squash = m.Squash, Scale = m.Scale, Ground = m.Ground }, 1.0);
                }
            });

        return new CustomAction(options.Name ?? "custom", clip);
    }
}
