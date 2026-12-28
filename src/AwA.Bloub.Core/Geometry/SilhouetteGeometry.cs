using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace AwA.Bloub;

internal static class SilhouetteGeometry
{
    /// <summary>Body sample angles in radians, clockwise from positive X.</summary>
    public static readonly double[] SampleAngles = CreateSampleAngles();

    private static double[] CreateSampleAngles()
    {
        var angles = new double[BloubConstants.RadialSamples];
        for (int i = 0; i < angles.Length; i++)
        {
            angles[i] = (i / (double)BloubConstants.RadialSamples) * BloubConstants.Tau;
        }
        return angles;
    }

    public static double RadiusAt(double[] radii, double angle)
    {
        double position = BloubMath.Wrap(angle / BloubConstants.Tau) * radii.Length;
        int index = (int)Math.Floor(position);
        double from = radii[index % radii.Length];
        double to = radii[(index + 1) % radii.Length];
        return BloubMath.Lerp(from, to, position - index);
    }

    public static double[] BlendRadii(double[] from, double[] to, double t)
    {
        if (ReferenceEquals(from, to) || t == 0.0) return from;
        if (t == 1.0) return to;
        var result = new double[to.Length];
        for (int i = 0; i < to.Length; i++)
        {
            result[i] = BloubMath.Lerp(from[i], to[i], t);
        }
        return result;
    }
}

internal static class CurvesAndPath
{
    private const double SampleScale = 1e12;

    public static BloubPoint[] SampleCubics(IReadOnlyList<BloubPoint> controls, int steps)
    {
        int segments = (controls.Count - 1) / 3;
        var points = new BloubPoint[segments * steps];
        int outIndex = 0;
        for (int i = 0; i < controls.Count - 1; i += 3)
        {
            var start = controls[i];
            var first = controls[i + 1];
            var second = controls[i + 2];
            var end = controls[i + 3];

            for (int j = 0; j < steps; j++)
            {
                double t = j / (double)steps;
                double u = 1.0 - t;
                double a = u * u * u;
                double b = 3.0 * t * u * u;
                double c = 3.0 * t * t * u;
                double d = t * t * t;
                points[outIndex++] = new BloubPoint(
                    a * start.X + b * first.X + c * second.X + d * end.X,
                    a * start.Y + b * first.Y + c * second.Y + d * end.Y);
            }
        }
        return points;
    }

    public static List<BloubPoint> PathControls(string path)
    {
        var sb = new StringBuilder(path.Length + 32);
        foreach (char ch in path)
        {
            if (ch is 'M' or 'C' or 'L' or 'Z')
            {
                sb.Append(' ').Append(ch).Append(' ');
            }
            else if (ch == ',')
            {
                sb.Append(' ');
            }
            else
            {
                sb.Append(ch);
            }
        }

        string[] tokens = sb.ToString().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Length < 4 || tokens[0] != "M" || tokens[^1] != "Z")
        {
            throw new FormatException("Expected a closed SVG path.");
        }

        int index = 1;
        BloubPoint NextPoint()
        {
            if (index + 1 >= tokens.Length)
            {
                throw new FormatException("Expected an SVG coordinate pair.");
            }
            double x = double.Parse(tokens[index++], CultureInfo.InvariantCulture);
            double y = double.Parse(tokens[index++], CultureInfo.InvariantCulture);
            if (!double.IsFinite(x) || !double.IsFinite(y))
            {
                throw new FormatException("Expected finite SVG coordinates.");
            }
            return new BloubPoint(x, y);
        }

        var start = NextPoint();
        var controls = new List<BloubPoint> { start };

        void LineTo(BloubPoint end)
        {
            controls.Add(controls[^1]);
            controls.Add(end);
            controls.Add(end);
        }

        while (index < tokens.Length - 1)
        {
            string cmd = tokens[index++];
            if (cmd == "C")
            {
                controls.Add(NextPoint());
                controls.Add(NextPoint());
                controls.Add(NextPoint());
            }
            else if (cmd == "L")
            {
                LineTo(NextPoint());
            }
            else
            {
                throw new FormatException($"Unsupported SVG path command: {cmd}");
            }
        }

        var last = controls[^1];
        if (last.X != start.X || last.Y != start.Y)
        {
            LineTo(start);
        }
        return controls;
    }

    public static double RoundSample(double value)
    {
        double rounded = Math.Round(value * SampleScale, MidpointRounding.AwayFromZero) / SampleScale;
        return rounded == 0.0 ? 0.0 : rounded;
    }
}
