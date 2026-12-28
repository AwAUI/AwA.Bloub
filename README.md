# AwA.Bloub

[简体中文](README.zh-CN.md) · **[Live NetWasm Playground](https://awaui.com/bloub)** · [AwAUI Docs](https://awaui.com/docs/bloub)

Pure-C# [AwAUI](https://github.com/AwAUI/AwAUI) port of [meowsora/bloub](https://github.com/meowsora/bloub) — expressive, animated AI agent avatars with 100% API and visual parity. Built with zero reflection, full NativeAOT / IL Trimming support, and multi-platform rendering across **Desktop (Windows / macOS / Linux)**, **WebAssembly (NetWasm + WebGL2)**, and **Mobile / HarmonyOS**.

![Flat blue cloud, plush orange octopus, holographic ghost sticker, and turquoise LED matrix squircle rendered by AwA.Bloub](.github/bloub.png)

## Live Demo

Try every shape, color, expression, camera view, continuous state, one-shot gesture, and interactive plush fur brushing directly in your browser (compiled to standalone WebAssembly via `NetWasm.Sdk`):

- **Interactive Playground**: https://awaui.com/bloub
- **Dark theme**: https://awaui.com/bloub?dark=1
- **FPS overlay**: https://awaui.com/bloub?fps=1

## Features

- **14 Organic Shapes**: `Cloud`, `Star`, `Hex`, `Clover`, `Squircle`, `Ghost`, `Sparkle`, `Octopus`, `Drop`, `Teardrop`, `Puddle`, `Pebble`, `Sprout`, `Gem` — exact SVG cubic Bézier contour sampling (512 radial samples).
- **11 Theme-Aware Colors**: `Blue`, `Slate`, `Turquoise`, `Violet`, `Magenta`, `Coral`, `Orange`, `Amber`, `Green`, `Indigo`, `Pink` — automatically adapts body & eye palettes for Light and Dark themes.
- **9 Expressions & 4 Camera Views**: `Natural`, `Happy`, `Warm`, `Surprised`, `Curious`, `Sad`, `Puzzled`, `Wry`, `Suspicious`; views `Auto`, `Front`, `Side`, `Tilt` with automatic optical sizing for small icons.
- **6 Continuous States**: `Idle`, `Listen`, `Think`, `Work`, `Speak`, `Sleep`.
- **10 One-Shot Gestures**: `Nod`, `Shake`, `Tilt`, `Glance`, `Startle`, `Hop`, `Laugh`, `Wink`, `Peek`, `Stretch`.
- **4 Material Finishes + Custom Materials**:
  - `Flat` — crisp vector rendering on AwAUI `DrawingContext`.
  - `Plush` — multi-layer SIMD-mipmapped fur coat, 10,800 live guard hairs, textured felt eyes, and interactive pointer combing & pressing (`brush: true`).
  - `Sticker` — glossy holographic foil with angle-shifted iridescence, paper die-cut border, corner peel, and twinkling stars.
  - `Matrix` — backlit dot-matrix LED grid with optical pitch scaling and glowing specular cores.
- **Voice & Speech Accent Sync**: Feed real-time microphone/TTS RMS via `Voice` (0..1) or drive live text cadence with `Speech` (tracks words/punctuation into natural speaking motion).
- **Full Custom Authoring**: Define your own shapes (`BloubShapes.Define`), colors (`BloubColors.Define`), expressions (`BloubExpressions.Define`), continuous states (`BloubStates.Define`), one-shot actions (`BloubActions.Define`), and custom materials (`BloubMaterials.Custom`).
- **60fps Zero-Rebuild Architecture**: Shared lockstep `BloubScheduler` per `UIRoot`, 256×256 cached body SDFs, LUT-accelerated shader math, and zero DOM rebuilds per frame.

## Packages

| Project / Package | Purpose |
| --- | --- |
| `src/AwA.Bloub.Core` (`AwAUI.Bloub.Core`) | Headless animation engine (`BloubEngine.Create`), built-in catalog presets, and custom authoring APIs. Zero UI dependencies; runs anywhere .NET runs. |
| `src/AwA.Bloub` (`AwAUI.Bloub`) | `<BloubBot>` AwAUI component, interactive pointer tracking & plush brushing, shared `BloubScheduler`, and pure-managed AOT-compatible renderers for `Flat`, `Plush`, `Sticker`, `Matrix`, and custom materials. |
| `samples/AwA.Bloub.Playground` | Desktop interactive Playground (`AwAUI.Desktop.App`). |
| `samples/AwA.Bloub.Playground.NetWasm` | Standalone browser WebAssembly Playground (`NetWasm.Sdk`, `net10.0-netwasm`, WebGL2 + Canvas fallback). |
| `tests/AwA.Bloub.Tests` | Unit, lifecycle, performance benchmark, and headless visual PNG verification tests. |

## Quick Start

### 1. Basic `<BloubBot>` Component

```csharp
using AwA.Bloub;
using AwAUI.UI;

public sealed class AgentAvatar : Component
{
    public bool IsThinking { get; set; }
    private BloubBot? _bot;

    protected override Node Build()
    {
        var bot = new BloubBot
        {
            Shape = BloubShapeId.Cloud,
            Material = BloubMaterials.Plush(brush: true),
            Color = BloubColorId.Orange,
            Expression = BloubExpressionId.Natural,
            State = IsThinking ? BloubStateId.Think : BloubStateId.Idle,
            Theme = BloubTheme.Light,
            Size = 128,
            Follow = true,
            OnClick = _ => _bot?.Play(BloubActionId.Wink),
        };
        _bot = bot;
        return bot;
    }
}
```

### 2. Triggering Gestures & Voice / Speech Sync

```csharp
// Trigger a one-shot gesture at any time
bot.Play(BloubActionId.Nod);
bot.Play(BloubActionId.Laugh);
bot.Play(BloubActionId.Startle);

// Drive speaking motion from an audio RMS level (0..1)
var speakingBot = new BloubBot
{
    Shape = BloubShapeId.Octopus,
    State = BloubStateId.Speak,
    Voice = currentAudioLevel,
};

// Or sync directly to streaming assistant text
var streamingBot = new BloubBot
{
    Shape = BloubShapeId.Ghost,
    State = BloubStateId.Speak,
    Speech = currentAssistantTranscript,
};
```

### 3. Switching Materials

```csharp
// Crisp vector
Material = BloubMaterialId.Flat

// Interactive plush with fur combing enabled (default) or disabled
Material = BloubMaterials.Plush(brush: true)

// Holographic sticker
Material = BloubMaterialId.Sticker

// LED dot matrix
Material = BloubMaterialId.Matrix
```

### 4. Custom Authoring

```csharp
// Custom shape from an SVG path
var diamond = BloubShapes.Define("diamond", "M 0 -1 L 1 0 L 0 1 L -1 0 Z", BloubColorId.Violet);

// Custom light/dark color palette
var mint = BloubColors.Define(
    lightBody: "#34d399", lightEyes: "#064e3b",
    darkBody: "#6ee7b7",  darkEyes: "#022c22");

// Custom expression, continuous state, or one-shot gesture
var proud = BloubExpressions.Define(baseExpression: BloubExpressionId.Happy, smile: 0.9, squint: 0.25);
```

### 5. Headless Animation Engine (`AwAUI.Bloub.Core`)

Use `BloubEngine.Create` when rendering to your own canvas, GPU shader, video encoder, or server-side snapshot pipeline:

```csharp
using AwA.Bloub;

var engine = BloubEngine.Create(new EngineOptions
{
    Shape = BloubShapeId.Cloud,
    State = BloubStateId.Think,
});

engine.Play(BloubActionId.Wink, now: 1.0);
Frame frame = engine.Sample(now: 1.16, size: 128);
// frame.Body.Radii (512 radial samples), frame.Eyes (closed polygon paths), frame.Transform
```

## `<BloubBot>` Properties & Methods

| Member | Type | Default | Description |
| --- | --- | --- | --- |
| `Shape` | `ShapeValue` | `BloubShapeId.Cloud` | Built-in `BloubShapeId` or custom shape from `BloubShapes.Define`. |
| `Material` | `MaterialValue` | `BloubMaterialId.Flat` | `Flat`, `Plush` / `BloubMaterials.Plush(brush)`, `Sticker`, `Matrix`, or custom renderer. |
| `Color` | `ColorValue?` | `null` (shape default) | Built-in `BloubColorId` or custom palette from `BloubColors.Define`. |
| `Expression` | `ExpressionValue` | `BloubExpressionId.Natural` | Facial expression preset or custom expression. |
| `View` | `BloubView` | `BloubView.Auto` | Camera perspective (`Auto`, `Front`, `Side`, `Tilt`). |
| `State` | `StateValue` | `BloubStateId.Idle` | Continuous animation state (`Idle`, `Listen`, `Think`, `Work`, `Speak`, `Sleep`, or custom). |
| `Theme` | `BloubTheme` | `BloubTheme.Light` | Color theme (`Light` or `Dark`). |
| `Size` | `float` | `120` | Width & height in CSS pixels. |
| `Follow` | `bool` | `true` | Enables smooth gaze tracking toward the pointer. |
| `Paused` | `bool` | `false` | Freezes simulation clock while preserving the current pose. |
| `Voice` | `double?` | `null` | Real-time voice amplitude (`0..1`) for speech cadence modulation. |
| `Speech` | `string?` | `null` | Streaming text transcript for automatic speech accent tracking. |
| `OnClick` | `Action<PointerEventArgs>?` | `null` | Pointer click callback. |
| `Play(action)` | `void` | — | Plays a one-shot gesture (`BloubActionId` or custom action). |

## Build, Test & Run

```bash
# Build & test core + UI libraries
dotnet build AwA.Bloub.slnx
dotnet test tests/AwA.Bloub.Tests/AwA.Bloub.Tests.csproj -c Release

# Run Desktop Playground
dotnet run --project samples/AwA.Bloub.Playground/AwA.Bloub.Playground.csproj -c Release

# Publish standalone NetWasm browser Playground (requires AwAUI repo sibling or -p:AwAUIRoot=...)
dotnet publish samples/AwA.Bloub.Playground.NetWasm/AwA.Bloub.Playground.NetWasm.csproj -c Release
```

## License

MIT License. Based on [meowsora/bloub](https://github.com/meowsora/bloub) (MIT).
