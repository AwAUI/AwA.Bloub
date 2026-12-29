using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace AwA.Bloub.Rendering;

/// <summary>Projects four eye edges at a time. Prepared once before drawing the rows of an eye.</summary>
internal sealed class EyePath
{
    // Both materials use alternating points of the 80-point outline.
    private const int Step = 2;
    private const int Lanes = 4;
    private const int PointsPerGroup = Step * Lanes;
    private readonly Edges[] _groups = ShaderMath.UseVectorMath
        ? new Edges[(BloubConstants.MaxPathPoints + PointsPerGroup - 1) / PointsPerGroup] : [];
    private readonly float[] _scalarX = ShaderMath.UseVectorMath ? [] : new float[BloubConstants.MaxPathPoints];
    private readonly float[] _scalarY = ShaderMath.UseVectorMath ? [] : new float[BloubConstants.MaxPathPoints];
    private int _groupCount, _scalarCount;

    private struct Edges
    {
        public Vector4 X, Y, EndY, Dx, Dy, LengthSquared;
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

        _groupCount = (n + PointsPerGroup - 1) / PointsPerGroup;
        var last = points[(n - 1) / Step * Step];
        for (int j = 0; j < _groupCount; j++)
        {
            ref var edges = ref _groups[j];
            for (int k = 0; k < Lanes; k++)
            {
                int i = j * PointsPerGroup + k * Step;
                // An incomplete group repeats its endpoint, adding no ray crossings.
                var next = i < n ? points[i] : last;
                edges.X[k] = (float)last.X;
                edges.Y[k] = (float)last.Y;
                edges.EndY[k] = (float)next.Y;
                edges.Dx[k] = (float)next.X - (float)last.X;
                edges.Dy[k] = (float)next.Y - (float)last.Y;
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
            return ShaderMath.DistanceToPath(_scalarX, _scalarY, _scalarCount, x, y, out nx, out ny, Step);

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
