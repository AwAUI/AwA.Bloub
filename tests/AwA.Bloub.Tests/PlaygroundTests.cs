using AwA.Bloub.Playground;
using AwAUI;
using AwAUI.Text;
using AwAUI.UI;

namespace AwA.Bloub.Tests;

public sealed partial class BloubComponentAndVisualTests
{
    private static IEnumerable<Element> Descendants(Element element)
    {
        foreach (var child in element.ElementChildren)
        {
            yield return child;
            foreach (var nested in Descendants(child)) yield return nested;
        }
    }

    [Fact]
    public void Playground_GestureButtonsDriveTheVisibleAvatar()
    {
        var fonts = new FontCollection();
        BloubPlaygroundApp.RegisterFonts(fonts);
        using var h = CreateHarness(1462, 754, new PlaygroundView(initialDark: true), fonts: fonts);
        IEnumerable<Element> Elements() => Descendants(h.Root.RootElement);
        Element Find(string name) => Elements().First(e => e.AriaLabel == name ||
            (e.ClassName.Contains("pg-btn") && e.TextContent == name));
        BloubBot Hero() => Assert.IsType<BloubBot>(Elements().First(e => e.GetAttribute("data-slot") == "bloub-bot").Owner);
        void Click(Element control)
        {
            var box = control.GetBoundingClientRect();
            h.Root.Input.Click(control, new Point(box.X + box.Width / 2, box.Y + box.Height / 2));
            h.RunFrames();
        }
        void Advance(int ms)
        {
            h.Clock.Advance(TimeSpan.FromMilliseconds(ms));
            h.RunFrames();
        }
        void Pick(string name, string value)
        {
            Click(Find(name));
            Advance(200);
            Click(Elements().Single(e => e.ClassName == "aw-combobox-item" && e.TextContent == value));
            Advance(250);
        }

        var hero = Hero();
        Assert.Equal(128, hero.Size);
        Assert.Equal((ShapeValue)BloubShapeId.Flower, hero.Shape);
        Assert.Equal((MaterialValue)BloubMaterialId.Matrix, hero.Material);
        Assert.Equal((StateValue)BloubStateId.Think, hero.State);
        Assert.Equal(14, Elements().Count(e => e.GetAttribute("data-slot") == "bloub-bot" && e.GetAttribute("data-paused") == "true"));

        Click(Find("Cloud"));
        Assert.Equal((ExpressionValue)BloubExpressionId.Smile, hero.Expression);
        Click(Find("Flower"));
        Pick("Expression", "Natural");
        Assert.Same(hero, Hero());

        foreach (var side in new ActionDirection?[] { null, ActionDirection.Left, ActionDirection.Right })
        {
            if (side.HasValue) Pick("Direction", side.Value.ToString());
            foreach (var action in BloubActions.All)
            {
                if (side.HasValue && action.Direction == DirectionPolicy.None) continue;
                Click(Find("Replay"));
                Click(Find(action.Id.ToString()));
                hero.StepSimulation(0);
                hero.StepSimulation(action.Duration * .31);
                var engine = BloubEngine.Create(new EngineOptions { Shape = BloubShapeId.Flower, State = BloubStateId.Think });
                engine.Play(action.Id, 0, side);
                var expected = engine.Sample(action.Duration * .31, 128);
                var actual = hero.LastFrame!;
                Assert.Equal(expected.Transform.X, actual.Transform.X, 10);
                Assert.Equal(expected.Transform.Y, actual.Transform.Y, 10);
                Assert.Equal(expected.Transform.Roll, actual.Transform.Roll, 10);
                Assert.Equal(expected.Eyes[0].X, actual.Eyes[0].X, 10);
                Assert.Equal(expected.Eyes[1].Height, actual.Eyes[1].Height, 10);
            }
        }

        Click(Find("Pause"));
        var frozen = hero.LastFrame!.Transform;
        Advance(1000);
        Assert.Equal(frozen, hero.LastFrame.Transform);
        Assert.True(Find("Direction").IsDisabled);
        Assert.All(BloubActions.All, a => Assert.True(Find(a.Id.ToString()).IsDisabled));
        Click(Find("Replay"));
        Assert.False(hero.Paused);
        Assert.Equal(0, hero.PlaybackClock);
        Pick("Agent state", "Sleeping");
        Assert.True(Find("Direction").IsDisabled);
        Assert.All(BloubActions.All, a => Assert.True(Find(a.Id.ToString()).IsDisabled));
        Pick("Agent state", "Idle");
        Assert.Equal("Right", Find("Direction").TextContent);
        Assert.False(Find("Peek").IsDisabled);

        h.Pipeline.SetViewport(new Size(390, 844), 1);
        h.RunFrames();
        Click(Find("Avatar settings"));
        Assert.Same(hero, Hero());
        Assert.True(Elements().Single(e => e.ClassName == "pg-scroll").ScrollController.MaxOffset.Y > 0);
        Click(Find("Close"));
        Assert.Same(hero, Hero());
    }
}
