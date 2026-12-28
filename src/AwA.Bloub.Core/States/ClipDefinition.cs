using System;

namespace AwA.Bloub;

/// <summary>Explicit horizontal direction for directional one-shot gestures.</summary>
public enum ActionDirection
{
    Left = 0,
    Right = 1,
}

/// <summary>Automatic direction resolution mode for directional gestures.</summary>
public enum DirectionPolicy
{
    None = 0,
    Same = 1,
    Opposite = 2,
}

/// <summary>Automatic blink protection interval during a gesture.</summary>
public readonly record struct BlinkProtection(double Until, double Tail = 0.0);

internal sealed class Clip
{
    private const double DefaultHandoffLimit = 0.41;

    private readonly bool _loop;
    private readonly double _poster;
    private readonly double _takeover;
    private readonly bool _adapt;
    private readonly Action<double, PoseFrame> _poseHandler;

    public string Id { get; }
    public double Duration { get; }
    public double Morph { get; }
    public double HandoffLimit { get; }
    public bool Follow { get; }
    public bool AllowActions { get; }
    public DirectionPolicy Direction { get; }
    public BlinkProtection? ProtectBlink { get; }

    public Clip(
        string id,
        double duration,
        double morph,
        double poster,
        Action<double, PoseFrame> poseHandler,
        bool loop = true,
        bool follow = false,
        bool allowActions = true,
        DirectionPolicy direction = DirectionPolicy.None,
        BlinkProtection? protectBlink = null,
        double takeover = 0.0,
        bool adapt = true,
        double handoffLimit = DefaultHandoffLimit)
    {
        Id = id;
        Duration = duration;
        Morph = morph;
        HandoffLimit = handoffLimit;
        Follow = follow;
        AllowActions = allowActions;
        Direction = direction;
        ProtectBlink = protectBlink;
        _loop = loop;
        _poster = poster;
        _takeover = takeover;
        _adapt = adapt;
        _poseHandler = poseHandler;
    }

    public double DurationFor(Face face)
        => Duration * PerformanceProfiles.For(face, Id, _loop, _adapt).Time;

    public double PosterFor(Face? face = null)
        => _poster * (face is not null ? DurationFor(face) : Duration);

    public Pose SamplePose(double seconds, in AppearanceInput appearance)
    {
        double elapsed = Math.Max(0.0, seconds);
        double progress = (_loop ? (elapsed % Duration) : Math.Min(elapsed, Duration)) / Duration;
        var profile = PerformanceProfiles.For(appearance.Character, Id, _loop, _adapt);
        var frame = new PoseFrame(in appearance, in profile, progress, Duration, elapsed, _takeover);
        if (Follow)
        {
            frame.Gaze = GazeLook.DirectGaze(frame.Gaze, appearance.Look);
        }
        _poseHandler(progress, frame);
        return frame.ToPose();
    }
}
