using System;

namespace AwA.Bloub;

/// <summary>Eye dimensions in body radii before bending and projection.</summary>
public readonly record struct EyeShape(
    double Width,
    double Height,
    double Tilt = 0.0,
    double Open = 1.0,
    double Bend = 0.0,
    double Dy = 0.0,
    double Oval = 0.0);

/// <summary>Head gaze angles in degrees (positive yaw right, positive pitch up, positive roll clockwise).</summary>
public readonly record struct HeadGaze(double Yaw = 0.0, double Pitch = 0.0, double Roll = 0.0);

/// <summary>Resting or animated face configuration.</summary>
public class Face
{
    public HeadGaze Gaze { get; }
    public double Gap { get; }
    public EyeShape LeftEye { get; }
    public EyeShape RightEye { get; }

    public Face(HeadGaze gaze, double gap, EyeShape leftEye, EyeShape rightEye)
    {
        Gaze = gaze;
        Gap = gap;
        LeftEye = leftEye;
        RightEye = rightEye;
    }

    public EyeShape GetEye(int index) => index == 0 ? LeftEye : RightEye;
}

internal static class FaceGeometry
{
    private const double EyeMidSize = 80.0;
    private const double EyeSlope = 2.2;
    private const double ThinStroke = 0.185;
    private const double FullStroke = 0.4;
    private const double EyeGain = 0.24;
    private const double StrokeGain = 0.24;
    private const double MaxLidSpan = 0.5;
    private const double ArcSpan = 0.25;
    private const double ArcRise = 0.04;
    private const double ArcRelief = 0.38;
    private const double GapGain = 0.6;

    public static EyeShape Eye(double width, double height, double tilt = 0.0, double bend = 0.0, double dy = 0.0, double oval = 0.0)
        => new(width, height, tilt, 1.0, bend, dy, oval);

    public static (EyeShape Left, EyeShape Right) EyePair(double width, double height, double tilt = 0.0, double bend = 0.0, double dy = 0.0, double oval = 0.0)
        => (Eye(width, height, tilt, bend, dy, oval), Eye(width, height, -tilt, bend, dy, oval));

    public static EyeShape BlendEyes(in EyeShape from, in EyeShape to, double t)
        => new(
            BloubMath.Lerp(from.Width, to.Width, t),
            BloubMath.Lerp(from.Height, to.Height, t),
            BloubMath.Lerp(from.Tilt, to.Tilt, t),
            BloubMath.Lerp(from.Open, to.Open, t),
            BloubMath.Lerp(from.Bend, to.Bend, t),
            BloubMath.Lerp(from.Dy, to.Dy, t),
            BloubMath.Lerp(from.Oval, to.Oval, t));

    public static HeadGaze BlendGaze(in HeadGaze from, in HeadGaze to, double t)
        => new(
            BloubMath.Lerp(from.Yaw, to.Yaw, t),
            BloubMath.Lerp(from.Pitch, to.Pitch, t),
            BloubMath.Lerp(from.Roll, to.Roll, t));

    public static Face BlendFaces(Face from, Face to, double t)
        => new(
            BlendGaze(from.Gaze, to.Gaze, t),
            BloubMath.Lerp(from.Gap, to.Gap, t),
            BlendEyes(from.LeftEye, to.LeftEye, t),
            BlendEyes(from.RightEye, to.RightEye, t));

    /// <summary>Optical sizing for small projected pixel dimensions.</summary>
    public static Face OpticalFace(Face @base, double size)
    {
        double weight = BloubMath.SizeWeight(size, EyeMidSize, EyeSlope);
        double gain = weight * EyeGain;

        EyeShape Adjust(in EyeShape shape)
        {
            double width = shape.Width;
            double height = shape.Height;
            double bend = shape.Bend;
            double stroke = Math.Min(width, height);
            double extra = stroke * weight * StrokeGain * (1.0 - BloubMath.Ease(stroke, ThinStroke, FullStroke));
            double across = 1.0 - BloubMath.Ease(width - height, 0.0, MaxLidSpan);
            double scaleX = 1.0 + gain * across;
            double widened = width * scaleX + extra * across;
            double arc = BloubMath.Ease(width - height, 0.0, ArcSpan) * BloubMath.Ease(Math.Abs(bend), 0.0, ArcRise);
            double thickened = height * (1.0 + gain) + extra * (1.0 - ArcRelief * arc);
            double chord = Math.Max(0.0, width - height);
            double span = BloubMath.Lerp(widened, thickened + chord, arc);
            return shape with
            {
                Width = span,
                Height = thickened,
                Bend = bend * BloubMath.Lerp(scaleX, 1.0, arc),
            };
        }

        var left = Adjust(@base.LeftEye);
        var right = Adjust(@base.RightEye);
        double added = left.Width + right.Width - @base.LeftEye.Width - @base.RightEye.Width;
        double gap = Math.Min(BloubConstants.MaxEyeGap, @base.Gap + (GapGain * added) * 0.5);
        return new Face(@base.Gaze, gap, left, right);
    }
}

internal static class EyeGeometry
{
    private const double RoundEpsilon = 1e-5;
    private const double MinSpan = 1e-6;
    private const double MinRise = 1e-8;
    private const double EllipseThreshold = 0.999;
    private const double MaxRiseRatio = 0.91;
    private const double CurvatureLimit = 2.15;
    private const int StepsPerSegment = 10;
    private static readonly double Quarter = (4.0 / 3.0) * Math.Tan(Math.PI / 8.0);
    private static readonly double Eighth = (4.0 / 3.0) * Math.Tan(Math.PI / 16.0);

    private static void Ellipse(double rx, double ry, Span<BloubPoint> controls)
    {
        BloubPoint Anchor(double angle, double handle)
            => new(
                rx * (Math.Sin(angle) + handle * Eighth * Math.Cos(angle)),
                ry * (-Math.Cos(angle) + handle * Eighth * Math.Sin(angle)));

        controls[0] = Anchor(0.0, 0.0);
        for (int i = 0; i < 8; i++)
        {
            double start = i * (Math.PI / 4.0);
            double end = start + Math.PI / 4.0;
            controls[3 * i + 1] = Anchor(start, 1.0);
            controls[3 * i + 2] = Anchor(end, -1.0);
            controls[3 * i + 3] = Anchor(end, 0.0);
        }
    }

    private static void EyeCurve(in EyeShape eye, Span<BloubPoint> controls)
    {
        double width = eye.Width;
        double height = eye.Height;
        double bend = eye.Bend;
        double oval = eye.Oval;

        if (Math.Abs(width - height) < RoundEpsilon || oval > EllipseThreshold)
        {
            Ellipse(width * 0.5, height * 0.5, controls);
            return;
        }

        bool vertical = height > width;
        double length = Math.Max(width, height);
        double radius = Math.Min(width, height) * 0.5;
        double half = Math.Max(MinSpan, (length * 0.5 - radius) * (1.0 - oval));
        double stretch = length / (2.0 * (half + radius));
        double limit = vertical
            ? 0.0
            : Math.Min(half * MaxRiseRatio, (half * half) / (CurvatureLimit * radius));
        double rise = BloubMath.Clamp(bend, -limit, limit);
        double angle = 2.0 * Math.Atan(rise / half);
        double sin = Math.Sin(angle);
        double cos = Math.Cos(angle);
        double handle = (4.0 / 3.0) * Math.Tan(angle * 0.25);
        double mid = Math.Abs(rise) < MinRise
            ? half / 3.0
            : (handle * (half * half + rise * rise)) / (2.0 * rise);
        double outer = mid + handle * radius;
        double inner = mid - handle * radius;

        BloubPoint End(double tangent, double normal)
            => new(
                half + tangent * cos + normal * sin,
                rise * 0.5 + tangent * sin - normal * cos);

        double cap = radius * Quarter;
        ReadOnlySpan<BloubPoint> right =
        [
            new(0.0, -rise * 0.5 - radius),
            new(outer, -rise * 0.5 - radius),
            End(-outer, radius),
            End(0.0, radius),
            End(cap, radius),
            End(radius, cap),
            End(radius, 0.0),
            End(radius, -cap),
            End(cap, -radius),
            End(0.0, -radius),
            End(-inner, -radius),
            new(inner, -rise * 0.5 + radius),
            new(0.0, -rise * 0.5 + radius),
        ];

        for (int i = 0; i < right.Length; i++)
        {
            var pt = right[i];
            controls[i] = vertical ? new BloubPoint(-pt.Y, pt.X * stretch) : new BloubPoint(pt.X * stretch, pt.Y);
        }
        for (int i = right.Length - 2; i >= 0; i--)
        {
            var pt = new BloubPoint(-right[i].X, right[i].Y);
            controls[controls.Length - 1 - i] = vertical ? new BloubPoint(-pt.Y, pt.X * stretch) : new BloubPoint(pt.X * stretch, pt.Y);
        }
    }

    private readonly struct OutlineCacheEntry
    {
        public readonly double Width;
        public readonly double Height;
        public readonly double Bend;
        public readonly double Oval;
        public readonly BloubPoint[] Points;

        public OutlineCacheEntry(double width, double height, double bend, double oval, BloubPoint[] points)
        {
            Width = width; Height = height; Bend = bend; Oval = oval; Points = points;
        }
    }

    [ThreadStatic]
    private static OutlineCacheEntry[]? t_cache;
    [ThreadStatic]
    private static int t_cacheCursor;

    // The projection consumes this thread-local scratch span before asking for the next eye.
    public static ReadOnlySpan<BloubPoint> EyeOutline(in EyeShape eye)
    {
        var cache = t_cache ??= new OutlineCacheEntry[2];
        for (int i = 0; i < 2; i++)
        {
            ref readonly var entry = ref cache[i];
            if (entry.Points is not null &&
                entry.Width == eye.Width &&
                entry.Height == eye.Height &&
                entry.Bend == eye.Bend &&
                entry.Oval == eye.Oval)
            {
                return entry.Points;
            }
        }

        const int segments = 8;
        Span<BloubPoint> controls = stackalloc BloubPoint[segments * 3 + 1];
        EyeCurve(in eye, controls);
        var points = cache[t_cacheCursor].Points ?? new BloubPoint[segments * StepsPerSegment];
        CurvesAndPath.SampleCubics(controls, StepsPerSegment, points);
        cache[t_cacheCursor] = new OutlineCacheEntry(eye.Width, eye.Height, eye.Bend, eye.Oval, points);
        t_cacheCursor ^= 1;
        return points;
    }
}

internal static class EyeProjection
{
    private const double ProjectionWeight = 0.68;
    private const double FrontWeight = 1.0 - ProjectionWeight;
    private const double TangentX = 0.964;
    private const double TangentZ = 0.265;
    private const double MinGap = 0.18;
    private const double Inset = 1.0 - 1e-10;

    private static double EyeLimit(FittedShape shape, double x, double y)
    {
        // Atan2 gives [-0.5, 0.5] turns. Add one turn to keep the index positive
        // and wrap both fitted contours at the same power-of-two boundary.
        const int count = BloubConstants.RadialSamples;
        double position = (Math.Atan2(y, x) / BloubConstants.Tau + 1.0) * count;
        int index = (int)position;
        int i = index & (count - 1);
        int j = (index + 1) & (count - 1);
        double t = position - index;
        return Math.Min(
            BloubMath.Lerp(shape.SafeRadii[i], shape.SafeRadii[j], t),
            BloubMath.Lerp(shape.Radii[i], shape.Radii[j], t));
    }

    private readonly struct ProjectedEyeTemp
    {
        public readonly double Width;
        public readonly double Height;
        public readonly Matrix2D Matrix;
        public readonly BloubPoint[] Points;
        public readonly double Inner;
        public readonly double Y;

        public ProjectedEyeTemp(double width, double height, Matrix2D matrix, BloubPoint[] points, double inner, double y)
        {
            Width = width;
            Height = height;
            Matrix = matrix;
            Points = points;
            Inner = inner;
            Y = y;
        }
    }

    public static RenderedEye[] FitEyes(Face face, FittedShape shape)
    {
        var gaze = face.Gaze;
        double sy = Math.Sin(BloubMath.Radians(gaze.Yaw));
        double cy = Math.Cos(BloubMath.Radians(gaze.Yaw));
        double sp = Math.Sin(BloubMath.Radians(gaze.Pitch));
        double cp = Math.Cos(BloubMath.Radians(gaze.Pitch));
        double sr = Math.Sin(BloubMath.Radians(gaze.Roll));
        double cr = Math.Cos(BloubMath.Radians(gaze.Roll));
        double rightX = cy * cr + sy * sp * sr;
        double rightY = cp * sr;
        double downX = (sy * sp * cr - cy * sr) * ProjectionWeight;
        double downY = ProjectionWeight * cp * cr + FrontWeight;
        double gap = face.Gap;

        ProjectedEyeTemp Project(in EyeShape eye, double side)
        {
            double acrossX = ProjectionWeight * (rightX * TangentX - side * sy * cp * TangentZ) + FrontWeight * TangentX;
            double acrossY = ProjectionWeight * (rightY * TangentX + side * sp * TangentZ);
            double cos = Math.Cos(BloubMath.Radians(eye.Tilt));
            double sin = Math.Sin(BloubMath.Radians(eye.Tilt));
            double a = acrossX * cos + downX * sin;
            double b = acrossY * cos + downY * sin;
            double c = (downX * cos - acrossX * sin) * eye.Open;
            double d = (downY * cos - acrossY * sin) * eye.Open;
            if (!double.IsFinite(a + b + c + d))
            {
                throw new ArgumentOutOfRangeException(nameof(eye), "Eye transform must be finite.");
            }

            var outline = EyeGeometry.EyeOutline(in eye);
            var pts = new BloubPoint[outline.Length];
            double inner = double.NegativeInfinity;
            for (int i = 0; i < outline.Length; i++)
            {
                double ox = outline[i].X;
                double oy = outline[i].Y;
                double px = a * ox + c * oy;
                double py = b * ox + d * oy;
                if (-side * px > inner) inner = -side * px;
                pts[i] = new BloubPoint(px, py);
            }
            return new ProjectedEyeTemp(eye.Width, eye.Height, new Matrix2D(a, b, c, d), pts, inner, eye.Dy + (side * gap * rightY) * 0.5);
        }

        var left = Project(face.LeftEye, -1.0);
        var right = Project(face.RightEye, 1.0);
        double half = Math.Max(rightX * gap, left.Inner + right.Inner + MinGap) * 0.5;
        double dx = sy * cp * shape.TravelX;
        double dy = -sp * shape.TravelY;

        double size = 1.0;
        for (int side = 0; side < 2; side++)
        {
            var e = side == 0 ? left : right;
            double ex = side == 0 ? -half : half;
            var pts = e.Points;
            for (int i = 0; i < pts.Length; i++)
            {
                double x = dx + ex + pts[i].X;
                double y = shape.FaceY + dy + e.Y + pts[i].Y;
                if (!double.IsFinite(x) || !double.IsFinite(y))
                {
                    throw new ArgumentOutOfRangeException(nameof(face), "Eye coordinates must be finite.");
                }
                double limit = EyeLimit(shape, x, y);
                if (limit <= 0.0)
                {
                    return [];
                }
                double radius = Math.Sqrt(x * x + y * y);
                if (radius > 0.0)
                {
                    size = Math.Min(size, (limit * Inset) / radius);
                }
            }
        }

        if (!(size > 0.0))
        {
            return [];
        }

        var result = new RenderedEye[2];
        for (int side = 0; side < 2; side++)
        {
            var e = side == 0 ? left : right;
            double ex = side == 0 ? -half : half;
            double x = (dx + ex) * size;
            double y = (shape.FaceY + dy + e.Y) * size;
            var m = e.Matrix;
            // Project allocated these points for this eye and frame. Scale them in place
            // after checking clearance for both eyes, before publishing the frame.
            var scaledPts = e.Points;
            for (int i = 0; i < scaledPts.Length; i++)
            {
                var pt = scaledPts[i];
                scaledPts[i] = new BloubPoint(x + size * pt.X, y + size * pt.Y);
            }
            result[side] = new RenderedEye(x, y, e.Width, e.Height, new Matrix2D(m.A * size, m.B * size, m.C * size, m.D * size), scaledPts);
        }
        return result;
    }
}
