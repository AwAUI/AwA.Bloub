using System;
using System.IO;
using AwA.Bloub;
using AwAUI;
using AwAUI.Graphics;
using AwAUI.Imaging;
using AwAUI.Platform;
using AwAUI.Render;
using AwAUI.Text;
using AwAUI.UI;

namespace AwA.Bloub.Tests;

public sealed partial class BloubComponentAndVisualTests
{
    private sealed class AvatarHost : Component
    {
        public readonly State<BloubShapeId> Shape = new(BloubShapeId.Circle);
        public readonly State<bool> Paused = new(false);
        public IBloubBotHandle? Player { get; private set; }

        private void SetPlayer(IBloubBotHandle? player) => Player = player;

        protected override Node Build() => new BloubBot
        {
            HandleRef = SetPlayer, Shape = Shape.Value, Paused = Paused.Value, Size = 128,
        };
    }

    [Fact]
    public void PlaybackHandle_ControlsTheMountedAvatarAfterParentUpdates()
    {
        var host = new AvatarHost();
        using (var h = CreateHarness(128, 128, host))
        {
            var player = Assert.IsType<BloubBot>(host.Player);
            host.Shape.Value = BloubShapeId.Flower;
            h.RunFrames();
            Assert.Same(player, host.Player);
            Assert.Equal((ShapeValue)BloubShapeId.Flower, player.Shape);

            // A burst between frames should play only the last requested gesture.
            host.Player!.Replay();
            host.Player.Play(BloubActionId.Hop);
            host.Player.Play(BloubActionId.Glance, ActionDirection.Left);
            player.StepSimulation(0);
            player.StepSimulation(0.25);
            var reference = BloubEngine.Create(new EngineOptions { Shape = BloubShapeId.Flower });
            reference.Play(BloubActionId.Glance, 0, ActionDirection.Left);
            var pose = reference.Sample(0.25, 128);
            Assert.Equal(pose.Transform, player.LastFrame!.Transform);
            Assert.Equal(pose.Eyes[0].Points, player.LastFrame.Eyes[0].Points);

            host.Paused.Value = true;
            h.RunFrames();
            host.Player.Play(BloubActionId.Laugh);
            player.StepSimulation(1);
            Assert.Equal(pose.Transform, player.LastFrame.Transform);
            host.Paused.Value = false;
            h.RunFrames();
            host.Player.Replay();
            Assert.Equal(0, player.PlaybackClock);
        }
        Assert.Null(host.Player);
    }

    [Fact]
    public void BrokenGesture_ReportsAnErrorWithoutStoppingOtherAvatars()
    {
        var statuses = new List<BloubRenderStatus>();
        Exception? failure = null;
        var player = new BloubBot
        {
            Size = 64,
            OnRenderStatus = (status, error) =>
            {
                statuses.Add(status);
                if (error is not null) failure = error;
            },
        };
        var neighbor = new BloubBot { Size = 64 };
        using var h = CreateHarness(128, 64, new Div { Style = "display:flex;", Children = [player, neighbor] });
        player.Play(BloubActions.Define(new ActionOptions
        {
            Duration = 1, Pose = (_, _) => throw new InvalidOperationException("bad pose"),
        }));
        h.Clock.Advance(TimeSpan.FromMilliseconds(128));
        h.RunFrames();
        Assert.IsType<InvalidOperationException>(failure);
        Assert.True(neighbor.PlaybackClock > .1);
        player.Replay();
        player.Play(BloubActionId.Wink);
        h.Clock.Advance(TimeSpan.FromMilliseconds(160));
        h.RunFrames();
        Assert.True(player.PlaybackClock > .1);
        Assert.True(player.LastFrame!.Eyes[1].Height < player.LastFrame.Eyes[0].Height);
        Assert.Equal([BloubRenderStatus.Ready, BloubRenderStatus.Error, BloubRenderStatus.Ready], statuses);
    }

    [Fact]
    public void BrokenGesture_BeforeFirstPaintCanRecoverWithAValidAction()
    {
        Exception? failure = null;
        var broken = BloubActions.Define(new ActionOptions
        {
            Duration = 1, Pose = (_, _) => throw new InvalidOperationException("bad pose"),
        });
        var player = new BloubBot
        {
            Size = 64,
            HandleRef = handle => handle?.Play(broken),
            OnRenderStatus = (_, error) => failure ??= error,
        };
        using var h = CreateHarness(64, 64, player);
        using var firstPaint = h.RenderBitmap(Color.Parse("#0a0a0a"));
        h.Clock.Advance(TimeSpan.FromMilliseconds(32));
        Assert.IsType<InvalidOperationException>(failure);
        player.Play(BloubActionId.Wink);
        h.Clock.Advance(TimeSpan.FromMilliseconds(160));
        h.RunFrames();
        Assert.True(player.LastFrame!.Eyes[1].Height < player.LastFrame.Eyes[0].Height);
    }

    [Fact]
    public void GestureDirection_UsesMouseAndPenButIgnoresTouch()
    {
        Frame Sample(PointerType? device, ActionDirection? direction = null)
        {
            var player = new BloubBot { Size = 128, Follow = true };
            using var h = CreateHarness(128, 128, player);
            if (device.HasValue)
            {
                h.Root.Input.DispatchPointer(new RawPointerEvent(RawPointerEventType.Move, device.Value, 1,
                    new Point(8, 64), PointerButtons.None, PointerButtons.None, KeyModifiers.None, h.Clock.Now));
            }
            player.Play(BloubActionId.Peek, direction);
            player.StepSimulation(0);
            player.StepSimulation(0.35);
            return player.LastFrame!;
        }

        // Keep pointer lean identical when comparing an explicit side to Auto.
        var left = Sample(PointerType.Mouse, ActionDirection.Left);
        var right = Sample(PointerType.Mouse, ActionDirection.Right);
        Assert.NotEqual(left.Transform, right.Transform);
        Assert.Equal(left.Transform, Sample(PointerType.Mouse).Transform);
        Assert.Equal(left.Transform, Sample(PointerType.Pen).Transform);
        Assert.Equal(Sample(null).Transform, Sample(PointerType.Touch).Transform);
    }

    [Fact]
    public void AutoDirection_UsesTheCurrentBoundsAfterResizing()
    {
        Frame Peek(bool moveAfterResize)
        {
            var bot = new BloubBot { Size = 128, Follow = true };
            var host = new Div { Style = "display:flex; width:100%; justify-content:center;", Children = [bot] };
            using var h = CreateHarness(256, 128, host);
            void Move() => h.Root.Input.DispatchPointer(new RawPointerEvent(RawPointerEventType.Move, PointerType.Mouse,
                1, new Point(98, 64), PointerButtons.None, PointerButtons.None, KeyModifiers.None, h.Clock.Now));
            // The pointer starts over the left eye and ends up over the right one.
            Move();
            h.Pipeline.SetViewport(new Size(128, 128), 1);
            h.RunFrames();
            if (moveAfterResize) Move();
            bot.Play(BloubActionId.Peek);
            bot.StepSimulation(0);
            bot.StepSimulation(BloubActions.All[(int)BloubActionId.Peek].PosterFor());
            return bot.LastFrame!;
        }

        var refreshed = Peek(true);
        Assert.True(refreshed.Transform.X > 0);
        Assert.Equal(refreshed.Transform, Peek(false).Transform);
    }

    [Fact]
    public void BloubBot_AnimatesAt60FpsWithZeroDomRebuilds()
    {
        BloubRenderStatus? status = null;
        var bot = new BloubBot
        {
            Shape = BloubShapeId.Cloud,
            Color = BloubColorId.Blue,
            Material = BloubMaterialId.Flat,
            State = BloubStateId.Think,
            Size = 180f,
            OnRenderStatus = (s, _) => status = s,
        };

        using var harness = CreateHarness(200f, 200f, bot);
        int initialBuilds = bot.BuildCount;
        Assert.Equal(BloubRenderStatus.Ready, status);

        bot.Play(BloubActionId.Wink);
        for (int i = 0; i < 45; i++)
        {
            harness.Clock.Advance(TimeSpan.FromMilliseconds(16));
            harness.RunFrames();
        }

        Assert.Equal(initialBuilds, bot.BuildCount);
        Assert.True(bot.PlaybackClock > 0.5);
        Assert.NotNull(bot.LastFrame);
    }

    [Fact]
    public void BloubBot_SupportsCustomMaterialAndGracefulFallbackOnError()
    {
        bool drew = false;
        var customMat = BloubMaterials.Define("outline-demo", ctx =>
        {
            drew = true;
            ctx.Paint.PaintBody(ctx.Colors.Body);
            ctx.Paint.PaintEyes(ctx.Colors.Eyes);
        });

        var bot = new BloubBot
        {
            Shape = BloubShapeId.Cloud,
            Material = customMat,
            Size = 128f,
        };
        using var h1 = CreateHarness(140f, 140f, bot);
        _ = h1.RenderBitmap(Color.White);
        Assert.True(drew);

        // Error in custom material reports OnMaterialError and falls back to Flat without throwing
        BloubMaterialError? reported = null;
        var brokenMat = BloubMaterials.Define("broken", _ => throw new InvalidOperationException("boom"));
        var fallbackBot = new BloubBot
        {
            Shape = BloubShapeId.Circle,
            Material = brokenMat,
            Size = 128f,
            OnMaterialError = err => reported = err,
        };
        using var h2 = CreateHarness(140f, 140f, fallbackBot);
        _ = h2.RenderBitmap(Color.White);
        Assert.NotNull(reported);
        Assert.Equal(BloubMaterialErrorPhase.Draw, reported!.Phase);
    }

    [Fact]
    public void MatrixFlower_MatchesWebGlHighlightsAtDoubleDensity()
    {
        var bot = new BloubBot
        {
            Shape = BloubShapeId.Flower, Material = BloubMaterialId.Matrix,
            Color = BloubColorId.Ink, Theme = BloubTheme.Dark,
            State = BloubStateId.Think, Size = 128,
        };
        var stage = new Div { Style = "width:128px; height:128px; background:#0a0a0a;", Children = [bot] };
        using var h = CreateHarness(128, 128, stage, scale: 2);
        h.Clock.Advance(TimeSpan.FromMilliseconds(16));
        using var bitmap = h.RenderBitmap(Color.Parse("#0a0a0a"));

        // meowsora/bloub 5e83926, WebGL 2, 16 ms. Allow for 8-bit rounding and
        // interpolation of the cached distance grid at the edge of the bezel.
        void Pixel(int x, int y, int red, int green, int blue)
        {
            var pixel = bitmap.GetPixel(x, y);
            Assert.InRange(pixel.R * 255, red - 4, red + 4);
            Assert.InRange(pixel.G * 255, green - 4, green + 4);
            Assert.InRange(pixel.B * 255, blue - 4, blue + 4);
        }

        Pixel(0, 0, 10, 10, 10);
        Pixel(107, 38, 222, 255, 255);
        Pixel(128, 195, 114, 131, 160);
        Pixel(94, 114, 223, 248, 255);
        Pixel(137, 104, 229, 248, 255);
        Pixel(145, 179, 33, 46, 60);
    }

    [Fact]
    public void RenderHero4ShowcaseAndGrids_ProduceCrispVisualSnapshots()
    {
        string outDir = Environment.GetEnvironmentVariable("BLOUB_SNAPSHOT_DIR")
            ?? Path.Combine(Path.GetTempPath(), "awa-bloub-shots");
        Directory.CreateDirectory(outDir);

        // 1. Exact 4 hero avatars matching meowsora/bloub/.github/bloub.png:
        //    - Flat blue cloud
        //    - Plush orange octopus with smile
        //    - Holographic sticker ghost (ink) with curious expression
        //    - Matrix squircle with turquoise LED eyes
        var heroRow = new Div
        {
            Style = "width: 1200px; height: 320px; display: flex; flex-direction: row; align-items: center; justify-content: space-evenly; background: #ffffff;",
            Children =
            [
                new BloubBot
                {
                    Shape = BloubShapeId.Cloud,
                    Color = BloubColorId.Blue,
                    Expression = BloubExpressionId.Natural,
                    Material = BloubMaterialId.Flat,
                    Size = 240f,
                    Paused = true,
                },
                new BloubBot
                {
                    Shape = BloubShapeId.Octopus,
                    Color = BloubColorId.Orange,
                    Expression = BloubExpressionId.Smile,
                    Material = BloubMaterials.Plush(true),
                    Size = 240f,
                    Paused = true,
                },
                new BloubBot
                {
                    Shape = BloubShapeId.Ghost,
                    Color = BloubColorId.Ink,
                    Expression = BloubExpressionId.Curious,
                    Material = BloubMaterialId.Sticker,
                    Size = 240f,
                    Paused = true,
                },
                new BloubBot
                {
                    Shape = BloubShapeId.Squircle,
                    Color = BloubColorId.Turquoise,
                    Expression = BloubExpressionId.Natural,
                    Material = BloubMaterialId.Matrix,
                    Size = 240f,
                    Paused = true,
                },
            ],
        };

        using (var h = CreateHarness(1200f, 320f, heroRow, scale: 1.5f))
        {
            string heroPath = Path.Combine(outDir, "bloub_hero_4.png");
            var bmp = h.SavePng(heroPath, Color.White);
            Assert.True(File.Exists(heroPath));
            Assert.True(CountNonWhitePixels(bmp) > 25_000, "Expected rich rendered avatars across the hero banner.");
        }

        // 2. All 14 shapes grid (7 x 2)
        var shapeGrid = new Div
        {
            Style = "width: 980px; height: 300px; display: flex; flex-wrap: wrap; align-items: center; justify-content: center; gap: 10px; padding: 14px; background: #f8f9fc;",
            Children = [.. BuildAllShapes()],
        };

        using (var h = CreateHarness(980f, 300f, shapeGrid, scale: 1.5f))
        {
            string gridPath = Path.Combine(outDir, "bloub_shapes_14.png");
            var bmp = h.SavePng(gridPath, new Color(0.97f, 0.98f, 0.99f, 1f));
            Assert.True(File.Exists(gridPath));
            Assert.True(CountNonWhitePixels(bmp) > 15_000);
        }
    }

    [Fact]
    public void Plush_ReturningToOriginalScaleDoesNotDrawOldGuardHairs()
    {
        BloubMaterialError? error = null;
        var bot = new BloubBot
        {
            Shape = BloubShapeId.Octopus,
            Material = BloubMaterials.Plush(true),
            Size = 280f,
            Paused = true,
            OnMaterialError = e => error = e,
        };
        using var h = CreateHarness(300f, 300f, bot);
        using var original = h.RenderBitmap(Color.Transparent);

        h.Pipeline.SetViewport(new Size(300f, 300f), 1.5f);
        bot.Replay();
        using var larger = h.RenderBitmap(Color.Transparent);
        Assert.Equal(450, larger.Width);

        h.Pipeline.SetViewport(new Size(300f, 300f), 1f);
        bot.Replay();
        using var restored = h.RenderBitmap(Color.Transparent);
        Assert.Null(error);
        Assert.Equal(original.Size, restored.Size);
        for (int y = 0; y < original.Height; y++)
        {
            Assert.True(original.GetRow(y).SequenceEqual(restored.GetRow(y)), $"Unexpected guard hairs on row {y}.");
        }
    }

    [Theory]
    [InlineData(BloubMaterialId.Matrix)]
    [InlineData(BloubMaterialId.Sticker)]
    public void ShapeTransitions_LeaveTheSharedPresetUnchanged(BloubMaterialId material)
    {
        BloubMaterialError? error = null;
        var bot = new BloubBot
        {
            Shape = BloubShapeId.Cloud,
            Material = material,
            Expression = BloubExpressionId.Curious,
            Size = 128f,
            OnMaterialError = e => error = e,
        };
        using var h = CreateHarness(144f, 144f, bot);
        using var original = h.RenderBitmap(Color.Transparent);
        var preset = bot.LastFrame!.Body.Radii;

        bot.Shape = BloubShapeId.Ghost;
        bot.StepSimulation(0);
        for (int i = 0; i < 4; i++)
        {
            bot.StepSimulation(0.05);
            using var intermediate = h.RenderBitmap(Color.Transparent);
            Assert.NotSame(preset, bot.LastFrame!.Body.Radii);
        }

        // Interrupt the morph, then redraw the original pose from the shared grid.
        bot.Shape = BloubShapeId.Cloud;
        bot.Replay();
        using var restored = h.RenderBitmap(Color.Transparent);
        Assert.Null(error);
        Assert.Same(preset, bot.LastFrame!.Body.Radii);
        for (int y = 0; y < original.Height; y++)
        {
            Assert.True(original.GetRow(y).SequenceEqual(restored.GetRow(y)), $"Preset changed on row {y}.");
        }
    }

    [Fact]
    public void FrameTimeBenchmark_AllMaterialsUnder60FpsBudget()
    {
        double MeasureMaterial(MaterialValue mat, BloubShapeId shape, float size, int warmup = 2, int frames = 15)
        {
            var bot = new BloubBot
            {
                Shape = shape,
                Material = mat,
                Size = size,
                State = BloubStateId.Idle,
            };
            using var h = CreateHarness(size + 20f, size + 20f, bot, scale: 1f);
            for (int i = 0; i < warmup; i++)
            {
                h.Clock.Advance(TimeSpan.FromMilliseconds(16));
                using var _ = h.RenderBitmap(Color.White);
            }
            var sw = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < frames; i++)
            {
                h.Clock.Advance(TimeSpan.FromMilliseconds(16));
                using var _ = h.RenderBitmap(Color.White);
            }
            sw.Stop();
            return sw.Elapsed.TotalMilliseconds / frames;
        }

        double flatMs = MeasureMaterial(BloubMaterialId.Flat, BloubShapeId.Cloud, 280f);
        double matrixMs = MeasureMaterial(BloubMaterialId.Matrix, BloubShapeId.Squircle, 280f);
        double stickerMs = MeasureMaterial(BloubMaterialId.Sticker, BloubShapeId.Ghost, 280f);
        double plushMs = MeasureMaterial(BloubMaterials.Plush(true), BloubShapeId.Octopus, 280f);

        // Full 5-avatar Playground simultaneous benchmark (280px Plush + 4x 78px Flat/Plush/Sticker/Matrix)
        var playgroundRow = new Div
        {
            Style = "width: 700px; height: 320px; display: flex; flex-direction: row; align-items: center; gap: 12px;",
            Children =
            [
                new BloubBot { Shape = BloubShapeId.Cloud, Material = BloubMaterials.Plush(true), Size = 280f, State = BloubStateId.Idle },
                new BloubBot { Shape = BloubShapeId.Cloud, Color = BloubColorId.Blue, Material = BloubMaterialId.Flat, Size = 78f, State = BloubStateId.Idle },
                new BloubBot { Shape = BloubShapeId.Octopus, Color = BloubColorId.Orange, Expression = BloubExpressionId.Smile, Material = BloubMaterials.Plush(true), Size = 78f, State = BloubStateId.Idle },
                new BloubBot { Shape = BloubShapeId.Ghost, Color = BloubColorId.Ink, Expression = BloubExpressionId.Curious, Material = BloubMaterialId.Sticker, Size = 78f, State = BloubStateId.Idle },
                new BloubBot { Shape = BloubShapeId.Squircle, Color = BloubColorId.Turquoise, Material = BloubMaterialId.Matrix, Size = 78f, State = BloubStateId.Idle },
            ],
        };
        double playground5Ms;
        using (var hp = CreateHarness(700f, 320f, playgroundRow, scale: 1f))
        {
            for (int i = 0; i < 2; i++) { hp.Clock.Advance(TimeSpan.FromMilliseconds(16)); using var _ = hp.RenderBitmap(Color.White); }
            var sw = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < 15; i++) { hp.Clock.Advance(TimeSpan.FromMilliseconds(16)); using var _ = hp.RenderBitmap(Color.White); }
            sw.Stop();
            playground5Ms = sw.Elapsed.TotalMilliseconds / 15.0;
        }

        Console.WriteLine($"[PERF] Flat={flatMs:F2}ms  Matrix={matrixMs:F2}ms  Sticker={stickerMs:F2}ms  Plush={plushMs:F2}ms  Playground5Live={playground5Ms:F2}ms");

        Assert.True(flatMs < 5.0, $"Flat too slow: {flatMs:F2}ms");
        Assert.True(matrixMs < 10.0, $"Matrix too slow: {matrixMs:F2}ms");
        Assert.True(stickerMs < 10.0, $"Sticker too slow: {stickerMs:F2}ms");
        Assert.True(plushMs < 12.0, $"Plush too slow: {plushMs:F2}ms");
        Assert.True(playground5Ms < 16.0, $"5 simultaneous avatars too slow: {playground5Ms:F2}ms");
    }

    private static Node[] BuildAllShapes()
    {
        var nodes = new Node[BloubShapes.All.Count];
        for (int i = 0; i < BloubShapes.All.Count; i++)
        {
            nodes[i] = new BloubBot
            {
                Shape = BloubShapes.All[i].Id,
                Material = BloubMaterialId.Flat,
                Size = 124f,
                Paused = true,
            };
        }
        return nodes;
    }

    private static int CountNonWhitePixels(Bitmap bmp)
    {
        int count = 0;
        for (int y = 0; y < bmp.Height; y += 2)
        {
            var row = bmp.GetRow(y);
            for (int x = 0; x < bmp.Width; x += 2)
            {
                int o = x * 4;
                if (row[o] < 245 || row[o + 1] < 245 || row[o + 2] < 245) count++;
            }
        }
        return count;
    }

    private static TestHarness CreateHarness(float width, float height, Node node, float scale = 1f,
        FontCollection? fonts = null)
    {
        var textEngine = new DefaultTextEngine(fonts ?? new FontCollection());
        var pipeline = new RenderPipeline(textEngine) { IncludeAppStyleSheets = true };
        pipeline.SetViewport(new Size(width, height), scale);
        var clock = new ManualUIClock();
        var backend = new SoftwareRenderBackend();
        var root = new UIRoot { Pipeline = pipeline, Clock = clock };
        root.Mount(node);
        var harness = new TestHarness(pipeline, clock, backend, root);
        harness.RunFrames();
        return harness;
    }

    private sealed class TestHarness : IDisposable
    {
        public RenderPipeline Pipeline { get; }
        public ManualUIClock Clock { get; }
        public SoftwareRenderBackend Backend { get; }
        public UIRoot Root { get; }

        public TestHarness(RenderPipeline pipeline, ManualUIClock clock, SoftwareRenderBackend backend, UIRoot root)
        {
            Pipeline = pipeline;
            Clock = clock;
            Backend = backend;
            Root = root;
        }

        public void RunFrames()
        {
            for (int i = 0; i < 12; i++)
            {
                Root.RunFrame();
                if (!Root.NeedsFrame) return;
            }
        }

        public Bitmap RenderBitmap(Color clear)
        {
            RunFrames();
            var px = PixelSize.FromSize(Pipeline.Viewport, Pipeline.Scale);
            using var target = (BitmapRenderTarget)Backend.CreateOffscreenTarget(px, Pipeline.Scale);
            target.Render(Pipeline.Frame, new RenderOptions(clear));
            var copy = new Bitmap(px, target.Bitmap.Format);
            for (int y = 0; y < px.Height; y++)
            {
                target.Bitmap.GetRow(y).CopyTo(copy.GetRow(y));
            }
            copy.Invalidate();
            return copy;
        }

        public Bitmap SavePng(string path, Color clear)
        {
            var bmp = RenderBitmap(clear);
            File.WriteAllBytes(path, PngCodec.Encode(bmp));
            return bmp;
        }

        public void Dispose()
        {
            Root.Unmount();
            Backend.Dispose();
        }
    }
}
