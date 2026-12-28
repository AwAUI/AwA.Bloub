namespace AwA.Bloub;

/// <summary>Gaze applied on top of the resting face.</summary>
public readonly record struct Look(
    double Yaw = 0.0,
    double Pitch = 0.0,
    double Mix = 0.0,
    double Spin = 0.0,
    double Wander = 1.0,
    double Blink = 1.0)
{
    public static readonly Look Natural = new(0.0, 0.0, 0.0, 0.0, 1.0, 1.0);
}

internal static class GazeLook
{
    private const double MaxYaw = 21.0;
    private const double MaxPitch = 15.0;
    private const double FollowWander = 0.07;

    public static Look LookToward(double x, double y, double strength)
    {
        if (strength == 0.0) return Look.Natural;
        return new Look(
            Yaw: (x / strength) * MaxYaw,
            Pitch: (y / strength) * -MaxPitch,
            Mix: strength,
            Spin: 0.0,
            Wander: BloubMath.Lerp(1.0, FollowWander, strength),
            Blink: 1.0);
    }

    public static HeadGaze DirectGaze(in HeadGaze gaze, in Look look)
        => new(
            BloubMath.Lerp(gaze.Yaw, look.Yaw, look.Mix) - look.Spin,
            BloubMath.Lerp(gaze.Pitch, look.Pitch, look.Mix),
            gaze.Roll);
}
