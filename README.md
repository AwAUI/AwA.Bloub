# AwA.Bloub

[简体中文](README.zh-CN.md) · **[Live NetWasm Playground](https://awaui.com/bloub)** · [AwAUI Docs](https://awaui.com/docs/bloub)

Pure-C# [AwAUI](https://github.com/AwAUI/AwAUI) port of [meowsora/bloub](https://github.com/meowsora/bloub) — expressive, animated AI agent avatars. Built with zero reflection, full NativeAOT / IL Trimming support, and multi-platform rendering across **Desktop (Windows / macOS / Linux)**, **WebAssembly (NetWasm + WebGL2)**, and **Mobile / HarmonyOS**.

![Flat blue cloud, plush orange octopus, holographic ghost sticker, and turquoise LED matrix squircle rendered by AwA.Bloub](.github/bloub.png)

## Live Demo

Try every shape, color, expression, camera view, continuous state, one-shot gesture, and interactive plush fur brushing directly in your browser (compiled to standalone WebAssembly via `NetWasm.Sdk`):

- **Interactive Playground**: https://awaui.com/bloub
- **Dark theme**: https://awaui.com/bloub?dark=1
- **FPS overlay**: https://awaui.com/bloub?fps=1

## Features

- **14 shapes** include `Circle`, `Triangle`, `Diamond`, `Squircle`, `Capsule`, `Hexagon`, `Pebble`, `Cloud`, `Droplet`, `Ghost`, `Spark`, `Pentagon`, `Octopus`, `Flower`.
- **11 theme-aware colors** include `Ink`, `Brown`, `Red`, `Orange`, `Amber`, `Green`, `Turquoise`, `Blue`, `Purple`, `Pink`, `Gray`.
- **9 expressions** include `Natural`, `Focus`, `Curious`, `Unsure`, `Smile`, `Surprise`, `Concern`, `Firm`, `Drowsy`. Gaze options are `Auto`, `Center`, `Up`, `Side`.
- **6 Continuous States**: `Idle`, `Listen`, `Think`, `Work`, `Speak`, `Sleep`.
- **10 One-Shot Gestures**: `Nod`, `Shake`, `Tilt`, `Glance`, `Startle`, `Hop`, `Laugh`, `Wink`, `Peek`, `Stretch`.
- **4 Material Finishes + Custom Materials**:
  - `Flat` — crisp vector rendering on AwAUI `DrawingContext`.
  - `Plush` — multi-layer SIMD-mipmapped fur coat, 10,800 live guard hairs, textured felt eyes, and interactive pointer combing & pressing (`brush: true`).
  - `Sticker` — glossy holographic foil with angle-shifted iridescence, paper die-cut border, corner peel, and twinkling stars.
  - `Matrix` — backlit dot-matrix LED grid with optical pitch scaling and glowing specular cores.
- **Voice and timing** use `Level` for normalized amplitude and `Speech` for audio time and accent timestamps.
- **Full Custom Authoring**: Define your own shapes (`BloubShapes.Define`), colors (`BloubColors.Define`), expressions (`BloubExpressions.Define`), continuous states (`BloubStates.Define`), one-shot actions (`BloubActions.Define`), and custom materials (`BloubMaterials.Define`).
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
    private IBloubBotHandle? _bot;

    private void Bind(IBloubBotHandle? handle) => _bot = handle;

    protected override Node Build() => new BloubBot
    {
        HandleRef = Bind,
        Shape = BloubShapeId.Flower,
        Material = BloubMaterialId.Matrix,
        Color = BloubColorId.Ink,
        Expression = BloubExpressionId.Natural,
        State = IsThinking ? BloubStateId.Think : BloubStateId.Idle,
        Theme = BloubTheme.Dark,
        Size = 128,
        Follow = !IsThinking,
        OnClick = _ => _bot?.Play(BloubActionId.Wink),
    };
}
```

### 2. Gestures, direction and voice

`HandleRef` receives the mounted player and clears it on detach. In an event handler, call `_bot?.Play(BloubActionId.Glance, ActionDirection.Left)` to glance left. Only Shake, Glance and Peek take a side. Omit the direction for Auto. `ActionInfo.Direction` describes the automatic policy for each gesture.

The last request before the next frame wins. Paused and sleeping avatars ignore gestures. `_bot?.Replay()` cancels the gesture and resets the clock, preserving `Paused`. The Playground also turns off pause when you press Replay.

If a custom gesture throws during playback, the affected avatar stops and reports `BloubRenderStatus.Error` through `OnRenderStatus`. Other avatars keep running. Call `Replay()` or play a valid gesture to recover.

For speech, provide a level from 0 to 1 and optional accent times in seconds.

```csharp
var speakingBot = new BloubBot
{
    State = BloubStateId.Speak,
    Level = 0.6,
    Speech = new SpeechTiming { Time = 0.32, Accents = [0.5, 1.2] },
};
```

### 3. Switching Materials

```csharp
// Crisp vector
Material = BloubMaterialId.Flat

// Interactive plush with fur combing enabled
Material = BloubMaterials.Plush(brush: true)

// Holographic sticker
Material = BloubMaterialId.Sticker

// LED dot matrix
Material = BloubMaterialId.Matrix
```

### 4. Custom Authoring

```csharp
var wave = BloubShapes.Define(new ShapeOptions
{
    Name = "wave",
    Radius = angle => 1 + 0.08 * System.Math.Cos(5 * angle),
    Color = BloubColorId.Purple,
});

var mint = BloubColors.Define(new ColorOptions
{
    Body = "#34d399", Eyes = "#064e3b",
    DarkBody = "#6ee7b7", DarkEyes = "#022c22",
});

var proud = BloubExpressions.Define(new ExpressionOptions
{
    From = BloubExpressionId.Smile,
    Both = new EyePatch(Open: 0.9),
});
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
| `Shape` | `ShapeValue` | `BloubShapeId.Circle` | Built-in `BloubShapeId` or custom shape from `BloubShapes.Define`. |
| `Material` | `MaterialValue` | `BloubMaterialId.Flat` | `Flat`, `Plush` / `BloubMaterials.Plush(brush)`, `Sticker`, `Matrix`, or custom renderer. |
| `Color` | `ColorValue?` | `null` (shape default) | Built-in `BloubColorId` or custom palette from `BloubColors.Define`. |
| `Expression` | `ExpressionValue` | `BloubExpressionId.Natural` | Facial expression preset or custom expression. |
| `View` | `ViewValue` | `BloubView.Auto` | Camera perspective (`Auto`, `Center`, `Up`, `Side`). |
| `State` | `StateValue` | `BloubStateId.Idle` | Continuous animation state (`Idle`, `Listen`, `Think`, `Work`, `Speak`, `Sleep`, or custom). |
| `Theme` | `BloubTheme` | `BloubTheme.Light` | Color theme (`Light` or `Dark`). |
| `Size` | `float` | `320` | Width & height in CSS pixels. |
| `Follow` | `bool` | `false` | Enables smooth gaze tracking toward the pointer. |
| `Paused` | `bool` | `false` | Freezes simulation clock while preserving the current pose. |
| `Level` | `double?` | `null` | Voice amplitude for Listen and Speak. |
| `Speech` | `SpeechTiming?` | `null` | Audio position, accent timestamps and end flag. |
| `OnClick` | `Action<PointerEvent>?` | `null` | Pointer click callback. |
| `OnRenderStatus` | `Action<BloubRenderStatus, Exception?>?` | `null` | Reports status changes and the cause of a playback failure. |
| `HandleRef` | `Action<IBloubBotHandle?>?` | `null` | Receives the mounted player and clears it on detach. |
| `Play(action, direction = null)` | `void` | — | Queue a built-in or custom gesture. |
| `Replay()` | `void` | — | Reset playback and material state. |

## Build, Test & Run

The desktop and NetWasm samples open with Flower, Matrix, 128 px and Thinking in dark mode. Use `--light` on desktop or `?theme=light` in the browser. Below 960 px, open **Avatar settings** to access the controls.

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
