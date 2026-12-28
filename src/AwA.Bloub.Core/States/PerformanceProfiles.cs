using System;

namespace AwA.Bloub;

internal readonly record struct PerformanceProfile(
    BloubExpressionId Expression,
    BlinkSelector? Blink,
    double Gain,
    double Time);

internal static class PerformanceProfiles
{
    private const double SoftGain = 0.68;
    private const double SoftTime = 1.08;

    private readonly record struct PresetProfile(double Time, double Energy, string[] Soft);

    private static readonly PresetProfile[] s_profiles =
    [
        /* Natural  */ new(1.00, 1.00, []),
        /* Focus    */ new(0.81, 0.84, ["startle", "hop"]),
        /* Curious  */ new(1.08, 1.11, ["hop"]),
        /* Unsure   */ new(1.09, 0.88, ["work", "startle", "stretch"]),
        /* Smile    */ new(0.96, 0.96, ["think", "shake", "startle", "wink", "stretch"]),
        /* Surprise */ new(0.90, 0.90, ["idle", "think", "speak", "nod", "shake", "laugh"]),
        /* Concern  */ new(1.18, 0.78, ["work", "startle", "laugh"]),
        /* Firm     */ new(0.94, 0.91, []),
        /* Drowsy   */ new(1.24, 0.76, ["nod", "tilt"]),
    ];

    public static PerformanceProfile For(Face face, string id, bool loop, bool adapt = true)
    {
        var style = BloubExpressions.StyleOf(face);
        var expr = style.Preset;
        var profile = s_profiles[(int)expr];
        bool soft = false;
        for (int i = 0; i < profile.Soft.Length; i++)
        {
            if (string.Equals(profile.Soft[i], id, StringComparison.Ordinal))
            {
                soft = true;
                break;
            }
        }
        double gain = !adapt ? 1.0 : (loop ? 1.0 : (style.Amplitude ?? profile.Energy)) * (soft ? SoftGain : 1.0);
        double time = (loop || !adapt) ? 1.0 : (style.DurationScale ?? profile.Time) * (soft ? SoftTime : 1.0);
        return new PerformanceProfile(expr, style.Blink, gain, time);
    }
}
