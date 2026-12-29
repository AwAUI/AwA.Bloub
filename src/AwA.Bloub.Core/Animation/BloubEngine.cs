using System;
using System.Collections.Generic;

namespace AwA.Bloub;

/// <summary>Audio position and stressed word accent times in seconds on the same utterance clock.</summary>
public sealed class SpeechTiming
{
    public double Time { get; init; }
    public IReadOnlyList<double> Accents { get; init; } = [];
    public bool Ended { get; init; }
}

internal readonly record struct SpeechCursor(double Time, double Consumed, double? Start);

internal static class SpeechTracker
{
    private const double ClockTolerance = 1.0 / 30.0;

    public static SpeechTiming Validate(SpeechTiming input, SpeechTiming? previous = null)
    {
        ArgumentNullException.ThrowIfNull(input);
        BloubMath.CheckNumber(input.Time, nameof(input.Time), 0.0);
        if (input.Accents is null) throw new ArgumentNullException(nameof(input.Accents));
        if (!ReferenceEquals(input.Accents, previous?.Accents))
        {
            double last = 0.0;
            for (int i = 0; i < input.Accents.Count; i++)
            {
                last = BloubMath.CheckNumber(input.Accents[i], nameof(input.Accents), last);
            }
        }
        return input;
    }

    public static SpeechCursor? Advance(SpeechTiming? input, Face face, SpeechCursor? previous = null)
    {
        if (input is null || input.Ended) return null;

        var accents = input.Accents;
        bool continuing = previous.HasValue && input.Time >= previous.Value.Time - ClockTolerance;
        double time = continuing ? Math.Max(previous!.Value.Time, input.Time) : input.Time;
        double consumed = continuing ? previous!.Value.Consumed : -1.0;
        double lead = BuiltInActions.Nod.PosterFor(face);

        int low = 0;
        int high = accents.Count;
        while (low < high)
        {
            int mid = (low + high) >> 1;
            double at = accents[mid];
            if (at < time || at <= consumed)
            {
                low = mid + 1;
            }
            else
            {
                high = mid;
            }
        }

        if (low < accents.Count)
        {
            double next = accents[low];
            if (next - lead <= time)
            {
                double onset = next - lead;
                double start = previous.HasValue && previous.Value.Time <= onset ? onset : time;
                return new SpeechCursor(time, next, start);
            }
        }
        return new SpeechCursor(time, consumed, null);
    }
}

/// <summary>Options for creating a headless <see cref="AvatarEngine"/>.</summary>
public sealed class EngineOptions
{
    public StateValue? State { get; init; }
    public ShapeValue? Shape { get; init; }
    public ExpressionValue? Face { get; init; }
    public double Now { get; init; }
}

/// <summary>Headless Bloub animation engine that samples frames from a caller-owned monotonic clock.</summary>
public sealed class AvatarEngine
{
    private readonly PlaybackEngine _engine;
    private double _sampledAt;
    private double? _level;

    internal AvatarEngine(EngineOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        _sampledAt = BloubMath.CheckNumber(options.Now, nameof(options.Now));
        var state = (options.State ?? BloubStates.Default).Resolve();
        var (shape, _) = (options.Shape ?? BloubShapes.Default).Resolve();
        var face = (options.Face ?? BloubExpressions.Default).Resolve();
        _engine = new PlaybackEngine(state, shape, face, _sampledAt);
    }

    public void SetState(StateValue state, double now)
        => _engine.SetState(state.Resolve(), BloubMath.CheckNumber(now, nameof(now)), _level);

    public void Play(ActionValue action, double now, ActionDirection? direction = null)
        => _engine.Play(action.Resolve(direction), BloubMath.CheckNumber(now, nameof(now)), direction);

    public void SetShape(ShapeValue shape, double now)
        => _engine.SetShape(shape.Resolve().Shape, BloubMath.CheckNumber(now, nameof(now)));

    public void SetFace(ExpressionValue face, double now)
        => _engine.SetFace(face.Resolve(), BloubMath.CheckNumber(now, nameof(now)));

    public void SetLook(Look? look = null)
    {
        var l = look ?? Look.Natural;
        BloubMath.CheckNumber(l.Yaw, nameof(Look.Yaw));
        BloubMath.CheckNumber(l.Pitch, nameof(Look.Pitch));
        BloubMath.CheckNumber(l.Spin, nameof(Look.Spin));
        BloubMath.CheckNumber(l.Mix, nameof(Look.Mix), 0.0, 1.0);
        BloubMath.CheckNumber(l.Wander, nameof(Look.Wander), 0.0, 1.0);
        BloubMath.CheckNumber(l.Blink, nameof(Look.Blink), 0.0, 1.0);
        _engine.SetLook(l);
    }

    public void SetLevel(double? level = null, double? now = null)
    {
        if (level.HasValue) BloubMath.CheckNumber(level.Value, nameof(level), 0.0, 1.0);
        double time = BloubMath.CheckNumber(now ?? _sampledAt, nameof(now));
        _engine.SetLevel(level, time);
        _level = level;
    }

    public Frame Sample(double now, double? size = null)
    {
        if (size.HasValue) BloubMath.CheckNumber(size.Value, nameof(size), double.Epsilon);
        _sampledAt = BloubMath.CheckNumber(now, nameof(now));
        return _engine.Sample(_sampledAt, size);
    }
}

/// <summary>Factory entry point for headless <see cref="AvatarEngine"/> instances.</summary>
public static class BloubEngine
{
    public static AvatarEngine Create(EngineOptions? options = null)
        => new(options ?? new EngineOptions());
}
