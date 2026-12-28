using System;

namespace AwA.Bloub;

internal static class BuiltInStates
{
    public static readonly Clip Idle = new(
        id: "idle",
        duration: 7.6,
        morph: 0.3,
        poster: 0.0,
        follow: true,
        poseHandler: (_, frame) =>
        {
            const double firstBlink = 0.157;
            const double secondBlink = 0.205;
            double breath = 0.62 * frame.Wave(0, 2) + 0.38 * frame.Wave(0, 3);
            double drift = frame.Bump(0.12, 0.19, 0.337, 0.43) - frame.Bump(0.635, 0.68, 0.81, 0.93);

            frame.Move(new MovementInput
            {
                X = 0.012 * drift,
                Turn = 0.93 * drift,
                Squash = -0.019 * breath,
                Ground = 1.0,
            });
            frame.Aim(
                frame.Gaze.Yaw + 4.5 * drift * frame.Look.Wander,
                frame.Gaze.Pitch + 1.7 * breath * frame.Look.Wander);
            frame.Shut(
                frame.Blink(1.86 + frame.IdleOffset, firstBlink) +
                frame.Blink(5.93 - frame.IdleOffset, secondBlink));
        });

    public static readonly Clip Listen = new(
        id: "listen",
        duration: 4.8,
        morph: 0.26,
        poster: 0.55,
        poseHandler: (_, frame) =>
        {
            const double blinkDuration = 0.148;
            double preview =
                0.74 * frame.Bump(0.04, 0.142, 0.22, 0.38) +
                frame.Bump(0.43, 0.48, 0.65, 0.78) +
                0.61 * frame.Bump(0.79, 0.836, 0.86, 0.98);
            double volume = BloubMath.Lerp(preview, frame.Level ?? 0.0, frame.Input);
            double breath = frame.Wave(0, 2);

            frame.Aim(-4.5 + -3.5 * volume, 1.0 + 0.95 * breath, 0.96, 1.5);
            frame.LiftEyes(0.42 + 0.31 * volume);
            frame.Move(new MovementInput
            {
                X = -0.043 + -0.037 * volume,
                Y = 0.009 * volume,
                Turn = -5.1 + -3.6 * volume,
                Squash = 0.024 * volume - 0.013 * breath,
                Scale = 1.054 + 0.032 * volume,
            });
            frame.Shut(frame.Blink(1.94, blinkDuration) * (1.0 - volume));
        });

    public static readonly Clip Think = new(
        id: "think",
        duration: 5.6,
        morph: 0.32,
        poster: 0.57,
        poseHandler: (_, frame) =>
        {
            const double firstBlink = 0.172;
            const double secondBlink = 0.163;
            double gaze = frame.Bump(0.31, 0.394, 0.675, 0.797);
            double head = frame.Bump(0.325, 0.459, 0.691, 0.867);
            double dip = frame.Bump(0.47, 0.61, 0.69, 0.755);
            double breath = frame.Wave(0.05, 2);

            frame.Aim(
                -21.0 + 40.0 * gaze,
                24.0 + 3.0 * breath - 6.0 * dip,
                0.94,
                -3.0 + 6.0 * gaze);
            frame.Move(new MovementInput
            {
                X = -0.05 + 0.094 * head,
                Y = -0.036 * breath,
                Turn = -6.2 + 13.4 * head,
                Squash = -0.012 * breath,
            });
            frame.Shut(frame.Blink(1.69, firstBlink) + frame.Blink(4.34, secondBlink));
        });

    public static readonly Clip Work = new(
        id: "work",
        duration: 3.2,
        morph: 0.36,
        poster: 0.315,
        poseHandler: (progress, frame) =>
        {
            const double blinkDuration = 0.145;
            double firstLine =
                0.54 * BloubMath.Ease(progress, 0.085, 0.165) +
                0.46 * BloubMath.Ease(progress, 0.241, 0.321) -
                BloubMath.Ease(progress, 0.376, 0.444);
            double secondLine =
                0.63 * BloubMath.Ease(progress, 0.524, 0.594) +
                0.29 * BloubMath.Ease(progress, 0.684, 0.747) -
                0.92 * BloubMath.Ease(progress, 0.809, 0.886);
            double lineDrop = frame.Bump(0.38, 0.457, 0.783, 0.864);
            double scan = frame.Bump(0.109, 0.35, 0.36, 0.526) + frame.Bump(0.53, 0.756, 0.8, 0.967);

            frame.Aim(-18.0 + 36.0 * (firstLine + secondLine), -13.0 - 8.0 * lineDrop, 0.96, 0.0);
            frame.Move(new MovementInput
            {
                X = -0.032 + 0.075 * scan,
                Y = 0.011 * lineDrop,
                Turn = -1.8 + 3.9 * scan,
                Squash = 0.047 + 0.022 * lineDrop,
                Ground = 1.0,
            });
            frame.Shut(frame.Blink(2.96, blinkDuration));
        });

    public static readonly Clip Speak = new(
        id: "speak",
        duration: 5.2,
        morph: 0.32,
        poster: 0.18,
        poseHandler: (_, frame) =>
        {
            const double previewBlinkDuration = 0.196;
            const double liveBlinkDuration = 0.18;
            const double livePeriod = 6.4;
            double level = frame.Level ?? 0.0;
            double opening = BloubMath.Lerp(frame.Bump(0.0, 0.138, 0.188, 0.417), level, frame.Input);
            double ending = (1.0 - frame.Input) * frame.Bump(0.456, 0.612, 0.708, 0.963);
            frame.Aim(2.2 * opening - 1.5 * ending, 2.0 + 4.0 * opening - 2.6 * ending, 0.94, 0.0);
            frame.LiftEyes(0.21 * opening + 0.09 * ending);

            double previewBlink = frame.Blink(2.28, previewBlinkDuration);
            double liveBlink = (1.0 - level) * frame.Blink(4.02, liveBlinkDuration, livePeriod);
            frame.Shut(BloubMath.Lerp(previewBlink, liveBlink, frame.Input));

            double presence = BloubMath.Lerp(frame.Bump(0.0, 0.13, 0.81, 1.0), level, frame.Input);
            double first = BloubMath.Lerp(frame.Bump(0.016, 0.166, 0.21, 0.455), level, frame.Input);
            double second = (1.0 - frame.Input) * frame.Bump(0.472, 0.648, 0.721, 0.974);
            frame.Move(new MovementInput
            {
                X = 0.032 * first + 0.008 * second,
                Turn = 0.46 * presence + 1.55 * first + 0.42 * second,
                Squash = -0.009 * first - 0.005 * second,
                Scale = 1.0 + 0.009 * presence + 0.017 * first + 0.012 * second,
                Ground = 1.0,
            });
        });

    public static readonly Clip Sleep = new(
        id: "sleep",
        duration: 4.4,
        morph: 0.46,
        poster: 0.2,
        allowActions: false,
        poseHandler: (progress, frame) =>
        {
            const double inhale = 0.415;
            double breath = BloubMath.Ease(progress, 0.0, inhale) - BloubMath.Ease(progress, inhale, 1.0);
            double sway = Math.Sin(BloubConstants.Tau * progress);

            frame.Rest();
            frame.Aim(-4.0, -13.0 + 1.5 * breath, 1.0, 1.0);
            frame.Move(new MovementInput
            {
                X = -0.044,
                Turn = -9.5 + 1.4 * sway,
                Squash = 0.142 - 0.059 * breath,
                Ground = 1.0,
            });
        });
}
