using System;
using System.Collections.Generic;

namespace AwA.Bloub;

/// <summary>Display-space red, green, and blue components in [0, 1].</summary>
public readonly record struct Rgb(double R, double G, double B)
{
    public float Rf => (float)R;
    public float Gf => (float)G;
    public float Bf => (float)B;
}

/// <summary>Resolved body and eye display-space colors for a theme.</summary>
public readonly record struct AvatarColors(Rgb Body, Rgb Eyes);

/// <summary>2D point in reference circle radius units (positive X right, positive Y down).</summary>
public readonly record struct BloubPoint(double X, double Y);

/// <summary>2×2 local projection matrix (column-major: [a, b, c, d]).</summary>
public readonly record struct Matrix2D(double A, double B, double C, double D);

/// <summary>Body outline sampled at equal angular intervals clockwise from the positive X axis.</summary>
public readonly record struct Silhouette(double[] Radii);

/// <summary>Translation in reference radii, unitless scale, and clockwise rotation in radians.</summary>
public readonly record struct Transform(double X, double Y, double ScaleX, double ScaleY, double Roll);

/// <summary>Projected eye center, dimensions, local basis, and outline points in body space.</summary>
public sealed class RenderedEye
{
    public double X { get; }
    public double Y { get; }
    public double Width { get; }
    public double Height { get; }
    public Matrix2D Matrix { get; }
    public IReadOnlyList<BloubPoint> Points { get; }

    public RenderedEye(double x, double y, double width, double height, Matrix2D matrix, BloubPoint[] points)
    {
        X = x;
        Y = y;
        Width = width;
        Height = height;
        Matrix = matrix;
        Points = points;
    }

    internal BloubPoint[] PointsArray => (BloubPoint[])Points;
}

/// <summary>A single sampled animation frame ready to draw by any material renderer.</summary>
public sealed class Frame
{
    public Transform Transform { get; }
    public Silhouette Body { get; }
    public IReadOnlyList<RenderedEye> Eyes { get; }

    public Frame(Transform transform, Silhouette body, RenderedEye[] eyes)
    {
        Transform = transform;
        Body = body;
        Eyes = eyes;
    }

    internal RenderedEye[] EyesArray => (RenderedEye[])Eyes;
}
