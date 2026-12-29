using System;
using System.Linq;
using AwA.Bloub;

namespace AwA.Bloub.Tests;

public sealed class BloubCoreTests
{
    [Fact]
    public void CatalogCountsAndDefaultsMatchBloubSpec()
    {
        Assert.Equal(14, BloubShapes.All.Count);
        Assert.Equal(11, BloubColors.All.Count);
        Assert.Equal(9, BloubExpressions.All.Count);
        Assert.Equal(6, BloubStates.All.Count);
        Assert.Equal(10, BloubActions.All.Count);
        Assert.Equal(4, BloubMaterials.All.Count);

        Assert.Equal(BloubShapeId.Circle, BloubShapes.Default);
        Assert.Equal(BloubColorId.Ink, BloubColors.Default);
        Assert.Equal(BloubExpressionId.Natural, BloubExpressions.Default);
        Assert.Equal(BloubStateId.Idle, BloubStates.Default);
        Assert.Equal(BloubMaterialId.Flat, BloubMaterials.Default);
    }

    [Fact]
    public void All14BuiltInShapesSample512FinitePositiveRadii()
    {
        foreach (var shape in BloubShapes.All)
        {
            Assert.Equal(BloubConstants.RadialSamples, shape.Radii.Length);
            Assert.Equal(BloubConstants.RadialSamples, shape.SafeRadii.Length);
            Assert.All(shape.Radii, r => Assert.True(double.IsFinite(r) && r > 0.0, $"Bad radius in {shape.Key}: {r}"));
            Assert.All(shape.SafeRadii, r => Assert.True(double.IsFinite(r) && r >= 0.0));
        }

        // Circle has exact unit radius everywhere
        var circle = BloubShapes.Get(BloubShapeId.Circle);
        Assert.All(circle.Radii, r => Assert.Equal(1.0, r));
    }

    [Fact]
    public void ColorResolution_SupportsPresetIdsHexAndCustomColors()
    {
        var inkLight = BloubColors.Resolve(BloubColorId.Ink, BloubTheme.Light);
        var inkDark = BloubColors.Resolve(BloubColorId.Ink, BloubTheme.Dark);
        Assert.Equal(new Rgb(0, 0, 0), inkLight.Body);
        Assert.Equal(new Rgb(1, 1, 1), inkLight.Eyes);
        Assert.Equal(new Rgb(1, 1, 1), inkDark.Body);
        Assert.Equal(new Rgb(0, 0, 0), inkDark.Eyes);

        // Hex color picks dark eyes on bright yellow, white eyes on deep navy
        var bright = BloubColors.Resolve("#fff200", BloubTheme.Light);
        Assert.Equal(new Rgb(0, 0, 0), bright.Eyes);

        var dark = BloubColors.Resolve("#111122", BloubTheme.Light);
        Assert.Equal(new Rgb(1, 1, 1), dark.Eyes);

        var custom = BloubColors.Define(new ColorOptions
        {
            Name = "brand",
            Body = "#3366ff",
            Eyes = "#ffffff",
            DarkBody = "#88aaff",
            DarkEyes = "#000000",
        });
        Assert.Equal("brand", custom.Name);
        Assert.Equal(new Rgb(0, 0, 0), BloubColors.Resolve(custom, BloubTheme.Dark).Eyes);
    }

    [Fact]
    public void HeadlessEngine_SamplesAllStatesAndActionsCleanly()
    {
        foreach (var state in BloubStates.All)
        {
            var engine = BloubEngine.Create(new EngineOptions
            {
                State = state.Id,
                Shape = BloubShapeId.Cloud,
                Face = BloubExpressionId.Natural,
            });
            for (int i = 0; i <= 10; i++)
            {
                double t = i * (state.Duration / 10.0);
                var frame = engine.Sample(t, 128);
                AssertValidFrame(frame);
            }
        }

        foreach (var action in BloubActions.All)
        {
            var engine = BloubEngine.Create(new EngineOptions { State = BloubStateId.Idle });
            engine.Play(action.Id, 0.5, ActionDirection.Right);
            for (int i = 0; i <= 8; i++)
            {
                var frame = engine.Sample(0.5 + i * 0.15, 160);
                AssertValidFrame(frame);
            }
        }
    }

    [Fact]
    public void SleepStateIgnoresGestures_AndSpeakSyncsVoiceLevelAndAccents()
    {
        var sleepEngine = BloubEngine.Create(new EngineOptions { State = BloubStateId.Sleep });
        var before = sleepEngine.Sample(0.5, 128);
        sleepEngine.Play(BloubActionId.Hop, 0.5);
        var after = sleepEngine.Sample(0.7, 128);
        // Sleep stays grounded near rest (no hop takeoff y = -0.218)
        Assert.True(Math.Abs(after.Transform.Y - before.Transform.Y) < 0.08);

        var sampler = new AvatarSampler();
        var scene = AvatarScene.Resolve(BloubStateId.Speak, BloubShapeId.Circle, BloubExpressionId.Natural, BloubView.Auto, null, BloubTheme.Light, 200, false, false);
        var f1 = sampler.Sample(scene, 0.0, level: 0.2, speechTiming: new SpeechTiming { Time = 0.0, Accents = [0.5, 1.2] });
        var f2 = sampler.Sample(scene, 0.35, level: 0.85, speechTiming: new SpeechTiming { Time = 0.35, Accents = [0.5, 1.2] });
        AssertValidFrame(f1);
        AssertValidFrame(f2);
    }

    [Fact]
    public void CustomShapeExpressionStateAndActionAuthoringWorkEndToEnd()
    {
        var starShape = BloubShapes.Define(new ShapeOptions
        {
            Name = "star",
            Color = BloubColorId.Amber,
            Radius = angle => 0.85 + 0.18 * Math.Cos(5 * angle),
        });
        Assert.Equal(BloubConstants.RadialSamples, starShape.Fitted.Radii.Length);

        var customExpr = BloubExpressions.Define(new ExpressionOptions
        {
            Name = "cheeky",
            From = BloubExpressionId.Smile,
            Gaze = new GazePatch(Yaw: 10),
            Right = new EyePatch(Height: 0.22),
            Motion = new MotionStyle(DurationScale: 0.9, Amplitude: 1.1),
        });
        Assert.Equal("cheeky", customExpr.Name);

        var customState = BloubStates.Define(new StateOptions
        {
            Name = "bob",
            Duration = 2.0,
            Follow = true,
            Pose = (progress, p) =>
            {
                p.Move(y: -0.05 * p.Wave(), squash: 0.03 * p.Wave());
                p.Blink(1.0, 0.16);
            },
        });

        var customAction = BloubActions.Define(new ActionOptions
        {
            Name = "boop",
            Duration = 0.5,
            Takeover = 0.5,
            Pose = (progress, p) =>
            {
                double b = p.Bump(0, 0.4, 0.6, 1);
                p.Move(squash: 0.12 * b);
                p.Close(EyeSide.Both, 0.5 * b);
            },
        });

        var engine = BloubEngine.Create(new EngineOptions
        {
            State = customState,
            Shape = starShape,
            Face = customExpr,
        });
        engine.Play(customAction, 0.2);
        var frame = engine.Sample(0.4, 180);
        AssertValidFrame(frame);
    }

    [Fact]
    public void EyeProjection_LaterSamplesDoNotMutatePublishedFrames()
    {
        var engine = BloubEngine.Create(new EngineOptions
        {
            State = BloubStateId.Speak,
            Shape = BloubShapeId.Octopus,
            Face = BloubExpressionId.Curious,
        });
        var first = engine.Sample(0.0, 128);
        var left = first.Eyes[0].Points.ToArray();
        var right = first.Eyes[1].Points.ToArray();
        for (int i = 1; i <= 20; i++)
        {
            engine.SetFace(i % 2 == 0 ? BloubExpressionId.Surprise : BloubExpressionId.Smile, i * 0.5);
            var next = engine.Sample(i * 0.5 + 0.4, 128 + i);
            AssertValidFrame(next);
        }
        Assert.Equal(left, first.Eyes[0].Points);
        Assert.Equal(right, first.Eyes[1].Points);
    }

    [Fact]
    public void OpticalSizingEnlargesEyesAtSmallCssSize()
    {
        var large = BloubExpressions.ExpressionAt(BloubExpressionId.Natural, BloubView.Center, 320);
        var small = BloubExpressions.ExpressionAt(BloubExpressionId.Natural, BloubView.Center, 48);
        Assert.True(small.LeftEye.Width > large.LeftEye.Width);
        Assert.True(small.LeftEye.Height > large.LeftEye.Height);
    }

    private static void AssertValidFrame(Frame frame)
    {
        Assert.True(double.IsFinite(frame.Transform.X));
        Assert.True(double.IsFinite(frame.Transform.Y));
        Assert.True(double.IsFinite(frame.Transform.ScaleX) && frame.Transform.ScaleX > 0);
        Assert.True(double.IsFinite(frame.Transform.ScaleY) && frame.Transform.ScaleY > 0);
        Assert.True(double.IsFinite(frame.Transform.Roll));
        Assert.Equal(BloubConstants.RadialSamples, frame.Body.Radii.Length);
        Assert.Equal(2, frame.Eyes.Count);
        foreach (var eye in frame.Eyes)
        {
            Assert.InRange(eye.Points.Count, 10, BloubConstants.MaxPathPoints);
            Assert.All(eye.Points, p =>
            {
                Assert.True(double.IsFinite(p.X));
                Assert.True(double.IsFinite(p.Y));
            });
        }
    }
}
