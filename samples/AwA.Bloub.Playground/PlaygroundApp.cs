using System;
using System.Collections.Generic;
using System.IO;
using AwAUI;
using AwAUI.Icons.Lucide;
using AwAUI.Platform;
using AwAUI.Svg;
using AwAUI.Text;
using AwAUI.UI;

namespace AwA.Bloub.Playground;

public sealed class BloubPlaygroundApp(bool initialDark = true) : Application
{
    protected override Node CreateMainView() => new PlaygroundView(initialDark);

    protected override void ConfigureMainWindow(WindowOptions options)
    {
        options.Title = "Bloub · Playground";
        options.Size = new Size(1240, 820);
    }

    internal static Stream Resource(string file) =>
        typeof(BloubPlaygroundApp).Assembly.GetManifestResourceStream("Playground." + file)
        ?? throw new InvalidOperationException("Missing Playground resource " + file);

    public static void RegisterFonts(FontCollection fonts)
    {
        foreach (string file in new[] { "Geist.ttf", "GeistMono.ttf", "NotoSansSC.ttf" })
        {
            using var stream = Resource(file);
            byte[] bytes = new byte[stream.Length];
            stream.ReadExactly(bytes);
            fonts.Register(bytes);
        }
        fonts.SetGenericFamily("sans-serif", "Geist", "Noto Sans SC");
        fonts.SetGenericFamily("system-ui", "Geist", "Noto Sans SC");
        fonts.SetGenericFamily("monospace", "Geist Mono");
    }
}

internal sealed partial class PlaygroundView(bool initialDark) : Component
{
    private const int RailWidth = 316;
    private static readonly string Styles = LoadStyles();
    private readonly State<bool> _dark = new(initialDark);
    private readonly State<bool> _chinese = new(false);
    private readonly State<bool> _sheet = new(false);
    private readonly State<bool> _paused = new(false);
    private readonly State<BloubShapeId> _shape = new(BloubShapeId.Flower);
    private readonly State<BloubMaterialId> _material = new(BloubMaterialId.Matrix);
    private readonly State<BloubColorId> _color = new(BloubColorId.Ink);
    private readonly State<string?> _custom = new(null);
    private readonly State<BloubExpressionId> _expression = new(BloubExpressionId.Natural);
    private readonly State<BloubView> _view = new(BloubView.Auto);
    private readonly State<BloubStateId> _state = new(BloubStateId.Think);
    private readonly State<bool> _follow = new(true);
    private readonly State<bool> _brush = new(true);
    private readonly State<double?> _level = new(null);
    private readonly State<int> _size = new(128);
    private readonly State<ActionDirection?> _direction = new(null);
    private readonly ScrollController _preview = new();
    private Point _overflow;
    private IBloubBotHandle? _hero;
    private Size _viewport;

    protected override string GlobalStyleSheet => Styles;

    private static string LoadStyles()
    {
        using var reader = new StreamReader(BloubPlaygroundApp.Resource("css"));
        return reader.ReadToEnd();
    }

    private string T(string en, string zh) => _chinese.Value ? zh : en;
    private bool Compact => _viewport.Width < 960;
    private bool Landscape => Compact && _viewport.Width >= 520 && _viewport.Height <= 550;
    private bool Narrow => _viewport.Width < 640;
    private bool CanFollow => BloubStates.All[(int)_state.Value].Follow;
    private bool HasLevel => _state.Value is BloubStateId.Listen or BloubStateId.Speak;
    private bool GesturesDisabled => _paused.Value || _state.Value == BloubStateId.Sleep;
    private BloubTheme Theme => _dark.Value ? BloubTheme.Dark : BloubTheme.Light;
    private ColorValue SelectedColor => _custom.Value is { } hex ? new ColorValue(hex) : new ColorValue(_color.Value);

    protected override void OnMount()
    {
        if (Root is not { } root) return;
        root.LayoutCompleted += OnLayout;
        OnLayout(root);
    }

    protected override void OnUnmount()
    {
        if (Root is { } root) root.LayoutCompleted -= OnLayout;
    }

    private void OnLayout(UIRoot root)
    {
        // Center oversized previews on resize, without fighting a user's manual scroll.
        var overflow = _preview.MaxOffset;
        if (overflow != _overflow)
        {
            _overflow = overflow;
            _preview.JumpTo(overflow.X / 2, overflow.Y / 2);
        }
        if (root.ViewportSize == _viewport) return;
        _viewport = root.ViewportSize;
        InvalidateFromLayout();
    }

    protected override Node Build()
    {
        if (Root is { } root) _viewport = root.ViewportSize;
        int edge = Compact ? 16 : 24;
        int header = Narrow ? 56 : 68;
        int width = Math.Max(1, (int)_viewport.Width - 2 * edge);
        int height = Math.Max(1, (int)_viewport.Height - header - 2 * edge);
        int panelHeight = Compact && !Landscape ? Math.Min(420, (int)(_viewport.Height * .41f)) : height;
        int panelWidth = Compact ? Math.Min(560, Landscape ? width / 2 : width) : RailWidth;
        int gap = Compact ? 8 : edge;
        bool expanded = !Compact || _sheet.Value;
        bool bottom = Compact && !Landscape;
        int stageWidth = width - (expanded && !bottom ? panelWidth + gap : 0);
        int stageHeight = height - (expanded && bottom ? panelHeight + gap : 0);
        int side = Compact ? Math.Clamp(Math.Min(stageWidth, stageHeight - 44), 1, _size.Value) : _size.Value;
        var content = new List<Node> { Stage(side) };
        if (expanded) content.Add(Panel(panelWidth, panelHeight));

        return new Div
        {
            Class = _dark.Value ? "pg pg-dark" : "pg",
            Children =
            [
                Header(header),
                new Div
                {
                    Class = "pg-main",
                    Style = $"padding:{edge}px; gap:{gap}px; flex-direction:{(bottom ? "column" : "row")}; align-items:{(bottom ? "center" : "stretch")};",
                    Children = [.. content],
                },
            ],
        };
    }

    private void BindHero(IBloubBotHandle? handle) => _hero = handle;

    // Replay with the updated pause and voice props already on the mounted bot.
    private void RewindAfterUpdate() => Root?.RequestAfterLayout(() => _hero?.Replay());

    private void Replay()
    {
        _paused.Value = false;
        RewindAfterUpdate();
    }

    private void Trigger(ActionInfo action)
    {
        if (!GesturesDisabled)
            _hero?.Play(action.Id, action.Direction == DirectionPolicy.None ? null : _direction.Value);
    }

    private Node Stage(int side)
    {
        var hero = new BloubBot
        {
            HandleRef = BindHero,
            Shape = _shape.Value,
            Material = _material.Value == BloubMaterialId.Plush ? BloubMaterials.Plush(_brush.Value) : _material.Value,
            Color = SelectedColor,
            Expression = _expression.Value,
            View = _view.Value,
            State = _state.Value,
            Theme = Theme,
            Level = _level.Value,
            Follow = CanFollow && _follow.Value,
            Paused = _paused.Value,
            Size = side,
            Style = "flex-shrink:0;",
        };
        var playback = new List<Node>
        {
            Tool(_paused.Value ? T("Play", "播放") : T("Pause", "暂停"),
                _paused.Value ? LucideIcons.Play : LucideIcons.Pause, () => _paused.Value = !_paused.Value),
            Tool(T("Replay", "重播"), LucideIcons.RotateCcw, Replay),
        };
        if (Compact && !_sheet.Value)
            playback.Add(Tool(T("Avatar settings", "头像设置"), LucideIcons.SlidersHorizontal, () => _sheet.Value = true, true));
        return new Div
        {
            Class = "pg-stage",
            Children =
            [
                new Div
                {
                    Class = "pg-preview",
                    ScrollController = _preview,
                    AriaLabel = T("Avatar preview", "头像预览"),
                    Children = [new Div { Class = "pg-center", Style = $"min-width:{side}px; min-height:{side}px;", Children = [hero] }],
                },
                new Div { Class = Compact ? "pg-playback pg-compact" : "pg-playback", Children = [.. playback] },
            ],
        };
    }

    private static Button Tool(string label, SvgDocument icon, Action click, bool primary = false) => new()
    {
        Class = primary ? "pg-btn pg-tool pg-primary" : "pg-btn pg-tool",
        Children = [new Icon(icon) { Size = "14px" }, new Text(label)],
        OnClick = _ => click(),
    };

    private static Button Symbol(string label, SvgDocument icon, Action click) => new()
    {
        AriaLabel = label,
        Class = "pg-btn pg-symbol",
        Children = [new Icon(icon) { Size = "18px" }],
        OnClick = _ => click(),
    };

    private void Open(string url) => _ = Platform.Launcher.LaunchUriAsync(new Uri(url));

    private Node LanguageMenu()
    {
        Node Option(string name, bool chinese)
        {
            var item = new AwAUI.Controls.MenuFlyoutItem
            {
                AriaLabel = name,
                OnClick = _ => _chinese.Value = chinese,
                Children = [new Text(name)],
            };
            if (_chinese.Value == chinese)
                item.Children.Add(new Icon(LucideIcons.Check) { Size = "16px" });
            return item;
        }
        return new AwAUI.Controls.MenuFlyout
        {
            Trigger = new Icon(PlaygroundIcons.Languages) { Size = "18px" },
            TriggerAriaLabel = T("Language", "切换语言"),
            TriggerClass = "pg-btn pg-symbol pg-muted",
            Placement = AwAUI.Controls.Primitives.Placement.BottomEnd,
            SideOffset = 6,
            Children = [Option("English", false), Option("简体中文", true)],
        };
    }

    private Node Header(int height)
    {
        bool dark = _dark.Value;
        bool tiny = _viewport.Width < 466;
        bool phone = _viewport.Width < 368;
        var brand = new Button
        {
            Class = "pg-btn pg-brand",
            AriaLabel = "Bloub",
            OnClick = _ => Open("https://bloub.meowsora.com/"),
            Children = [new Icon(PlaygroundIcons.Logo) { Size = "26px" }],
        };
        if (!tiny) brand.Children = [new Icon(PlaygroundIcons.Logo) { Size = "26px" }, new Text("Bloub")];
        int padding = Narrow ? (phone ? 8 : 12) : Math.Clamp((int)Math.Round(_viewport.Width / 32), 24, 48);
        return new Div
        {
            Class = "pg-header",
            Style = $"height:{height}px;",
            Children =
            [
                new Div
                {
                    Class = phone ? "pg-nav pg-small pg-phone" : Narrow ? "pg-nav pg-small" : "pg-nav",
                    Style = $"padding:0 {padding}px;",
                    Children =
                    [
                        brand,
                        new Button
                        {
                            Class = "pg-btn pg-link",
                            Children = [new Text(T("Docs", "文档"))],
                            OnClick = _ => Open(T("https://awaui.com/docs/bloub", "https://awaui.com/zh-CN/docs/bloub")),
                        },
                        new Text("Playground") { Class = "pg-current" },
                        new Div { Style = "flex:1;" },
                        LanguageMenu(),
                        new Button
                        {
                            Class = "pg-btn pg-theme",
                            Role = Role.Switch,
                            Attributes = { ["aria-checked"] = dark ? "true" : "false" },
                            AriaLabel = dark ? T("Light theme", "浅色主题") : T("Dark theme", "深色主题"),
                            Style = dark ? "justify-content:flex-end;" : "justify-content:flex-start;",
                            Children = [new Div { Class = "pg-knob", Children = [new Icon(dark ? LucideIcons.Moon : LucideIcons.Sun) { Size = "13px" }] }],
                            OnClick = _ => _dark.Value = !dark,
                        },
                        new Div { Class = "pg-separator" },
                        Symbol("GitHub", PlaygroundIcons.GitHub, () => Open("https://github.com/AwAUI/AwA.Bloub")),
                        Symbol("X", PlaygroundIcons.X, () => Open("https://x.com/awauihub")),
                    ],
                },
            ],
        };
    }
}
