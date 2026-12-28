# AwA.Bloub

Pure-C# [AwAUI](https://github.com/AwAUI/AwAUI) port of [meowsora/bloub](https://github.com/meowsora/bloub) — animated AI agent avatars with 100% API and visual parity across headless engine sampling, all 14 shapes, 11 theme-aware colors, 9 expressions, 4 camera views, 6 continuous states, 10 one-shot gestures, voice & speech accent synchronization, pointer tracking, and all 4 material finishes (`Flat`, `Plush` with interactive fur brushing, holographic `Sticker`, and LED `Matrix`) plus custom materials.

![Flat blue cloud, plush orange octopus, holographic ghost sticker, and turquoise LED matrix squircle rendered by AwA.Bloub](.github/bloub.png)

## Packages

| Project | Purpose |
| --- | --- |
| `src/AwA.Bloub.Core` (`AwAUI.Bloub.Core`) | Headless animation engine (`BloubEngine.Create`), catalog presets, custom authoring (`BloubShapes.Define`, `BloubColors.Define`, `BloubExpressions.Define`, `BloubStates.Define`, `BloubActions.Define`). Zero UI dependencies. |
| `src/AwA.Bloub` (`AwAUI.Bloub`) | `<BloubBot>` AwAUI component, interactive pointer follow & plush brushing, zero-DOM-rebuild 60fps `DrawingSurface` loop, and pure-managed AOT-compatible renderers for `Flat`, `Plush`, `Sticker`, `Matrix`, and custom materials. |
| `samples/AwA.Bloub.Playground` | Interactive AwAUI desktop Playground showcasing every shape, material, color, expression, view, state, action, theme, and plush brushing. |
| `tests/AwA.Bloub.Tests` | Unit, component lifecycle, and headless visual PNG verification tests. |

## Quick Start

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
            Size = 128,
            State = IsThinking ? BloubStateId.Think : BloubStateId.Idle,
            Follow = true,
            OnClick = _ => _bot?.Play(BloubActionId.Wink),
        };
        _bot = bot;
        return bot;
    }
}
```

## Headless Engine

```csharp
using AwA.Bloub;

var engine = BloubEngine.Create(new EngineOptions
{
    Shape = BloubShapeId.Cloud,
    State = BloubStateId.Think,
});
engine.Play(BloubActionId.Wink, now: 1.0);
Frame frame = engine.Sample(now: 1.16, size: 128);
```

## Build & Run

```bash
dotnet build AwA.Bloub.slnx
dotnet test tests/AwA.Bloub.Tests/AwA.Bloub.Tests.csproj
dotnet run --project samples/AwA.Bloub.Playground/AwA.Bloub.Playground.csproj
```

## License

MIT License. Based on [meowsora/bloub](https://github.com/meowsora/bloub) (MIT).
