using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace AwA.Bloub;

/// <summary>Shape outline and eye clearance geometry in reference circle radius units.</summary>
public class ShapeGeometry
{
    public required IReadOnlyList<double> Radii { get; init; }
    public double Zoom { get; init; } = 1.0;
    public double ShiftY { get; init; }
    public double FaceY { get; init; }
    public double TravelX { get; init; } = BloubConstants.StandardTravelX;
    public double TravelY { get; init; } = BloubConstants.StandardTravelY;
    public IReadOnlyList<double>? SafeRadii { get; init; }
}

/// <summary>Validated and normalized 512-sample shape geometry.</summary>
public sealed class FittedShape
{
    public double[] Radii { get; }
    public double[] SafeRadii { get; }
    public double Zoom { get; }
    public double ShiftY { get; }
    public double FaceY { get; }
    public double TravelX { get; }
    public double TravelY { get; }

    internal FittedShape(
        double[] radii,
        double[] safeRadii,
        double zoom,
        double shiftY,
        double faceY,
        double travelX,
        double travelY)
    {
        Radii = radii;
        SafeRadii = safeRadii;
        Zoom = zoom;
        ShiftY = shiftY;
        FaceY = faceY;
        TravelX = travelX;
        TravelY = travelY;
    }
}

internal static class ShapeProfiles
{
    private const int TargetSampleCount = 740;
    private const int MinStepsPerSegment = 10;
    private const double EyeClearance = 20.2;
    private static readonly double NormalizedClearance = CurvesAndPath.RoundSample(EyeClearance / BloubConstants.DesignRadius);

    private static readonly ConditionalWeakTable<ShapeGeometry, FittedShape> s_fittedCache = new();

    private static double EyeLimit(double along, double across, double clearance)
    {
        if (along <= 0.0 || Math.Abs(across) >= clearance)
        {
            return double.PositiveInfinity;
        }
        return along - Math.Sqrt(clearance * clearance - across * across);
    }

    public static (double[] Radii, double[] SafeRadii) PathProfile(string path, bool unitCircle)
    {
        var controls = CurvesAndPath.PathControls(path);
        int segments = (controls.Count - 1) / 3;
        int steps = Math.Max(MinStepsPerSegment, (int)Math.Ceiling(TargetSampleCount / (double)segments));
        var points = new BloubPoint[segments * steps];
        CurvesAndPath.SampleCubics(CollectionsMarshal.AsSpan(controls), steps, points);
        var radii = new double[BloubConstants.RadialSamples];
        var safeRadii = new double[BloubConstants.RadialSamples];

        for (int a = 0; a < BloubConstants.RadialSamples; a++)
        {
            double angle = SilhouetteGeometry.SampleAngles[a];
            double dx = Math.Cos(angle);
            double dy = Math.Sin(angle);
            double radius = 0.0;
            double safe = double.PositiveInfinity;

            for (int i = 0; i < points.Length; i++)
            {
                var cur = points[i];
                var next = points[(i + 1) % points.Length];
                double along = cur.X * dx + cur.Y * dy;
                double across = cur.X * dy - cur.Y * dx;
                double nextAcross = next.X * dy - next.Y * dx;
                if (across * nextAcross <= 0.0 && across != nextAcross)
                {
                    double t = across / (across - nextAcross);
                    radius = Math.Max(radius, along + t * ((next.X - cur.X) * dx + (next.Y - cur.Y) * dy));
                }
                safe = Math.Min(safe, EyeLimit(along, across, EyeClearance));
            }

            radii[a] = unitCircle ? 1.0 : CurvesAndPath.RoundSample(radius / BloubConstants.DesignRadius);
            safeRadii[a] = CurvesAndPath.RoundSample(safe / BloubConstants.DesignRadius);
        }

        return (radii, safeRadii);
    }

    private static double[] Resample(IReadOnlyList<double> radii)
    {
        if (radii.Count == BloubConstants.RadialSamples)
        {
            var copy = new double[BloubConstants.RadialSamples];
            for (int i = 0; i < copy.Length; i++) copy[i] = radii[i];
            return copy;
        }
        var raw = new double[radii.Count];
        for (int i = 0; i < raw.Length; i++) raw[i] = radii[i];
        var resampled = new double[BloubConstants.RadialSamples];
        for (int i = 0; i < resampled.Length; i++)
        {
            resampled[i] = SilhouetteGeometry.RadiusAt(raw, SilhouetteGeometry.SampleAngles[i]);
        }
        return resampled;
    }

    public static (double[] Radii, double[] SafeRadii) RadialProfile(IReadOnlyList<double> radii, IReadOnlyList<double>? clearance)
    {
        var samples = Resample(radii);
        bool hasPositive = false;
        for (int i = 0; i < samples.Length; i++)
        {
            if (samples[i] > 0.0) { hasPositive = true; break; }
        }
        if (!hasPositive)
        {
            throw new ArgumentOutOfRangeException(nameof(radii), "Shape must have a positive radius after resampling.");
        }
        if (clearance is not null)
        {
            return (samples, Resample(clearance));
        }

        var points = new BloubPoint[samples.Length];
        for (int i = 0; i < samples.Length; i++)
        {
            double angle = SilhouetteGeometry.SampleAngles[i];
            points[i] = new BloubPoint(samples[i] * Math.Cos(angle), samples[i] * Math.Sin(angle));
        }

        var safeRadii = new double[samples.Length];
        for (int i = 0; i < samples.Length; i++)
        {
            double angle = SilhouetteGeometry.SampleAngles[i];
            double dx = Math.Cos(angle);
            double dy = Math.Sin(angle);
            double safe = samples[i];
            for (int j = 0; j < points.Length; j++)
            {
                double along = points[j].X * dx + points[j].Y * dy;
                double across = points[j].X * dy - points[j].Y * dx;
                safe = Math.Min(safe, EyeLimit(along, across, NormalizedClearance));
            }
            safeRadii[i] = Math.Max(0.0, safe);
        }

        return (samples, safeRadii);
    }

    private static void ValidateRadii(string name, IReadOnlyList<double> values)
    {
        if (values is null) throw new ArgumentNullException(name);
        if (values.Count == 0) throw new ArgumentOutOfRangeException(name, $"{name} must contain at least one radius.");
        for (int i = 0; i < values.Count; i++)
        {
            double v = values[i];
            if (!double.IsFinite(v) || v < 0.0)
            {
                throw new ArgumentOutOfRangeException(name, $"{name} must contain finite, nonnegative radii.");
            }
        }
    }

    public static FittedShape FitShape(ShapeGeometry shape)
    {
        if (s_fittedCache.TryGetValue(shape, out var cached))
        {
            return cached;
        }

        ValidateRadii(nameof(shape.Radii), shape.Radii);
        if (shape.SafeRadii is not null)
        {
            ValidateRadii(nameof(shape.SafeRadii), shape.SafeRadii);
        }
        if (!double.IsFinite(shape.Zoom) || shape.Zoom <= 0.0)
        {
            throw new ArgumentOutOfRangeException(nameof(shape.Zoom), "Shape must have positive finite zoom.");
        }
        if (!double.IsFinite(shape.ShiftY) || !double.IsFinite(shape.FaceY) || !double.IsFinite(shape.TravelX) || !double.IsFinite(shape.TravelY))
        {
            throw new ArgumentOutOfRangeException(nameof(shape), "Shape shiftY, faceY, and travel must be finite.");
        }

        var (radii, safeRadii) = RadialProfile(shape.Radii, shape.SafeRadii);
        var fitted = new FittedShape(radii, safeRadii, shape.Zoom, shape.ShiftY, shape.FaceY, shape.TravelX, shape.TravelY);
        s_fittedCache.AddOrUpdate(shape, fitted);
        return fitted;
    }

    public static FittedShape BlendShapes(FittedShape from, FittedShape to, double t)
    {
        if (ReferenceEquals(from, to) || t == 0.0) return from;
        if (t == 1.0) return to;
        return new FittedShape(
            SilhouetteGeometry.BlendRadii(from.Radii, to.Radii, t),
            SilhouetteGeometry.BlendRadii(from.SafeRadii, to.SafeRadii, t),
            BloubMath.Lerp(from.Zoom, to.Zoom, t),
            BloubMath.Lerp(from.ShiftY, to.ShiftY, t),
            BloubMath.Lerp(from.FaceY, to.FaceY, t),
            BloubMath.Lerp(from.TravelX, to.TravelX, t),
            BloubMath.Lerp(from.TravelY, to.TravelY, t));
    }
}
