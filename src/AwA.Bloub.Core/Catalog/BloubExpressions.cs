using System;
using System.Collections.Generic;

namespace AwA.Bloub;

/// <summary>Built-in resting expressions in canonical display order.</summary>
public enum BloubExpressionId
{
    Natural = 0,
    Focus = 1,
    Curious = 2,
    Unsure = 3,
    Smile = 4,
    Surprise = 5,
    Concern = 6,
    Firm = 7,
    Drowsy = 8,
}

/// <summary>Fixed resting camera view presets.</summary>
public enum BloubView
{
    Auto = 0,
    Center = 1,
    Up = 2,
    Side = 3,
}

/// <summary>Optional eye property patch for custom expressions and poses.</summary>
public readonly record struct EyePatch(
    double? Width = null,
    double? Height = null,
    double? Tilt = null,
    double? Open = null,
    double? Bend = null,
    double? Dy = null,
    double? Oval = null);

/// <summary>Optional head gaze patch in degrees.</summary>
public readonly record struct GazePatch(
    double? Yaw = null,
    double? Pitch = null,
    double? Roll = null);

/// <summary>Optional motion timing and amplitude modifiers for custom expressions.</summary>
public readonly record struct MotionStyle(double? DurationScale = null, double? Amplitude = null);

/// <summary>Custom blink target delegate for custom expressions.</summary>
public delegate EyeShape BlinkSelector(EyeShape eye, EyeSide side);

/// <summary>Eye side identifier.</summary>
public enum EyeSide
{
    Left = 0,
    Right = 1,
    Both = 2,
}

internal sealed record ExpressionStyle(
    BloubExpressionId Preset,
    double? DurationScale,
    double? Amplitude,
    BlinkSelector? Blink);

/// <summary>A resting expression with its catalog identifier or custom metadata.</summary>
public sealed class BloubExpression : Face
{
    public BloubExpressionId? Id { get; }
    public string Name { get; }
    internal ExpressionStyle Style { get; }

    internal BloubExpression(BloubExpressionId? id, string name, HeadGaze gaze, double gap, EyeShape leftEye, EyeShape rightEye, ExpressionStyle style)
        : base(gaze, gap, leftEye, rightEye)
    {
        Id = id;
        Name = name;
        Style = style;
    }

    internal BloubExpression WithGaze(HeadGaze gaze)
        => new(Id, Name, gaze, Gap, LeftEye, RightEye, Style);
}

/// <summary>Options for <see cref="BloubExpressions.Define"/>.</summary>
public sealed class ExpressionOptions
{
    public string? Name { get; init; }
    public ExpressionValue? From { get; init; }
    public double? Gap { get; init; }
    public GazePatch? Gaze { get; init; }
    public EyePatch? Both { get; init; }
    public EyePatch? Left { get; init; }
    public EyePatch? Right { get; init; }
    public MotionStyle? Motion { get; init; }
    public BlinkSelector? Blink { get; init; }
}

/// <summary>Expression selection accepting a built-in <see cref="BloubExpressionId"/>, expression key string, or <see cref="Face"/>/<see cref="BloubExpression"/>.</summary>
public readonly struct ExpressionValue : IEquatable<ExpressionValue>
{
    private readonly BloubExpressionId? _id;
    private readonly string? _key;
    private readonly Face? _face;

    public ExpressionValue(BloubExpressionId id) { _id = id; _key = null; _face = null; }
    public ExpressionValue(string key) { _id = null; _key = key; _face = null; }
    public ExpressionValue(Face face) { _id = null; _key = null; _face = face; }

    public bool IsDefault => _id is null && _key is null && _face is null;

    public static implicit operator ExpressionValue(BloubExpressionId id) => new(id);
    public static implicit operator ExpressionValue(string key) => new(key);
    public static implicit operator ExpressionValue(Face face) => new(face);

    internal Face Resolve()
    {
        if (_id is { } id) return BloubExpressions.Get(id);
        if (_key is not null) return BloubExpressions.Find(_key) ?? throw new ArgumentException($"Invalid expression '{_key}'.");
        if (_face is not null)
        {
            BloubExpressions.ValidateFace(_face);
            return _face;
        }
        return BloubExpressions.Get(BloubExpressions.Default);
    }

    public bool Equals(ExpressionValue other)
        => _id == other._id && string.Equals(_key, other._key, StringComparison.Ordinal) && ReferenceEquals(_face, other._face);

    public override bool Equals(object? obj) => obj is ExpressionValue other && Equals(other);
    public override int GetHashCode() => HashCode.Combine(_id, _key, _face);
    public static bool operator ==(ExpressionValue left, ExpressionValue right) => left.Equals(right);
    public static bool operator !=(ExpressionValue left, ExpressionValue right) => !left.Equals(right);
}

/// <summary>Camera view selection accepting a <see cref="BloubView"/> preset, view string, or explicit <see cref="GazePatch"/>.</summary>
public readonly struct ViewValue : IEquatable<ViewValue>
{
    private readonly BloubView? _view;
    private readonly string? _key;
    private readonly GazePatch? _gaze;

    public ViewValue(BloubView view) { _view = view; _key = null; _gaze = null; }
    public ViewValue(string key) { _view = null; _key = key; _gaze = null; }
    public ViewValue(GazePatch gaze) { _view = null; _key = null; _gaze = gaze; }
    public ViewValue(HeadGaze gaze) { _view = null; _key = null; _gaze = new GazePatch(gaze.Yaw, gaze.Pitch, gaze.Roll); }

    public bool IsDefault => _view is null && _key is null && _gaze is null;

    public static implicit operator ViewValue(BloubView view) => new(view);
    public static implicit operator ViewValue(string key) => new(key);
    public static implicit operator ViewValue(GazePatch gaze) => new(gaze);
    public static implicit operator ViewValue(HeadGaze gaze) => new(gaze);

    internal Face Apply(Face face)
    {
        if (_gaze is { } patch)
        {
            var g = BloubExpressions.PatchGaze(face.Gaze, patch);
            return face is BloubExpression expr ? expr.WithGaze(g) : new Face(g, face.Gap, face.LeftEye, face.RightEye);
        }

        BloubView resolved;
        if (_view is { } v)
        {
            resolved = v;
        }
        else if (_key is not null)
        {
            resolved = _key.ToLowerInvariant() switch
            {
                "auto" => BloubView.Auto,
                "center" => BloubView.Center,
                "up" => BloubView.Up,
                "side" => BloubView.Side,
                _ => throw new ArgumentException($"Invalid view '{_key}'."),
            };
        }
        else
        {
            return face;
        }

        if (resolved == BloubView.Auto) return face;
        var presetGaze = BloubExpressions.GetViewGaze(resolved);
        return face is BloubExpression expr2 ? expr2.WithGaze(presetGaze) : new Face(presetGaze, face.Gap, face.LeftEye, face.RightEye);
    }

    public bool Equals(ViewValue other)
        => _view == other._view && string.Equals(_key, other._key, StringComparison.Ordinal) && _gaze == other._gaze;

    public override bool Equals(object? obj) => obj is ViewValue other && Equals(other);
    public override int GetHashCode() => HashCode.Combine(_view, _key, _gaze);
    public static bool operator ==(ViewValue left, ViewValue right) => left.Equals(right);
    public static bool operator !=(ViewValue left, ViewValue right) => !left.Equals(right);
}

/// <summary>Built-in Bloub expressions, camera views, and custom expression authoring.</summary>
public static class BloubExpressions
{
    public const BloubExpressionId Default = BloubExpressionId.Natural;

    public static readonly HeadGaze CenterView = new(0.0, 0.0, 0.0);
    public static readonly HeadGaze UpView = new(28.49, 28.62, -13.0);
    public static readonly HeadGaze SideView = new(-30.0, 3.0, 4.0);

    public static readonly IReadOnlyList<BloubExpression> All =
    [
        CreatePreset(BloubExpressionId.Natural, "natural", new(12, 8, -4), 0.535, FaceGeometry.EyePair(0.216, 0.453)),
        CreatePreset(BloubExpressionId.Focus, "focus", new(0, -5, 0), 0.45, FaceGeometry.EyePair(0.245, 0.218, 0, 0, 0.005, 0.84)),
        CreatePreset(BloubExpressionId.Curious, "curious", new(11, 11, -7), 0.605, (FaceGeometry.Eye(0.366, 0.51, 0, 0, 0, 0.66), FaceGeometry.Eye(0.195, 0.245, 0, 0, -0.055, 0.78))),
        CreatePreset(BloubExpressionId.Unsure, "unsure", new(-5, 0, 3), 0.584, (FaceGeometry.Eye(0.397, 0.142, -18, 0, -0.109), FaceGeometry.Eye(0.244, 0.382, 0, 0, 0.058, 0.25))),
        CreatePreset(BloubExpressionId.Smile, "smile", new(0, 3, 0), 0.674, FaceGeometry.EyePair(0.478, 0.134, 0, 0.108, -0.072)),
        CreatePreset(BloubExpressionId.Surprise, "surprise", new(0, 3, 0), 0.762, FaceGeometry.EyePair(0.422, 0.422, 0, 0, 0.04, 1)),
        CreatePreset(BloubExpressionId.Concern, "concern", new(0, -12, 0), 0.588, FaceGeometry.EyePair(0.42, 0.15, -34, -0.022, 0.06)),
        CreatePreset(BloubExpressionId.Firm, "firm", new(0, 1, 0), 0.732, FaceGeometry.EyePair(0.422, 0.16, 33, 0, 0.03)),
        CreatePreset(BloubExpressionId.Drowsy, "drowsy", new(-5, -10, 5), 0.644, FaceGeometry.EyePair(0.42, 0.144, 0, -0.05, 0.115)),
    ];

    private static readonly Dictionary<string, BloubExpression> s_byKey = BuildLookup();

    private static Dictionary<string, BloubExpression> BuildLookup()
    {
        var map = new Dictionary<string, BloubExpression>(StringComparer.OrdinalIgnoreCase);
        foreach (var e in All) map[e.Name] = e;
        return map;
    }

    private static BloubExpression CreatePreset(BloubExpressionId id, string name, HeadGaze gaze, double gap, (EyeShape Left, EyeShape Right) eyes)
        => new(id, name, gaze, gap, eyes.Left, eyes.Right, new ExpressionStyle(id, null, null, null));

    public static BloubExpression Get(BloubExpressionId id)
    {
        int idx = (int)id;
        if ((uint)idx >= (uint)All.Count)
        {
            throw new ArgumentOutOfRangeException(nameof(id), id, "Unknown expression id.");
        }
        return All[idx];
    }

    public static BloubExpression? Find(string key) => s_byKey.TryGetValue(key, out var expr) ? expr : null;

    public static HeadGaze GetViewGaze(BloubView view) => view switch
    {
        BloubView.Center => CenterView,
        BloubView.Up => UpView,
        BloubView.Side => SideView,
        _ => CenterView,
    };

    public static bool ValidEye(in EyeShape e)
        => double.IsFinite(e.Width) && e.Width > 0.0 &&
           double.IsFinite(e.Height) && e.Height > 0.0 &&
           double.IsFinite(e.Open) && e.Open >= 0.0 && e.Open <= 1.0 &&
           double.IsFinite(e.Tilt) &&
           double.IsFinite(e.Bend) &&
           double.IsFinite(e.Dy) &&
           double.IsFinite(e.Oval) && e.Oval >= 0.0 && e.Oval <= 1.0;

    public static bool ValidGaze(in HeadGaze g)
        => double.IsFinite(g.Yaw) && double.IsFinite(g.Pitch) && double.IsFinite(g.Roll);

    internal static void ValidateFace(Face face)
    {
        ArgumentNullException.ThrowIfNull(face);
        if (!double.IsFinite(face.Gap) || face.Gap <= 0.0 || face.Gap > BloubConstants.MaxEyeGap ||
            !ValidGaze(face.Gaze) || !ValidEye(face.LeftEye) || !ValidEye(face.RightEye))
        {
            throw new ArgumentOutOfRangeException(nameof(face), "Expected a valid face with gaze, gap, and two eyes.");
        }
    }

    internal static EyeShape PatchEye(in EyeShape @base, EyePatch? patch)
    {
        if (patch is null) return @base;
        var p = patch.Value;
        var result = new EyeShape(
            p.Width ?? @base.Width,
            p.Height ?? @base.Height,
            p.Tilt ?? @base.Tilt,
            p.Open ?? @base.Open,
            p.Bend ?? @base.Bend,
            p.Dy ?? @base.Dy,
            p.Oval ?? @base.Oval);
        if (!ValidEye(in result))
        {
            throw new ArgumentOutOfRangeException(nameof(patch), "Invalid eye geometry.");
        }
        return result;
    }

    internal static HeadGaze PatchGaze(in HeadGaze @base, GazePatch patch)
    {
        var result = new HeadGaze(patch.Yaw ?? @base.Yaw, patch.Pitch ?? @base.Pitch, patch.Roll ?? @base.Roll);
        if (!ValidGaze(in result))
        {
            throw new ArgumentOutOfRangeException(nameof(patch), "Expected finite gaze angles.");
        }
        return result;
    }

    internal static ExpressionStyle StyleOf(Face face)
        => face is BloubExpression expr ? expr.Style : new ExpressionStyle(Default, null, null, null);

    internal static bool SameExpression(Face a, Face b)
    {
        if (ReferenceEquals(a, b)) return true;
        var sa = StyleOf(a);
        var sb = StyleOf(b);
        return a.Gap == b.Gap &&
               a.LeftEye == b.LeftEye &&
               a.RightEye == b.RightEye &&
               sa.Preset == sb.Preset &&
               sa.Blink == sb.Blink &&
               sa.Amplitude == sb.Amplitude &&
               sa.DurationScale == sb.DurationScale;
    }

    /// <summary>Define a reusable custom expression derived from a built-in or custom face.</summary>
    public static BloubExpression Define(ExpressionOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var @base = (options.From ?? Default).Resolve();
        var inherited = StyleOf(@base);

        double? durationScale = options.Motion?.DurationScale ?? inherited.DurationScale;
        double? amplitude = options.Motion?.Amplitude ?? inherited.Amplitude;
        if (durationScale is { } ds) BloubMath.CheckNumber(ds, nameof(MotionStyle.DurationScale), double.Epsilon);
        if (amplitude is { } amp) BloubMath.CheckNumber(amp, nameof(MotionStyle.Amplitude), 0.0);

        var gaze = options.Gaze is { } gp ? PatchGaze(@base.Gaze, gp) : @base.Gaze;
        var left = PatchEye(PatchEye(@base.LeftEye, options.Both), options.Left);
        var right = PatchEye(PatchEye(@base.RightEye, options.Both), options.Right);
        double gap = BloubMath.CheckNumber(options.Gap ?? @base.Gap, nameof(options.Gap), double.Epsilon, BloubConstants.MaxEyeGap);

        var style = new ExpressionStyle(inherited.Preset, durationScale, amplitude, options.Blink ?? inherited.Blink);
        return new BloubExpression(null, options.Name ?? "custom", gaze, gap, left, right, style);
    }

    /// <summary>Resolve a resting expression for headless use at a fixed logical pixel size.</summary>
    public static Face ExpressionAt(ExpressionValue expression, ViewValue view, double size)
    {
        BloubMath.CheckNumber(size, nameof(size), double.Epsilon);
        return FaceGeometry.OpticalFace(view.Apply(expression.Resolve()), size);
    }
}
