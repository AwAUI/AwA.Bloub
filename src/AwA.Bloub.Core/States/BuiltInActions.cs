using System;

namespace AwA.Bloub;

internal static class BuiltInActions
{
    public static readonly Clip Nod = new(
        id: "nod",
        duration: 0.62,
        morph: 0.235,
        handoffLimit: 0.48,
        poster: 0.38,
        loop: false,
        takeover: 0.12,
        poseHandler: (_, frame) =>
        {
            double dip = frame.Bump(0.083, 0.351, 0.412, 0.79);
            double gazeDip = frame.Bump(0.016, 0.32, 0.37, 0.74);
            double anticipation = frame.Bump(0.0, 0.105, 0.105, 0.21);
            double settle = frame.Bump(0.611, 0.786, 0.786, 1.0);

            frame.Aim(frame.Gaze.Yaw, frame.Gaze.Pitch + 4.0 * anticipation - 22.0 * gazeDip + 3.0 * settle);
            double focusDip = frame.Expression == BloubExpressionId.Focus ? 0.013 * frame.Bump(0.11, 0.33, 0.4, 0.58) : 0.0;
            double turn = frame.Expression == BloubExpressionId.Smile ? 2.1 * frame.Bump(0.06, 0.32, 0.5, 0.91) : 0.0;
            if (frame.Expression == BloubExpressionId.Drowsy)
            {
                frame.Shut(0.76 * frame.Bump(0.08, 0.36, 0.45, 0.73));
            }
            double squash = 0.114 * dip + focusDip - 0.013 * anticipation - 0.019 * settle;
            frame.Move(new MovementInput { Turn = turn, Squash = squash, Plant = true });
        });

    private static double ShakeSwing(double progress)
        => BloubMath.Pulse(progress, 0.0, 0.154, 0.154, 0.3)
         - 0.87 * BloubMath.Pulse(progress, 0.195, 0.37, 0.37, 0.508)
         + 0.51 * BloubMath.Pulse(progress, 0.366, 0.553, 0.553, 0.715)
         - 0.26 * BloubMath.Pulse(progress, 0.563, 0.748, 0.748, 0.95);

    public static readonly Clip Shake = new(
        id: "shake",
        duration: 0.96,
        morph: 0.27,
        poster: 0.155,
        loop: false,
        direction: DirectionPolicy.Same,
        takeover: 0.46,
        poseHandler: (progress, frame) =>
        {
            double head = frame.Direction * ShakeSwing(progress);
            double lead = 0.023 * Math.Sin(Math.PI * progress);
            double gaze = frame.Direction * ShakeSwing(progress + lead);
            double hold = frame.Bump(0.0, 0.14, 0.77, 1.0);

            frame.Aim(
                frame.Gaze.Yaw * (1.0 - 0.72 * hold) + 19.0 * gaze * frame.Gain,
                frame.Gaze.Pitch - 3.0 * hold + (frame.Expression == BloubExpressionId.Concern ? -6.0 * hold : 0.0),
                1.0,
                frame.Gaze.Roll * (frame.Expression == BloubExpressionId.Firm ? 1.0 - hold : 1.0));
            frame.Move(new MovementInput
            {
                X = 0.082 * head,
                Turn = 5.25 * head,
                Squash = 0.024 * hold,
                Plant = true,
            });
        });

    public static readonly Clip Tilt = new(
        id: "tilt",
        duration: 1.08,
        morph: 0.27,
        poster: 0.47,
        loop: false,
        takeover: 0.2,
        poseHandler: (_, frame) =>
        {
            double turn =
                frame.Bump(0.1, 0.338, 0.638, 0.965)
                - 0.107 * frame.Bump(0.0, 0.104, 0.104, 0.212)
                - 0.05 * frame.Bump(0.771, 0.889, 0.889, 1.0);
            double gaze = frame.Bump(0.0, 0.187, 0.731, 1.0);
            double pitch = frame.Expression == BloubExpressionId.Curious ? 9.2 : 4.8;

            frame.Aim(
                frame.Gaze.Yaw - 3.0 * gaze,
                frame.Gaze.Pitch + pitch * gaze,
                1.0,
                frame.Gaze.Roll - 3.2 * turn);
            frame.Move(new MovementInput
            {
                X = 0.104 * turn,
                Y = 0.018 * turn,
                Turn = 13.0 * turn,
                Squash = 0.021 * turn,
                Ground = 0.28,
            });
            if (frame.Expression == BloubExpressionId.Unsure)
            {
                double lift = 0.054 * frame.Bump(0.08, 0.27, 0.56, 0.94);
                frame.ChangeEyes((eye, idx) => idx == 0 ? eye with { Dy = eye.Dy - lift } : eye);
            }
        });

    public static readonly Clip Glance = new(
        id: "glance",
        duration: 0.74,
        morph: 0.305,
        poster: 0.4,
        loop: false,
        takeover: 0.33,
        direction: DirectionPolicy.Opposite,
        poseHandler: (_, frame) =>
        {
            int side = frame.Direction;
            double gaze = frame.Bump(0.0, 0.271, 0.498, 0.868);
            double turn = frame.Bump(0.1, 0.318, 0.523, 0.963) - 0.073 * frame.Bump(0.75, 0.889, 0.889, 1.0);

            frame.Aim(29.0 * side, frame.Gaze.Pitch * 0.53 + 6.0, gaze, 2.0 * side);
            frame.Move(new MovementInput
            {
                X = 0.069 * turn * side,
                Y = -0.017 * turn,
                Turn = 3.5 * turn * side,
                Squash = -0.015 * turn,
                Ground = 0.0,
            });
            if (frame.Expression == BloubExpressionId.Curious)
            {
                frame.LiftEyes(0.66 * frame.Bump(0.03, 0.16, 0.26, 0.49));
            }
        });

    public static readonly Clip Startle = new(
        id: "startle",
        duration: 0.7,
        morph: 0.29,
        poster: 0.29,
        loop: false,
        takeover: 0.76,
        protectBlink: new BlinkProtection(0.62),
        poseHandler: (_, frame) =>
        {
            double charge = frame.Bump(0.0, 0.077, 0.077, 0.163);
            double recoil = frame.Bump(0.048, 0.232, 0.406, 0.877);
            double alert = frame.Bump(0.012, 0.158, 0.507, 0.961);
            double settle = frame.Bump(0.64, 0.81, 0.81, 1.0);

            frame.Aim(8.0, 6.0, 0.63 * alert, 1.0);
            if (frame.Expression == BloubExpressionId.Smile)
            {
                frame.ChangeEyes((eye, _) => eye with
                {
                    Bend = eye.Bend * (1.0 - alert),
                    Width = eye.Width * (1.0 - 0.27 * alert),
                    Height = eye.Height + 0.204 * alert,
                    Oval = BloubMath.Lerp(eye.Oval, 1.0, alert),
                });
            }
            else
            {
                frame.LiftEyes(0.99 * alert, 0.28);
            }
            frame.Move(new MovementInput
            {
                X = -0.148 * recoil + 0.015 * settle,
                Y = -0.153 * recoil + 0.014 * charge + 0.027 * settle,
                Turn = -7.8 * recoil + 1.1 * settle,
                Squash = 0.02 * charge - 0.049 * recoil + 0.024 * settle,
                Scale = 1.0 - 0.077 * recoil,
                Ground = 0.0,
            });
            if (frame.Expression == BloubExpressionId.Surprise)
            {
                frame.Gap += 0.028 * frame.Bump(0.087, 0.18, 0.42, 0.75);
            }
        });

    public static readonly Clip Hop = new(
        id: "hop",
        duration: 0.86,
        morph: 0.21,
        poster: 0.47,
        loop: false,
        takeover: 0.82,
        poseHandler: (progress, frame) =>
        {
            const double takeoff = 0.232;
            const double airTime = 0.468;
            const double contact = 0.08;

            double coil = frame.Bump(0.0, 0.141, 0.146, 0.305);
            double push = frame.Bump(0.158, 0.322, 0.322, 0.452);
            double land = frame.Bump(0.626, 0.769, 0.769, 0.903);
            double rebound = frame.Bump(0.811, 0.909, 0.909, 1.0);

            double flight = BloubMath.Clamp((progress - takeoff) / airTime);
            double edge = Math.Min(flight, 1.0 - flight);
            double phase = edge < contact ? (edge * edge * (2.0 - edge / contact)) / contact : edge;
            double height = 4.0 * phase * (1.0 - phase);
            double rise = frame.Bump(0.05, 0.25, 0.355, 0.716);
            double stretch = frame.Bump(0.514, 0.621, 0.63, 0.767);

            frame.Aim(frame.Gaze.Yaw, frame.Gaze.Pitch + 9.0 * rise - 3.5 * land);
            frame.Move(new MovementInput
            {
                X = 0.041 * height,
                Y = -0.218 * height,
                Turn = -1.6 * coil + 4.8 * height - 1.9 * land,
                Squash = 0.119 * coil - 0.039 * push - 0.034 * stretch + 0.101 * land - 0.019 * rebound,
                Ground = 1.0 - height,
            });
            if (frame.Expression == BloubExpressionId.Smile)
            {
                double bend = 0.015 * frame.Bump(0.161, 0.355, 0.55, 0.715);
                frame.ChangeEyes((eye, _) => eye with { Bend = eye.Bend + bend });
            }
        });

    public static readonly Clip Laugh = new(
        id: "laugh",
        duration: 1.05,
        morph: 0.24,
        poster: 0.23,
        loop: false,
        takeover: 0.51,
        protectBlink: new BlinkProtection(0.8),
        poseHandler: (_, frame) =>
        {
            double grin = frame.Bump(0.0, 0.169, 0.636, 0.991);
            double first = frame.Bump(0.054, 0.222, 0.236, 0.379);
            double second = 0.67 * frame.Bump(0.339, 0.501, 0.523, 0.713);
            double beat = first + second;
            double intensity = frame.Expression == BloubExpressionId.Concern ? 0.36
                             : frame.Expression == BloubExpressionId.Firm ? 0.67
                             : 0.92;
            double smile = intensity * grin;

            frame.Shut(smile, -1, ClosureMode.Grin);
            frame.ChangeEyes((eye, _) => eye with
            {
                Width = eye.Width + 0.092 * smile,
                Height = eye.Height + 0.017 * smile,
                Bend = eye.Bend + 0.048 * smile + 0.018 * beat,
            });
            frame.Gap = BloubMath.Lerp(frame.Gap, 0.702, smile);
            frame.Aim(0.0, 9.0 + 5.0 * beat, smile, 0.0);
            frame.Move(new MovementInput
            {
                Turn = -3.8 * first + 3.0 * second,
                Squash = 0.075 * beat - 0.032 * grin,
                Plant = true,
            });
        });

    public static readonly Clip Wink = new(
        id: "wink",
        duration: 0.48,
        morph: 0.18,
        poster: 0.35,
        loop: false,
        takeover: 0.0,
        protectBlink: new BlinkProtection(1.0, 0.12),
        poseHandler: (_, frame) =>
        {
            double closure = frame.Bump(0.063, 0.263, 0.45, 0.76);
            double tip = frame.Bump(0.008, 0.339, 0.466, 0.973);
            double rebound = frame.Bump(0.7, 0.837, 0.837, 1.0);
            int side = frame.Expression == BloubExpressionId.Unsure ? -1 : 1;

            frame.Shut(closure, side > 0 ? 1 : 0, ClosureMode.Wink);
            frame.Move(new MovementInput
            {
                X = side * 0.018 * tip,
                Y = -0.017 * tip,
                Turn = side * (3.6 * tip - 0.52 * rebound),
                Squash = 0.012 * closure,
            });
        });

    public static readonly Clip Peek = new(
        id: "peek",
        duration: 1.46,
        morph: 0.24,
        poster: 0.48,
        loop: false,
        direction: DirectionPolicy.Same,
        takeover: 0.66,
        protectBlink: new BlinkProtection(0.55),
        poseHandler: (_, frame) =>
        {
            double hide = frame.Bump(0.0, 0.19, 0.25, 0.6);
            double emerge = frame.Bump(0.235, 0.501, 0.659, 0.98);
            double spin = frame.Bump(0.303, 0.551, 0.697, 1.0);
            double firstLid = frame.Bump(0.044, 0.154, 0.2, 0.297);
            double secondLid = frame.Bump(0.061, 0.171, 0.34, 0.477);
            double gaze = frame.Bump(0.169, 0.335, 0.692, 0.916);

            int side = frame.Direction;
            bool curious = frame.Expression == BloubExpressionId.Curious;
            int lead = curious ? 0 : frame.Expression == BloubExpressionId.Unsure ? 1 : (side > 0 ? 1 : 0);
            frame.Shut(firstLid, lead, ClosureMode.Peek);
            frame.Shut(secondLid, 1 - lead, ClosureMode.Peek);
            frame.Aim((curious ? 28.0 : 25.0) * side, 16.0, gaze, -3.0 * side);
            frame.Move(new MovementInput
            {
                X = (-0.065 * hide + 0.179 * emerge) * side,
                Y = 0.112 * hide - 0.053 * emerge,
                Turn = (-3.0 * hide + 9.4 * spin) * side,
                Squash = 0.102 * hide - 0.019 * emerge,
                Scale = 1.0 - 0.05 * hide,
                Ground = 0.49,
            });
        });

    public static readonly Clip Stretch = new(
        id: "stretch",
        duration: 1.96,
        morph: 0.28,
        poster: 0.53,
        loop: false,
        takeover: 0.86,
        protectBlink: new BlinkProtection(0.83),
        poseHandler: (_, frame) =>
        {
            double coil = frame.Bump(0.0, 0.135, 0.135, 0.311);
            double reach = frame.Bump(0.148, 0.442, 0.572, 0.827);
            double bend = frame.Bump(0.307, 0.583, 0.616, 0.88);
            double sigh = frame.Bump(0.677, 0.814, 0.82, 1.0);
            double closed = frame.Bump(0.037, 0.213, 0.627, 0.825);

            frame.Shut(closed, -1, ClosureMode.Reach);
            frame.Aim(0.0, 11.0, closed, 0.0);
            if (frame.Expression == BloubExpressionId.Drowsy)
            {
                frame.Aim(frame.Gaze.Yaw, frame.Gaze.Pitch - 7.0 * frame.Bump(0.71, 0.806, 0.832, 1.0));
            }
            frame.Move(new MovementInput
            {
                X = -0.084 * bend,
                Turn = 2.3 * coil - 8.6 * bend + 1.8 * sigh,
                Squash = 0.071 * coil - 0.124 * reach + 0.043 * sigh,
                Plant = true,
            });
        });
}
