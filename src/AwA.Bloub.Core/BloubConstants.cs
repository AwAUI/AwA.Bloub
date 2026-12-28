using System;

namespace AwA.Bloub;

/// <summary>Shared geometric, timing, and sampling constants matching Bloub Core.</summary>
public static class BloubConstants
{
    /// <summary>Side length of the original square SVG viewBox in design units.</summary>
    public const double DesignSize = 305.0;

    /// <summary>Radius of the reference circle in design units.</summary>
    public const double DesignRadius = 100.0;

    /// <summary>Length of the shorter canvas side in reference radii.</summary>
    public const double ViewExtent = DesignSize / DesignRadius;

    /// <summary>Default horizontal eye travel in reference radii.</summary>
    public const double StandardTravelX = 0.74;

    /// <summary>Default vertical eye travel in reference radii.</summary>
    public const double StandardTravelY = 0.68;

    /// <summary>Maximum eye spacing before projection, in reference radii.</summary>
    public const double MaxEyeGap = 2.0;

    /// <summary>Time in seconds for a shape, expression, or resting gaze change.</summary>
    public const double AppearanceDuration = 0.3;

    /// <summary>Radians per full turn (2π).</summary>
    public const double Tau = Math.PI * 2.0;

    /// <summary>Number of angular radial samples around every body silhouette (power of two).</summary>
    public const int RadialSamples = 512;

    /// <summary>Maximum vertices per projected eye contour path.</summary>
    public const int MaxPathPoints = 80;

    /// <summary>Antialiasing padding in device pixels.</summary>
    public const double EdgeMarginPixels = 1.5;

    /// <summary>Default canvas side length in logical pixels.</summary>
    public const float DefaultSize = 320f;
}
