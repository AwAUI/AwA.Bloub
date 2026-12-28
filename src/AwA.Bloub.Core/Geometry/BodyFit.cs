using System;

namespace AwA.Bloub;

/// <summary>Body offsets in radii, clockwise turn in degrees, and unitless deformation weights.</summary>
public readonly record struct Stance(
    double X = 0.0,
    double Y = 0.0,
    double Turn = 0.0,
    double Squash = 0.0,
    double Scale = 1.0,
    double Ground = 0.0)
{
    public static readonly Stance Neutral = new(0.0, 0.0, 0.0, 0.0, 1.0, 0.0);
}

/// <summary>Extra pointer-driven translation in reference radii and clockwise rotation in radians.</summary>
public readonly record struct Lean(double X, double Y, double Roll);

internal static class BodyFit
{
    private const double Limit = BloubConstants.ViewExtent / 2.0 - 0.065;
    private const int FitSteps = 10;

    private static readonly (double Cos, double Sin)[] s_directions = CreateDirections();

    private static (double Cos, double Sin)[] CreateDirections()
    {
        var dirs = new (double, double)[BloubConstants.RadialSamples];
        for (int i = 0; i < dirs.Length; i++)
        {
            double a = SilhouetteGeometry.SampleAngles[i];
            dirs[i] = (Math.Cos(a), Math.Sin(a));
        }
        return dirs;
    }

    private struct FitBounds
    {
        public double Left;
        public double Right;
        public double Low;
        public double High;
        public double Lift;
        public double ScaleX;
        public double ScaleY;
        public double Foot;
    }

    private static (FitBounds Bounds, double Roll, double X, double Y) FitBody(FittedShape shape, Stance stance, Lean? lean)
    {
        if (stance.Squash <= -1.0 || stance.Scale <= 0.0 ||
            !double.IsFinite(stance.X) || !double.IsFinite(stance.Y) ||
            !double.IsFinite(stance.Turn) || !double.IsFinite(stance.Squash) ||
            !double.IsFinite(stance.Scale) || !double.IsFinite(stance.Ground))
        {
            throw new ArgumentOutOfRangeException(nameof(stance), "Expected a finite pose with positive body dimensions.");
        }

        double x = stance.X + (lean?.X ?? 0.0);
        double roll = BloubMath.Radians(stance.Turn) + (lean?.Roll ?? 0.0);
        double cos = Math.Cos(roll);
        double sin = Math.Sin(roll);
        double bodyScale = stance.Scale * shape.Zoom;
        double offset = stance.Y + shape.ShiftY + (lean?.Y ?? 0.0);
        double[] radii = shape.Radii;

        FitBounds ComputeBounds(double width)
        {
            double scaleX = bodyScale * width;
            double scaleY = bodyScale / width;
            double left = 0.0, right = 0.0, low = 0.0, high = 0.0, foot = 0.0;
            for (int i = 0; i < radii.Length; i++)
            {
                double r = radii[i];
                var (dc, ds) = s_directions[i];
                double dx = r * dc * scaleX;
                double restY = r * ds;
                double dy = restY * scaleY;
                double px = dx * cos - dy * sin;
                double py = dx * sin + dy * cos;
                if (px < left) left = px;
                if (px > right) right = px;
                if (py < low) low = py;
                if (py > high) high = py;
                if (restY > foot) foot = restY;
            }
            foot *= shape.Zoom;
            double lift = offset + (foot - high) * stance.Ground;
            return new FitBounds
            {
                Left = left,
                Right = right,
                Low = low,
                High = high,
                Lift = lift,
                ScaleX = scaleX,
                ScaleY = scaleY,
                Foot = foot,
            };
        }

        bool Overflow(in FitBounds test)
        {
            return stance.Squash < 0.0
                ? Math.Max(test.High + test.Lift, -test.Low - test.Lift) > Limit
                : Math.Max(test.Right + x, -test.Left - x) > Limit;
        }

        var fit = ComputeBounds(1.0 + stance.Squash);
        if (stance.Squash != 0.0 && Overflow(in fit))
        {
            double safe = 1.0;
            double excess = 1.0 + stance.Squash;
            for (int i = 0; i < FitSteps; i++)
            {
                double mid = (safe + excess) * 0.5;
                var test = ComputeBounds(mid);
                if (Overflow(in test))
                {
                    excess = mid;
                }
                else
                {
                    safe = mid;
                }
            }
            fit = ComputeBounds(safe);
        }

        double span = Math.Max(fit.Right - fit.Left, fit.High - fit.Low);
        if (span > 2.0 * Limit)
        {
            double shrink = (2.0 * Limit) / span;
            fit.Left *= shrink;
            fit.Right *= shrink;
            fit.Low *= shrink;
            fit.High *= shrink;
            fit.ScaleX *= shrink;
            fit.ScaleY *= shrink;
            fit.Lift = offset + (fit.Foot - fit.High) * stance.Ground;
        }

        double clampedX = BloubMath.Clamp(x, -Limit - fit.Left, Limit - fit.Right);
        double clampedY = BloubMath.Clamp(fit.Lift, -Limit - fit.Low, Limit - fit.High);
        return (fit, roll, clampedX, clampedY);
    }

    public static double FootOffset(FittedShape shape, Stance stance, Lean? lean)
    {
        var (fit, _, _, y) = FitBody(shape, stance, lean);
        return y - shape.ShiftY - (lean?.Y ?? 0.0) + (fit.High - fit.Foot);
    }

    public static Transform BodyMotion(FittedShape shape, Stance stance, Lean? lean)
    {
        var (fit, roll, x, y) = FitBody(shape, stance, lean);
        return new Transform(x, y, fit.ScaleX, fit.ScaleY, roll);
    }
}
