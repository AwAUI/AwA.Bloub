# AwA.Bloub

[English](README.md) · **[在线 NetWasm 交互体验](https://awaui.com/bloub)** · [AwAUI 官方文档](https://awaui.com/zh-CN/docs/bloub)

基于纯 C# [AwAUI](https://github.com/AwAUI/AwAUI) 实现的 [meowsora/bloub](https://github.com/meowsora/bloub) 完整组件库 —— 为 AI Agent 提供带动画的头像。零反射、全面兼容 NativeAOT / IL Trimming，支持 **桌面端（Windows / macOS / Linux）**、**浏览器（NetWasm + WebGL2）** 以及 **移动端 / 鸿蒙 HarmonyOS**。

![AwA.Bloub 渲染效果：扁平蓝色云朵、橙色毛绒章鱼、全息贴纸幽灵与青绿色 LED 点阵方圆](.github/bloub.png)

## 在线体验（NetWasm）

无需安装任何环境，直接在浏览器中体验全部 14 种造型、11 套双主题配色、9 种表情、4 种视角、6 种持续状态、10 种一次性动作，以及毛绒材质的实时梳毛交互：

- **在线 Playground**：https://awaui.com/bloub
- **深色主题直达**：https://awaui.com/bloub?dark=1
- **帧率浮窗**：https://awaui.com/bloub?fps=1

## 核心特性

- **14 种造型**包括 `Circle`、`Triangle`、`Diamond`、`Squircle`、`Capsule`、`Hexagon`、`Pebble`、`Cloud`、`Droplet`、`Ghost`、`Spark`、`Pentagon`、`Octopus`、`Flower`。
- **11 种明暗自适应配色**包括 `Ink`、`Brown`、`Red`、`Orange`、`Amber`、`Green`、`Turquoise`、`Blue`、`Purple`、`Pink`、`Gray`。
- **9 种表情**包括 `Natural`、`Focus`、`Curious`、`Unsure`、`Smile`、`Surprise`、`Concern`、`Firm`、`Drowsy`。视线选项有 `Auto`、`Center`、`Up`、`Side`。
- **6 种持续状态**：`Idle`（待机）、`Listen`（聆听）、`Think`（思考）、`Work`（处理）、`Speak`（说话）、`Sleep`（休眠）。
- **10 种一次性手势动作**：`Nod`、`Shake`、`Tilt`、`Glance`、`Startle`、`Hop`、`Laugh`、`Wink`、`Peek`、`Stretch`。
- **4 种内置材质 + 自定义材质**：
  - `Flat` — 矢量高清绘制，零额外像素缓冲区开销。
  - `Plush` — 多层 SIMD Mipmap 绒毛底图 + 10,800 根实时护毛 + 毛毡质感眼睛，支持鼠标/触摸拖拽梳毛与按压回弹（`brush: true`）。
  - `Sticker` — 随视角与倾角变色的全息镭射贴纸，带模切白边、折角卷边与闪烁星芒。
  - `Matrix` — LED 点阵像素屏，按物理尺寸自适应像素间距并呈现微透镜高光与余辉。
- **语音与节奏**通过 `Level` 接收归一化音量，通过 `Speech` 接收音频时间和重音时间点。
- **完整自定义扩展**：提供 `BloubShapes.Define`、`BloubColors.Define`、`BloubExpressions.Define`、`BloubStates.Define`、`BloubActions.Define`、`BloubMaterials.Define`。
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

### 2. 手势方向与语音节奏

`HandleRef` 在组件挂载后返回当前播放器，卸载时传入 `null`。在事件回调中调用 `_bot?.Play(BloubActionId.Glance, ActionDirection.Left)` 即可向左侧看。只有 Shake、Glance 和 Peek 接受左右方向，省略方向会自动选边。可通过 `ActionInfo.Direction` 查看各动作的自动选边规则。

一帧内多次调用 `Play` 时，最后一个动作生效。暂停或休眠时会忽略新动作。`_bot?.Replay()` 会取消当前动作并重置时钟，保留组件的 `Paused` 设置。Playground 中的重播按钮还会解除暂停。

自定义手势播放时抛出异常，当前头像会停止并通过 `OnRenderStatus` 报告 `BloubRenderStatus.Error`，其他头像继续播放。调用 `Replay()` 或播放一个有效手势即可恢复。

语音强度取值为 0 到 1，可选的音频位置和重音时间点均以秒为单位。

```csharp
var speakingBot = new BloubBot
{
    State = BloubStateId.Speak,
    Level = 0.6,
    Speech = new SpeechTiming { Time = 0.32, Accents = [0.5, 1.2] },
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
| `Shape` | `ShapeValue` | `BloubShapeId.Circle` | 内置造型或 `BloubShapes.Define` 自定义造型。 |
| `Material` | `MaterialValue` | `BloubMaterialId.Flat` | `Flat`、`Plush` / `BloubMaterials.Plush(brush)`、`Sticker`、`Matrix` 或自定义材质。 |
| `Color` | `ColorValue?` | `null`（跟随造型默认） | 内置 `BloubColorId` 或 `BloubColors.Define` 自定义配色。 |
| `Expression` | `ExpressionValue` | `BloubExpressionId.Natural` | 表情预设或自定义表情。 |
| `View` | `ViewValue` | `BloubView.Auto` | 观察视角（`Auto`、`Center`、`Up`、`Side`）。 |
| `State` | `StateValue` | `BloubStateId.Idle` | 持续动画状态（`Idle`、`Listen`、`Think`、`Work`、`Speak`、`Sleep` 或自定义）。 |
| `Theme` | `BloubTheme` | `BloubTheme.Light` | 配色主题（`Light` / `Dark`）。 |
| `Size` | `float` | `320` | 组件宽高（CSS 像素）。 |
| `Follow` | `bool` | `false` | 是否开启指针视线追踪。 |
| `Paused` | `bool` | `false` | 冻结时间推进并保持当前姿态。 |
| `Level` | `double?` | `null` | 倾听和说话时的语音强度。 |
| `Speech` | `SpeechTiming?` | `null` | 音频位置、重音时间点和结束标记。 |
| `OnClick` | `Action<PointerEvent>?` | `null` | 点击回调。 |
| `OnRenderStatus` | `Action<BloubRenderStatus, Exception?>?` | `null` | 报告渲染状态变化和播放失败的原因。 |
| `HandleRef` | `Action<IBloubBotHandle?>?` | `null` | 挂载时接收播放器，卸载时清空。 |
| `Play(action, direction = null)` | `void` | — | 请求播放内置或自定义手势。 |
| `Replay()` | `void` | — | 重置播放进度和材质状态。 |

## 构建与运行

桌面端和 NetWasm 示例默认展示深色主题的 128 px 点阵花朵，状态为思考。桌面端使用 `--light`，浏览器使用 `?theme=light` 可切换为浅色主题。窗口宽度小于 960 px 时，点击 **Avatar settings** 打开设置面板。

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
