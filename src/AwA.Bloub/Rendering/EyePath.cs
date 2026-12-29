using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace AwA.Bloub.Rendering;

/// <summary>Projects four eye edges at a time. Prepared once before drawing the rows of an eye.</summary>
internal sealed class EyePath(bool fullContour = false)
{
    // Matrix samples individual diodes against all 80 edges. Plush uses a
    // coarser outline for its softer eyes.
    private readonly int _step = fullContour ? 1 : 2;
    private const int Lanes = 4;
    private readonly Edges[] _groups = ShaderMath.UseVectorMath
        ? new Edges[(BloubConstants.MaxPathPoints - 1) / (fullContour ? Lanes : 2 * Lanes) + 1] : [];
    private readonly float[] _scalarX = ShaderMath.UseVectorMath ? [] : new float[BloubConstants.MaxPathPoints];
    private readonly float[] _scalarY = ShaderMath.UseVectorMath ? [] : new float[BloubConstants.MaxPathPoints];
    private int _groupCount, _scalarCount;

    private struct Edges
    {
        public Vector4 X, Y, EndY, Dx, Dy, LengthSquared;
        public float MinX, MaxX, MinY, MaxY;
    }

    public float MinX { get; private set; }
    public float MaxX { get; private set; }
    public float MinY { get; private set; }
    public float MaxY { get; private set; }

    public int Update(IReadOnlyList<BloubPoint> points, float padding)
    {
        int n = Math.Min(points.Count, BloubConstants.MaxPathPoints);
        MinX = MinY = float.PositiveInfinity;
        MaxX = MaxY = float.NegativeInfinity;
        if (n < 3)
        {
            _groupCount = _scalarCount = 0;
            return 0;
        }

        for (int i = 0; i < n; i++)
        {
            var point = points[i];
            float x = (float)point.X;
            float y = (float)point.Y;
            if (!ShaderMath.UseVectorMath)
            {
                _scalarX[i] = x;
                _scalarY[i] = y;
            }
            if (x < MinX) MinX = x;
            if (x > MaxX) MaxX = x;
            if (y < MinY) MinY = y;
            if (y > MaxY) MaxY = y;
        }
        MinX -= padding; MaxX += padding; MinY -= padding; MaxY += padding;
        if (!ShaderMath.UseVectorMath)
        {
            _scalarCount = n;
            return n;
        }

        int pointsPerGroup = _step * Lanes;
        _groupCount = (n + pointsPerGroup - 1) / pointsPerGroup;
        var last = points[(n - 1) / _step * _step];
        for (int j = 0; j < _groupCount; j++)
        {
            ref var edges = ref _groups[j];
            edges.MinX = edges.MaxX = (float)last.X;
            edges.MinY = edges.MaxY = (float)last.Y;
            for (int k = 0; k < Lanes; k++)
            {
                int i = j * pointsPerGroup + k * _step;
                // An incomplete group repeats its endpoint, adding no ray crossings.
                var next = i < n ? points[i] : last;
                edges.X[k] = (float)last.X;
                edges.Y[k] = (float)last.Y;
                edges.EndY[k] = (float)next.Y;
                edges.Dx[k] = (float)next.X - (float)last.X;
                edges.Dy[k] = (float)next.Y - (float)last.Y;
                edges.MinX = MathF.Min(edges.MinX, (float)next.X);
                edges.MinY = MathF.Min(edges.MinY, (float)next.Y);
                edges.MaxX = MathF.Max(edges.MaxX, (float)next.X);
                edges.MaxY = MathF.Max(edges.MaxY, (float)next.Y);
                last = next;
            }
            edges.LengthSquared = Vector4.MaxNative(edges.Dx * edges.Dx + edges.Dy * edges.Dy, new Vector4(ShaderMath.MinEdgeSquared));
        }
        return n;
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    public float Distance(float x, float y, out float nx, out float ny)
    {
        if (!ShaderMath.UseVectorMath)
            return ShaderMath.DistanceToPath(_scalarX, _scalarY, _scalarCount, x, y, out nx, out ny, _step);

        var qx = new Vector4(x);
        var qy = new Vector4(y);
        var nearest = new Vector4(1e8f);
        var group = Vector4.Zero;
        var dx = Vector4.Zero;
        var dy = Vector4.Zero;
        var parity = Vector4.Zero;
        for (int i = 0; i < _groupCount; i++)
        {
            ref readonly var e = ref _groups[i];
            // A group outside the ray cannot change parity. Any one lane
            // provides a conservative upper bound on the best distance.
            float gapY = MathF.Max(e.MinY - y, y - e.MaxY);
            if (gapY > 0 || x > e.MaxX)
            {
                float gapX = MathF.Max(0, MathF.Max(e.MinX - x, x - e.MaxX));
                gapY = MathF.Max(0, gapY);
                if (gapX * gapX + gapY * gapY > nearest.X) continue;
            }
            Vector4 vx = qx - e.X;
            Vector4 vy = qy - e.Y;
            Vector4 t = Vector4.ClampNative((vx * e.Dx + vy * e.Dy) / e.LengthSquared, Vector4.Zero, Vector4.One);
            Vector4 ox = vx - e.Dx * t;
            Vector4 oy = vy - e.Dy * t;
            Vector4 sq = ox * ox + oy * oy;
            var closer = Vector4.LessThan(sq, nearest);
            nearest = Vector4.ConditionalSelect(closer, sq, nearest);
            dx = Vector4.ConditionalSelect(closer, ox, dx);
            dy = Vector4.ConditionalSelect(closer, oy, dy);
            group = Vector4.ConditionalSelect(closer, new Vector4(i), group);

            // The horizontal ray is inside the path for an odd number of crossings.
            var crosses = Vector4.GreaterThan(e.Y, qy) ^ Vector4.GreaterThan(e.EndY, qy);
            if (crosses != Vector4.Zero) parity ^= crosses & Vector4.LessThan(vx, e.Dx * vy / e.Dy);
        }

        // Preserve the original path order when two edges are equally close.
        int best = 0;
        for (int k = 1; k < Lanes; k++)
        {
            if (nearest[k] < nearest[best] || (nearest[k] == nearest[best] && group[k] < group[best])) best = k;
        }
        float distance = MathF.Sqrt(nearest[best]);
        if (distance > ShaderMath.MinNormalLength)
        {
            float inv = 1f / distance;
            nx = dx[best] * inv;
            ny = dy[best] * inv;
        }
        else
        {
            nx = 1f;
            ny = 0f;
        }
        bool inside = (BitOperations.PopCount(parity.ExtractMostSignificantBits()) & 1) != 0;
        return inside ? -distance : distance;
    }
}
