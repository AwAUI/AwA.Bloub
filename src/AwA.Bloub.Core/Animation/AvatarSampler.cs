using System;

namespace AwA.Bloub;

/// <summary>Resolved scene snapshot for playback sampling.</summary>
public sealed class AvatarScene
{
    internal Clip State { get; }
    public FittedShape Shape { get; }
    public Face Face { get; }
    public AvatarColors Colors { get; }
    public double Size { get; }
    public bool Paused { get; }
    public bool Follow { get; }

    public bool AllowActions => State.AllowActions;
    public bool StateFollowsPointer => State.Follow;
    public string StateId => State.Id;

    internal AvatarScene(Clip state, FittedShape shape, Face face, AvatarColors colors, double size, bool paused, bool follow)
    {
        State = state;
        Shape = shape;
        Face = face;
        Colors = colors;
        Size = size;
        Paused = paused;
        Follow = follow;
    }

    public static AvatarScene Resolve(
        StateValue state,
        ShapeValue shape,
        ExpressionValue expression,
        ViewValue view,
        ColorValue? color,
        BloubTheme theme,
        double size,
        bool paused,
        bool follow,
        AvatarScene? previous = null)
    {
        BloubMath.CheckNumber(size, nameof(size), double.Epsilon);
        var resolvedState = state.Resolve();
        var (resolvedShape, defaultColor) = shape.Resolve();
        var resolvedExpr = expression.Resolve();
        var resolvedFace = view.Apply(resolvedExpr);
        var resolvedColors = (color is { IsDefault: false } c ? c : defaultColor).Resolve(theme);

        bool sameFace = previous is not null &&
                        previous.Face.Gaze == resolvedFace.Gaze &&
                        BloubExpressions.SameExpression(previous.Face, resolvedFace);

        return new AvatarScene(
            resolvedState,
            resolvedShape,
            sameFace ? previous!.Face : resolvedFace,
            resolvedColors,
            size,
            paused,
            follow);
    }

    public bool SameHeldFrame(AvatarScene other)
        => Paused && other.Paused &&
           ReferenceEquals(State, other.State) &&
           ReferenceEquals(Face, other.Face) &&
           ReferenceEquals(Shape, other.Shape) &&
           Colors == other.Colors &&
           Size == other.Size;
}

/// <summary>Playback sampler managing display clock, pointer attention easing, lean, paused posters, and speech accent nods.</summary>
public sealed class AvatarSampler
{
    private readonly record struct Attention(double X, double Y, double Strength);

    private static readonly Attention s_inattentive = new(0.0, 0.0, 0.0);
    private const double FollowRate = 11.0;
    private const double MinAttention = 0.001;
    private const double MaxLeanX = 0.021;
    private const double MaxLeanY = 0.016;
    private const double MaxLeanRoll = 0.079;

    private readonly double _idleOffset;
    private double _clock;
    private double? _lastTickSeconds;
    private PlaybackEngine? _engine;
    private AvatarScene? _lastScene;
    private Attention _attention = s_inattentive;
    private SpeechCursor? _speech;

    public double Clock => _clock;

    public AvatarSampler(double idleOffset = 0.0)
    {
        _idleOffset = idleOffset;
    }

    public void Suspend() => _lastTickSeconds = null;

    public void Rewind()
    {
        Suspend();
        _clock = 0.0;
        ClearPlayback();
    }

    private void ClearPlayback()
    {
        _engine = null;
        _lastScene = null;
        _attention = s_inattentive;
        _speech = null;
    }

    private static Attention EaseAttention(Attention current, BloubPoint? pointer, double elapsed)
    {
        if (!pointer.HasValue && current.Strength < MinAttention)
        {
            return s_inattentive;
        }
        double t = 1.0 - Math.Exp(-FollowRate * elapsed);
        return new Attention(
            BloubMath.Lerp(current.X, pointer?.X ?? 0.0, t),
            BloubMath.Lerp(current.Y, pointer?.Y ?? 0.0, t),
            BloubMath.Lerp(current.Strength, pointer.HasValue ? 1.0 : 0.0, t));
    }

    public Frame Sample(
        AvatarScene scene,
        double nowSeconds,
        double? level = null,
        SpeechTiming? speechTiming = null,
        BloubPoint? pointer = null,
        ActionValue? queuedAction = null,
        ActionDirection? queuedDirection = null)
    {
        var actionClip = scene.Paused || !scene.AllowActions ? null : queuedAction?.Resolve(queuedDirection);
        // A late frame must not make the next tick count the same interval twice.
        double previousTick = _lastTickSeconds ?? nowSeconds;
        _lastTickSeconds = scene.Paused ? null : Math.Max(previousTick, nowSeconds);
        double elapsed = (_lastTickSeconds ?? previousTick) - previousTick;
        _clock += elapsed;

        var prevScene = _lastScene;
        var prevEngine = _engine;
        var prevAttention = _attention;
        var prevSpeech = _speech;

        // Commit only successful samples. A poster or a throwing custom pose must
        // never become the outgoing state of the next live transition.
        ClearPlayback();
        bool changedState = prevScene is null || !ReferenceEquals(prevScene.State, scene.State);
        bool changedAppearance = prevScene is not null && (!ReferenceEquals(prevScene.Shape, scene.Shape) || !ReferenceEquals(prevScene.Face, scene.Face));

        if (scene.Paused && changedState)
        {
            var poster = new PlaybackEngine(scene.State, scene.Shape, scene.Face);
            return poster.Sample(scene.State.PosterFor(), scene.Size);
        }

        var engine = prevEngine ?? new PlaybackEngine(scene.State, scene.Shape, scene.Face, _clock, _idleOffset);
        var timing = string.Equals(scene.StateId, "speak", StringComparison.Ordinal) && speechTiming is not null
            ? SpeechTracker.Validate(speechTiming)
            : null;
        double? resolvedLevel = timing is { Ended: true } ? 0.0 : level;
        if (resolvedLevel.HasValue) BloubMath.CheckNumber(resolvedLevel.Value, nameof(level), 0.0, 1.0);

        if (prevEngine is not null && changedState)
        {
            engine.SetState(scene.State, _clock, resolvedLevel);
        }
        if (prevEngine is not null && changedAppearance)
        {
            double? at = scene.Paused ? null : _clock;
            engine.SetShape(scene.Shape, at);
            engine.SetFace(scene.Face, at);
        }

        var target = scene.Follow && scene.StateFollowsPointer ? pointer : null;
        var attention = EaseAttention(prevAttention, target, elapsed);
        engine.SetLook(
            GazeLook.LookToward(attention.X, attention.Y, attention.Strength),
            target?.X ?? 0.0,
            new Lean(MaxLeanX * attention.X, MaxLeanY * attention.Y, MaxLeanRoll * attention.X));

        var speech = prevSpeech;
        if (!scene.Paused)
        {
            engine.SetLevel(resolvedLevel, _clock);
            speech = SpeechTracker.Advance(timing, scene.Face, speech);
            if (speech.HasValue || prevSpeech.HasValue)
            {
                engine.SyncAccent(_clock, speech?.Time, actionClip is not null ? null : speech?.Start);
            }
        }

        var frame = engine.Sample(_clock, scene.Size, actionClip, queuedDirection);
        _engine = engine;
        _lastScene = scene;
        _attention = attention;
        _speech = speech;
        return frame;
    }
}
