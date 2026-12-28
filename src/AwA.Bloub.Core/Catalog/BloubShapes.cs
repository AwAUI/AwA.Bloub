using System;
using System.Collections.Generic;
using System.Threading;

namespace AwA.Bloub;

/// <summary>Built-in Bloub silhouette shapes in canonical display order.</summary>
public enum BloubShapeId
{
    Circle = 0,
    Triangle = 1,
    Diamond = 2,
    Squircle = 3,
    Capsule = 4,
    Hexagon = 5,
    Pebble = 6,
    Cloud = 7,
    Droplet = 8,
    Ghost = 9,
    Spark = 10,
    Pentagon = 11,
    Octopus = 12,
    Flower = 13,
}

/// <summary>Built-in shape preset with lazy SVG contour sampling.</summary>
public sealed class BloubShape
{
    private readonly Lazy<FittedShape> _fitted;

    public BloubShapeId Id { get; }
    public string Key { get; }
    public BloubColorId Color { get; }
    public double FaceY { get; }
    public double TravelX { get; }
    public double TravelY { get; }
    public double Zoom => 1.0;
    public double ShiftY => 0.0;

    public FittedShape Fitted => _fitted.Value;
    public double[] Radii => _fitted.Value.Radii;
    public double[] SafeRadii => _fitted.Value.SafeRadii;

    internal BloubShape(BloubShapeId id, string key, BloubColorId color, string svgContour, double faceY = 0.0, double travelX = BloubConstants.StandardTravelX, double travelY = BloubConstants.StandardTravelY)
    {
        Id = id;
        Key = key;
        Color = color;
        FaceY = faceY;
        TravelX = travelX;
        TravelY = travelY;
        _fitted = new Lazy<FittedShape>(() =>
        {
            var (radii, safe) = ShapeProfiles.PathProfile(svgContour, id == BloubShapeId.Circle);
            return new FittedShape(radii, safe, 1.0, 0.0, faceY, travelX, travelY);
        }, LazyThreadSafetyMode.ExecutionAndPublication);
    }
}

/// <summary>Options for <see cref="BloubShapes.Define"/>.</summary>
public sealed class ShapeOptions
{
    public string? Name { get; init; }
    public IReadOnlyList<double>? Radii { get; init; }
    public Func<double, double>? Radius { get; init; }
    public IReadOnlyList<double>? SafeRadii { get; init; }
    public ColorValue? Color { get; init; }
    public double Zoom { get; init; } = 1.0;
    public double ShiftY { get; init; }
    public double FaceY { get; init; }
    public double TravelX { get; init; } = BloubConstants.StandardTravelX;
    public double TravelY { get; init; } = BloubConstants.StandardTravelY;
}

/// <summary>User-defined custom silhouette shape.</summary>
public sealed class CustomShape
{
    public string Name { get; }
    public ColorValue Color { get; }
    public FittedShape Fitted { get; }

    internal CustomShape(string name, ColorValue color, FittedShape fitted)
    {
        Name = name;
        Color = color;
        Fitted = fitted;
    }
}

/// <summary>Shape selection accepting a built-in <see cref="BloubShapeId"/>, shape key string, <see cref="CustomShape"/>, or <see cref="ShapeGeometry"/>.</summary>
public readonly struct ShapeValue : IEquatable<ShapeValue>
{
    private readonly BloubShapeId? _id;
    private readonly string? _key;
    private readonly CustomShape? _custom;
    private readonly ShapeGeometry? _geometry;

    public ShapeValue(BloubShapeId id) { _id = id; _key = null; _custom = null; _geometry = null; }
    public ShapeValue(string key) { _id = null; _key = key; _custom = null; _geometry = null; }
    public ShapeValue(CustomShape custom) { _id = null; _key = null; _custom = custom; _geometry = null; }
    public ShapeValue(ShapeGeometry geometry) { _id = null; _key = null; _custom = null; _geometry = geometry; }

    public bool IsDefault => _id is null && _key is null && _custom is null && _geometry is null;

    public static implicit operator ShapeValue(BloubShapeId id) => new(id);
    public static implicit operator ShapeValue(string key) => new(key);
    public static implicit operator ShapeValue(CustomShape custom) => new(custom);
    public static implicit operator ShapeValue(ShapeGeometry geometry) => new(geometry);

    internal (FittedShape Shape, ColorValue DefaultColor) Resolve()
    {
        if (_id is { } id)
        {
            var preset = BloubShapes.Get(id);
            return (preset.Fitted, preset.Color);
        }
        if (_key is not null)
        {
            var preset = BloubShapes.Find(_key) ?? throw new ArgumentException($"Invalid shape '{_key}'.");
            return (preset.Fitted, preset.Color);
        }
        if (_custom is not null)
        {
            return (_custom.Fitted, _custom.Color);
        }
        if (_geometry is not null)
        {
            return (ShapeProfiles.FitShape(_geometry), BloubColors.Default);
        }
        var def = BloubShapes.Get(BloubShapes.Default);
        return (def.Fitted, def.Color);
    }

    public bool Equals(ShapeValue other)
        => _id == other._id && string.Equals(_key, other._key, StringComparison.Ordinal) &&
           ReferenceEquals(_custom, other._custom) && ReferenceEquals(_geometry, other._geometry);

    public override bool Equals(object? obj) => obj is ShapeValue other && Equals(other);
    public override int GetHashCode() => HashCode.Combine(_id, _key, _custom, _geometry);
    public static bool operator ==(ShapeValue left, ShapeValue right) => left.Equals(right);
    public static bool operator !=(ShapeValue left, ShapeValue right) => !left.Equals(right);
}

/// <summary>Built-in Bloub shapes and custom shape authoring.</summary>
public static class BloubShapes
{
    public const BloubShapeId Default = BloubShapeId.Circle;

    public static readonly IReadOnlyList<BloubShape> All =
    [
        new(BloubShapeId.Circle, "circle", BloubColors.Default, BloubContours.Circle),
        new(BloubShapeId.Triangle, "triangle", BloubColorId.Orange, BloubContours.Triangle, 0.09, 0.51, 0.51),
        new(BloubShapeId.Diamond, "diamond", BloubColorId.Green, BloubContours.Diamond, 0.0, 0.64, 0.57),
        new(BloubShapeId.Squircle, "squircle", BloubColorId.Purple, BloubContours.Squircle),
        new(BloubShapeId.Capsule, "capsule", BloubColorId.Pink, BloubContours.Capsule, 0.0, 0.74, 0.52),
        new(BloubShapeId.Hexagon, "hexagon", BloubColorId.Turquoise, BloubContours.Hexagon),
        new(BloubShapeId.Pebble, "pebble", BloubColorId.Brown, BloubContours.Pebble),
        new(BloubShapeId.Cloud, "cloud", BloubColorId.Blue, BloubContours.Cloud, 0.0, 0.67, 0.61),
        new(BloubShapeId.Droplet, "droplet", BloubColorId.Turquoise, BloubContours.Droplet, 0.06, 0.57, 0.53),
        new(BloubShapeId.Ghost, "ghost", BloubColorId.Purple, BloubContours.Ghost, -0.05, 0.67, 0.64),
        new(BloubShapeId.Spark, "spark", BloubColorId.Red, BloubContours.Spark, 0.0, 0.45, 0.41),
        new(BloubShapeId.Pentagon, "pentagon", BloubColorId.Pink, BloubContours.Pentagon, 0.04, 0.69, 0.63),
        new(BloubShapeId.Octopus, "octopus", BloubColorId.Orange, BloubContours.Octopus, -0.06, 0.61, 0.62),
        new(BloubShapeId.Flower, "flower", BloubColorId.Amber, BloubContours.Flower, 0.01, 0.40, 0.35),
    ];

    private static readonly Dictionary<string, BloubShape> s_byKey = BuildLookup();

    private static Dictionary<string, BloubShape> BuildLookup()
    {
        var map = new Dictionary<string, BloubShape>(StringComparer.OrdinalIgnoreCase);
        foreach (var s in All) map[s.Key] = s;
        return map;
    }

    public static BloubShape Get(BloubShapeId id)
    {
        int idx = (int)id;
        if ((uint)idx >= (uint)All.Count)
        {
            throw new ArgumentOutOfRangeException(nameof(id), id, "Unknown shape id.");
        }
        return All[idx];
    }

    public static BloubShape? Find(string key) => s_byKey.TryGetValue(key, out var shape) ? shape : null;

    /// <summary>Define a reusable custom shape from either explicit radii or an angular function <c>radius(angle)</c>.</summary>
    public static CustomShape Define(ShapeOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if ((options.Radius is null) == (options.Radii is null))
        {
            throw new ArgumentException("Provide either Radii or Radius(angle), but not both.");
        }

        var color = options.Color ?? BloubColors.Default;
        // Validate color eagerly
        _ = BloubColors.Resolve(color, BloubTheme.Light);

        IReadOnlyList<double> rawRadii;
        if (options.Radius is not null)
        {
            var sampled = new double[BloubConstants.RadialSamples];
            for (int i = 0; i < sampled.Length; i++)
            {
                sampled[i] = options.Radius(SilhouetteGeometry.SampleAngles[i]);
            }
            rawRadii = sampled;
        }
        else
        {
            rawRadii = options.Radii!;
        }

        var fitted = ShapeProfiles.FitShape(new ShapeGeometry
        {
            Radii = rawRadii,
            SafeRadii = options.SafeRadii,
            Zoom = options.Zoom,
            ShiftY = options.ShiftY,
            FaceY = options.FaceY,
            TravelX = options.TravelX,
            TravelY = options.TravelY,
        });
        return new CustomShape(options.Name ?? "custom", color, fitted);
    }
}
