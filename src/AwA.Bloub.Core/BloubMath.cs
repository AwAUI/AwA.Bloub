using System;
using System.Runtime.CompilerServices;

namespace AwA.Bloub;

/// <summary>Core interpolation, easing, and angular math utilities.</summary>
public static class BloubMath
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double Clamp(double value, double min = 0.0, double max = 1.0)
        => value < min ? min : (value > max ? max : value);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float Clamp(float value, float min = 0f, float max = 1f)
        => value < min ? min : (value > max ? max : value);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double Lerp(double from, double to, double t)
        => from + (to - from) * t;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float Lerp(float from, float to, float t)
        => from + (to - from) * t;

    /// <summary>Log-logistic weight for small-size optical detail. Size and midpoint are projected logical pixels.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double SizeWeight(double size, double midpoint, double slope)
        => 1.0 / (1.0 + Math.Pow(size / midpoint, slope));

    /// <summary>Wrap a value into [0, period), including negative values.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double Wrap(double value, double period = 1.0)
        => ((value % period) + period) % period;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double Ramp(double t, double start, double end)
        => Clamp((t - start) / (end - start));

    /// <summary>Quintic smootherstep with zero velocity and acceleration at both endpoints.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double Ease(double t, double start, double end)
    {
        double u = Ramp(t, start, end);
        double x = Math.Min(u, 1.0 - u);
        double rise = x * x * x * (10.0 + x * (6.0 * x - 15.0));
        return u <= 0.5 ? rise : 1.0 - rise;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float SmoothStep(float edge0, float edge1, float x)
    {
        float t = Clamp((x - edge0) / (edge1 - edge0), 0f, 1f);
        return t * t * (3f - 2f * t);
    }

    /// <summary>Rise, hold, and release within one cycle.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double Pulse(double t, double start, double peak, double release, double end)
        => Ease(t, start, peak) * (1.0 - Ease(t, release, end));

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double Radians(double degrees)
        => degrees * (Math.PI / 180.0);

    internal static double CheckNumber(double value, string name, double min = double.NegativeInfinity, double max = double.PositiveInfinity)
    {
        if (!double.IsFinite(value) || value < min || value > max)
        {
            throw new ArgumentOutOfRangeException(name, value, $"Invalid {name}.");
        }
        return value;
    }
}
