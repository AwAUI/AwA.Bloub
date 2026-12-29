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

public sealed class BloubComponentAndVisualTests
{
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

    private static TestHarness CreateHarness(float width, float height, Node node, float scale = 1f)
    {
        var fonts = new FontCollection();
        var textEngine = new DefaultTextEngine(fonts);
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
