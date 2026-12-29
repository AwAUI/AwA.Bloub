using System;
using AwA.Bloub;

namespace AwA.Bloub.Tests;

public sealed class GestureTests
{
    // meowsora/bloub 5e83926, createEngine({ state: "think", shape: "flower", face: "natural" }).
    // Start at 1.28 s and sample 31% into each action, including the partial eyelid closures.
    [Theory]
    [InlineData(BloubActionId.Nod, 0.62, -0.044, 0.070798905, -0.095225164, -0.390541943, 0.002028217, 0.494791604, 0.494791604)]
    [InlineData(BloubActionId.Shake, 0.96, 0.028346675, 0.041305, 0.003412767, -0.207607717, -0.110445517, 0.494791604, 0.494791604)]
    [InlineData(BloubActionId.Tilt, 1.08, 0.062591317, -0.009234067, 0.137251203, -0.389161115, -0.140467644, 0.494791604, 0.494791604)]
    [InlineData(BloubActionId.Glance, 0.74, 0.03546775, -0.039272178, -0.011443005, -0.05973132, -0.116420999, 0.494791604, 0.494791604)]
    [InlineData(BloubActionId.Startle, 0.7, -0.16, -0.161043331, -0.162106181, -0.307941745, -0.067862934, 0.6037664, 0.6037664)]
    [InlineData(BloubActionId.Hop, 0.86, 0.013777778, -0.147106851, 0.027064239, -0.370197881, -0.176524814, 0.494791604, 0.494791604)]
    [InlineData(BloubActionId.Laugh, 1.05, -0.0245, -0.013220515, -0.084012096, -0.359256988, -0.057654497, 0.168691906, 0.168691906)]
    [InlineData(BloubActionId.Wink, 0.48, -0.032105703, -0.051624223, -0.045747535, -0.377253642, -0.128983283, 0.494791604, 0.110198528)]
    [InlineData(BloubActionId.Peek, 1.46, 0.02044224, 0.131817531, 0.013526939, -0.407804916, -0.100921699, 0.498218883, 0.107179016)]
    [InlineData(BloubActionId.Stretch, 1.96, -0.006917384, -0.058112289, -0.01494309, -0.29044426, -0.035783148, 0.116118088, 0.116118088)]
    public void Flower_TracksTheReferenceMotion(BloubActionId id, double duration, double x, double y,
        double roll, double eyeX, double eyeY, double leftHeight, double rightHeight)
    {
        var engine = BloubEngine.Create(new EngineOptions { State = BloubStateId.Think, Shape = BloubShapeId.Flower });
        const double start = 1.28;
        var action = BloubActions.All[(int)id];
        Assert.Equal(duration, action.DurationFor(BloubExpressions.Get(BloubExpressionId.Natural)));
        engine.Play(id, start);
        var frame = engine.Sample(start + duration * 0.31, 128);
        AssertClose(x, frame.Transform.X);
        AssertClose(y, frame.Transform.Y);
        AssertClose(roll, frame.Transform.Roll);
        AssertClose(eyeX, frame.Eyes[0].X);
        AssertClose(eyeY, frame.Eyes[0].Y);
        AssertClose(leftHeight, frame.Eyes[0].Height);
        AssertClose(rightHeight, frame.Eyes[1].Height);
    }

    private static void AssertClose(double expected, double actual) =>
        Assert.InRange(actual, expected - 1e-8, expected + 1e-8);

    private static void AssertPose(Frame expected, Frame actual)
    {
        Assert.Equal(expected.Transform, actual.Transform);
        Assert.Equal(expected.Eyes[0].Points, actual.Eyes[0].Points);
        Assert.Equal(expected.Eyes[1].Points, actual.Eyes[1].Points);
    }

    [Fact]
    public void Direction_AffectsOnlyShakeGlanceAndPeek()
    {
        foreach (var action in BloubActions.All)
        {
            Frame AtPoster(ActionDirection side)
            {
                var engine = BloubEngine.Create();
                engine.Play(action.Id, 0, side);
                return engine.Sample(action.PosterFor(), 128);
            }
            var left = AtPoster(ActionDirection.Left);
            var right = AtPoster(ActionDirection.Right);
            if (action.Id is BloubActionId.Shake or BloubActionId.Glance or BloubActionId.Peek)
            {
                Assert.Equal(action.Id == BloubActionId.Glance ? DirectionPolicy.Opposite : DirectionPolicy.Same, action.Direction);
                Assert.True(left.Transform.X < right.Transform.X);
                Assert.True(left.Eyes[0].X < right.Eyes[0].X);
            }
            else
            {
                Assert.Equal(DirectionPolicy.None, action.Direction);
                AssertPose(left, right);
            }
        }
    }

    private static AvatarScene Scene(BloubStateId state = BloubStateId.Idle, bool paused = false, bool follow = false) =>
        AvatarScene.Resolve(state, BloubShapeId.Flower, BloubExpressionId.Natural, BloubView.Auto,
            BloubColorId.Ink, BloubTheme.Dark, 128, paused, follow);

    [Theory]
    [InlineData(BloubActionId.Glance)]
    [InlineData(BloubActionId.Shake)]
    [InlineData(BloubActionId.Peek)]
    public void AutoDirection_UsesThePointerOnlyWhenFollowing(BloubActionId id)
    {
        Frame Play(bool follow, double? pointerX, ActionDirection? direction = null)
        {
            var sampler = new AvatarSampler();
            var scene = Scene(follow: follow);
            sampler.Sample(scene, 0, pointer: pointerX is { } x ? new BloubPoint(x, 0) : null,
                queuedAction: id, queuedDirection: direction);
            return sampler.Sample(scene, BloubActions.All[(int)id].PosterFor());
        }

        AssertPose(Play(false, null), Play(false, -1));
        AssertPose(Play(false, null), Play(false, 1));
        AssertPose(Play(false, null, ActionDirection.Left), Play(true, -1));
        AssertPose(Play(false, null, ActionDirection.Right), Play(true, 1));
        AssertPose(Play(false, null, ActionDirection.Left), Play(true, 1, ActionDirection.Left));
    }

    [Fact]
    public void Pausing_HoldsThePoseAndDropsNewGestures()
    {
        var sampler = new AvatarSampler();
        var active = Scene();
        var paused = Scene(paused: true);
        sampler.Sample(active, 0, queuedAction: BloubActionId.Hop);
        var midAir = sampler.Sample(active, .4);
        AssertPose(midAir, sampler.Sample(paused, 1, queuedAction: BloubActionId.Laugh));
        AssertPose(midAir, sampler.Sample(paused, 2));
        AssertPose(midAir, sampler.Sample(active, 5));
        var original = BloubEngine.Create(new EngineOptions { Shape = BloubShapeId.Flower });
        original.Play(BloubActionId.Hop, 0);
        AssertPose(original.Sample(.65, 128), sampler.Sample(active, 5.25));
    }

    [Fact]
    public void PausedPoster_IsStableAcrossRepeatedSamplesAndStateChanges()
    {
        var sampler = new AvatarSampler();
        foreach (var state in BloubStates.All)
        {
            var paused = Scene(state.Id, paused: true);
            var poster = sampler.Sample(paused, 0);
            AssertPose(poster, sampler.Sample(paused, 1, queuedAction: BloubActionId.Hop));
            AssertPose(poster, sampler.Sample(paused, 2));
        }
    }

    [Fact]
    public void EarlierTimestamp_DoesNotDoubleCountPartOfAGesture()
    {
        var scene = Scene();
        var sampler = new AvatarSampler();
        sampler.Sample(scene, 1, queuedAction: BloubActionId.Stretch);
        var before = sampler.Sample(scene, 1.5);
        AssertPose(before, sampler.Sample(scene, 1.25));
        sampler.Sample(scene, 1.75);
        Assert.Equal(.75, sampler.Clock);
    }

    [Fact]
    public void Speaking_DoesNotRestartANodButAllowsAnInterruption()
    {
        var baseline = BloubEngine.Create(new EngineOptions { State = BloubStateId.Speak });
        var engine = BloubEngine.Create(new EngineOptions { State = BloubStateId.Speak });
        baseline.Play(BloubActionId.Nod, 0);
        engine.Play(BloubActionId.Nod, 0);
        engine.Play(BloubActionId.Nod, .15);
        AssertPose(baseline.Sample(.3), engine.Sample(.3));
        var previous = engine.Sample(.32);
        engine.Play(BloubActionId.Wink, .32);
        AssertPose(previous, engine.Sample(.32));
        Assert.True(engine.Sample(.52).Eyes[1].Height < baseline.Sample(.52).Eyes[1].Height);
    }

    [Fact]
    public void FailedCustomGesture_DoesNotPoisonLaterFrames()
    {
        var broken = BloubActions.Define(new ActionOptions
        {
            Duration = 1, Pose = (_, _) => throw new InvalidOperationException("bad pose"),
        });
        var sampler = new AvatarSampler();
        var scene = Scene();
        var initial = sampler.Sample(scene, 0);
        Assert.Throws<InvalidOperationException>(() => sampler.Sample(scene, .2, queuedAction: broken));
        AssertPose(initial, sampler.Sample(scene, .25));
        sampler.Sample(scene, .3, queuedAction: BloubActionId.Hop);
        Assert.NotEqual(initial.Transform, sampler.Sample(scene, .65).Transform);
    }

    [Fact]
    public void Sleeping_DropsTheGestureInsteadOfDeferringItUntilWake()
    {
        var sampler = new AvatarSampler();
        var reference = new AvatarSampler();
        var asleep = Scene(BloubStateId.Sleep);
        var awake = Scene();
        AssertPose(reference.Sample(asleep, 0), sampler.Sample(asleep, 0, queuedAction: BloubActionId.Stretch));
        AssertPose(reference.Sample(asleep, .1), sampler.Sample(asleep, .1));
        AssertPose(reference.Sample(awake, .25), sampler.Sample(awake, .25));
        AssertPose(reference.Sample(awake, .6), sampler.Sample(awake, .6));
    }

    [Fact]
    public void BadGestureRequests_AreRejectedBeforeTheNextFrame()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => BloubActions.Define(new ActionOptions
        {
            Duration = 1, Direction = (DirectionPolicy)37, Pose = (_, _) => { },
        }));
        var engine = BloubEngine.Create();
        Assert.Throws<ArgumentOutOfRangeException>(() => engine.Play(BloubActionId.Glance, 0, (ActionDirection)5));
        var bot = new BloubBot();
        Assert.Throws<ArgumentException>(() => bot.Play("missing"));
        Assert.Throws<ArgumentOutOfRangeException>(() => bot.Play(BloubActionId.Peek, (ActionDirection)3));
        bot.StepSimulation(0);
        Assert.NotNull(bot.LastFrame);
    }
}
