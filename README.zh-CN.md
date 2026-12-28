# AwA.Bloub

[English](README.md) · **[在线 NetWasm 交互体验](https://awaui.com/bloub)** · [AwAUI 官方文档](https://awaui.com/zh-CN/docs/bloub)

基于纯 C# [AwAUI](https://github.com/AwAUI/AwAUI) 实现的 [meowsora/bloub](https://github.com/meowsora/bloub) 完整组件库 —— 提供 100% API 与视觉对等的动画 AI Agent 形象组件。零反射、全面兼容 NativeAOT / IL Trimming，支持 **桌面端（Windows / macOS / Linux）**、**浏览器（NetWasm + WebGL2）** 以及 **移动端 / 鸿蒙 HarmonyOS**。

![AwA.Bloub 渲染效果：扁平蓝色云朵、橙色毛绒章鱼、全息贴纸幽灵与青绿色 LED 点阵方圆](.github/bloub.png)

## 在线体验（NetWasm）

无需安装任何环境，直接在浏览器中体验全部 14 种造型、11 套双主题配色、9 种表情、4 种视角、6 种持续状态、10 种一次性动作，以及毛绒材质的实时梳毛交互：

- **在线 Playground**：https://awaui.com/bloub
- **深色主题直达**：https://awaui.com/bloub?dark=1
- **帧率浮窗**：https://awaui.com/bloub?fps=1

## 核心特性

- **14 种有机造型**：`Cloud`、`Star`、`Hex`、`Clover`、`Squircle`、`Ghost`、`Sparkle`、`Octopus`、`Drop`、`Teardrop`、`Puddle`、`Pebble`、`Sprout`、`Gem`（512 采样点精确 SVG 三次贝塞尔轮廓）。
- **11 套明暗自适应配色**：`Blue`、`Slate`、`Turquoise`、`Violet`、`Magenta`、`Coral`、`Orange`、`Amber`、`Green`、`Indigo`、`Pink`，自动区分浅色与深色主题下的主体与眼睛色彩。
- **9 种表情 & 4 种视角**：`Natural`、`Happy`、`Warm`、`Surprised`、`Curious`、`Sad`、`Puzzled`、`Wry`、`Suspicious`；视角支持 `Auto`、`Front`、`Side`、`Tilt`，并按组件尺寸自动进行光学微调。
- **6 种持续状态**：`Idle`（待机）、`Listen`（聆听）、`Think`（思考）、`Work`（处理）、`Speak`（说话）、`Sleep`（休眠）。
- **10 种一次性手势动作**：`Nod`、`Shake`、`Tilt`、`Glance`、`Startle`、`Hop`、`Laugh`、`Wink`、`Peek`、`Stretch`。
- **4 种内置材质 + 自定义材质**：
  - `Flat` — 矢量高清绘制，零额外像素缓冲区开销。
  - `Plush` — 多层 SIMD Mipmap 绒毛底图 + 10,800 根实时护毛 + 毛毡质感眼睛，支持鼠标/触摸拖拽梳毛与按压回弹（`brush: true`）。
  - `Sticker` — 随视角与倾角变色的全息镭射贴纸，带模切白边、折角卷边与闪烁星芒。
  - `Matrix` — LED 点阵像素屏，按物理尺寸自适应像素间距并呈现微透镜高光与余辉。
- **语音能量 & 文本流同步**：支持实时传入音频 RMS 振幅（`Voice` `0..1`）或流式输出文本（`Speech`），自动驱动自然口型与说话韵律。
- **完整自定义扩展**：提供 `BloubShapes.Define`、`BloubColors.Define`、`BloubExpressions.Define`、`BloubStates.Define`、`BloubActions.Define`、`BloubMaterials.Custom`。
- **极限 60fps 性能**：每个 `UIRoot` 共享锁步 `BloubScheduler`、256×256 缓存轮廓 SDF、LUT 加速着色数学、零 DOM 重建渲染循环。

## 包结构

| 项目 / 包名 | 说明 |
| --- | --- |
| `src/AwA.Bloub.Core`（`AwAUI.Bloub.Core`） | 无头动画采样引擎（`BloubEngine.Create`）、内置预设库与自定义定义 API。零 UI 依赖。 |
| `src/AwA.Bloub`（`AwAUI.Bloub`） | `<BloubBot>` AwAUI 组件、指针跟随与毛绒梳毛交互、共享调度器，以及 `Flat` / `Plush` / `Sticker` / `Matrix` 与自定义材质渲染器。 |
| `samples/AwA.Bloub.Playground` | 桌面端交互式 Playground（`AwAUI.Desktop.App`）。 |
| `samples/AwA.Bloub.Playground.NetWasm` | 浏览器端独立 NetWasm Playground（`NetWasm.Sdk`，`net10.0-netwasm`，WebGL2 + Canvas 回退）。 |
| `tests/AwA.Bloub.Tests` | 单元测试、生命周期测试、性能基准与无头视觉 PNG 验证测试。 |

## 快速上手

### 1. 基础组件用法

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

### 2. 触发手势与语音 / 流式文本同步

```csharp
// 随时触发一次性动作
bot.Play(BloubActionId.Nod);
bot.Play(BloubActionId.Laugh);
bot.Play(BloubActionId.Startle);

// 通过实时语音振幅（0..1）驱动说话节奏
var speakingBot = new BloubBot
{
    Shape = BloubShapeId.Octopus,
    State = BloubStateId.Speak,
    Voice = currentAudioLevel,
};

// 或直接绑定 AI 流式输出文本
var streamingBot = new BloubBot
{
    Shape = BloubShapeId.Ghost,
    State = BloubStateId.Speak,
    Speech = currentAssistantTranscript,
};
```

### 3. 无头引擎（`AwAUI.Bloub.Core`）

如果希望将 Bloub 渲染到自定义画布、GPU 着色器、视频管线或服务端截图，可直接使用无头引擎：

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

## `<BloubBot>` 常用属性与方法

| 成员 | 类型 | 默认值 | 说明 |
| --- | --- | --- | --- |
| `Shape` | `ShapeValue` | `BloubShapeId.Cloud` | 内置造型或 `BloubShapes.Define` 自定义造型。 |
| `Material` | `MaterialValue` | `BloubMaterialId.Flat` | `Flat`、`Plush` / `BloubMaterials.Plush(brush)`、`Sticker`、`Matrix` 或自定义材质。 |
| `Color` | `ColorValue?` | `null`（跟随造型默认） | 内置 `BloubColorId` 或 `BloubColors.Define` 自定义配色。 |
| `Expression` | `ExpressionValue` | `BloubExpressionId.Natural` | 表情预设或自定义表情。 |
| `View` | `BloubView` | `BloubView.Auto` | 观察视角（`Auto`、`Front`、`Side`、`Tilt`）。 |
| `State` | `StateValue` | `BloubStateId.Idle` | 持续动画状态（`Idle`、`Listen`、`Think`、`Work`、`Speak`、`Sleep` 或自定义）。 |
| `Theme` | `BloubTheme` | `BloubTheme.Light` | 配色主题（`Light` / `Dark`）。 |
| `Size` | `float` | `120` | 组件宽高（CSS 像素）。 |
| `Follow` | `bool` | `true` | 是否开启指针视线追踪。 |
| `Paused` | `bool` | `false` | 冻结时间推进并保持当前姿态。 |
| `Voice` | `double?` | `null` | 实时音频能量（`0..1`）。 |
| `Speech` | `string?` | `null` | 流式文本，自动提取说话重音与停顿。 |
| `OnClick` | `Action<PointerEventArgs>?` | `null` | 点击回调。 |
| `Play(action)` | `void` | — | 播放一次性动作（`BloubActionId` 或自定义动作）。 |

## 构建与运行

```bash
# 编译与测试
dotnet build AwA.Bloub.slnx
dotnet test tests/AwA.Bloub.Tests/AwA.Bloub.Tests.csproj -c Release

# 启动桌面 Playground
dotnet run --project samples/AwA.Bloub.Playground/AwA.Bloub.Playground.csproj -c Release

# 发布 NetWasm 浏览器版本（需要同级 AwAUI 源码目录或传入 -p:AwAUIRoot=...）
dotnet publish samples/AwA.Bloub.Playground.NetWasm/AwA.Bloub.Playground.NetWasm.csproj -c Release
```

## 许可证

MIT License，基于 [meowsora/bloub](https://github.com/meowsora/bloub)（MIT）。
