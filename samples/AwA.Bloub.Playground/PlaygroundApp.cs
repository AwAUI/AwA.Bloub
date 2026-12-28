using System;
using System.Collections.Generic;
using AwAUI;
using AwAUI.Platform;
using AwAUI.UI;

namespace AwA.Bloub.Playground;

public sealed class BloubPlaygroundApp : Application
{
    private readonly bool _initialDark;

    public BloubPlaygroundApp(bool initialDark = false)
    {
        _initialDark = initialDark;
    }

    protected override Node CreateMainView() => new PlaygroundView(_initialDark);

    protected override void ConfigureMainWindow(WindowOptions options)
    {
        options.Title = "AwA.Bloub — Playground";
        options.Size = new Size(1240, 820);
    }
}

internal sealed class PlaygroundView : Component
{
    private readonly State<BloubShapeId> _shape = new(BloubShapeId.Cloud);
    private readonly State<BloubMaterialId> _material = new(BloubMaterialId.Plush);
    private readonly State<bool> _plushBrush = new(true);
    private readonly State<BloubColorId?> _color = new(null);
    private readonly State<BloubExpressionId> _expression = new(BloubExpressionId.Natural);
    private readonly State<BloubView> _view = new(BloubView.Auto);
    private readonly State<BloubStateId> _state = new(BloubStateId.Idle);
    private readonly State<BloubTheme> _theme;
    private readonly State<bool> _follow = new(true);
    private readonly State<bool> _paused = new(false);
    private readonly State<float> _size = new(280f);

    private BloubBot? _heroBot;

    public PlaygroundView(bool initialDark = false)
    {
        _theme = new State<BloubTheme>(initialDark ? BloubTheme.Dark : BloubTheme.Light);
    }

    protected override Node Build()
    {
        bool dark = _theme.Value == BloubTheme.Dark;
        string pageBg = dark ? "#0f1117" : "#f7f8fb";
        string panelBg = dark ? "#171a24" : "#ffffff";
        string border = dark ? "#282d3d" : "#e5e7ef";
        string fg = dark ? "#f3f4f8" : "#151822";
        string muted = dark ? "#9ca3b5" : "#5e6678";

        MaterialValue matVal = _material.Value == BloubMaterialId.Plush
            ? BloubMaterials.Plush(_plushBrush.Value)
            : _material.Value;

        ColorValue? colorVal = _color.Value is { } cid ? cid : null;

        var hero = new BloubBot
        {
            Shape = _shape.Value,
            Material = matVal,
            Color = colorVal,
            Expression = _expression.Value,
            View = _view.Value,
            State = _state.Value,
            Theme = _theme.Value,
            Follow = _follow.Value,
            Paused = _paused.Value,
            Size = _size.Value,
            OnClick = _ => _heroBot?.Play(BloubActionId.Wink),
        };
        _heroBot = hero;

        var stage = new Div
        {
            Style = $"flex: 1; display: flex; flex-direction: column; align-items: center; justify-content: center; gap: 24px; padding: 28px; background: {pageBg};",
            Children =
            [
                new Div
                {
                    Style = $"width: 380px; height: 380px; display: flex; align-items: center; justify-content: center; border-radius: 28px; background: {panelBg}; border: 1px solid {border};",
                    Children = [hero],
                },
                new Div
                {
                    Style = $"font-size: 13px; color: {muted};",
                    Children =
                    [
                        new Text(_material.Value == BloubMaterialId.Plush && _plushBrush.Value
                            ? "Drag across the avatar to comb & press its fur, or click to wink."
                            : "Move cursor over the avatar to track gaze, or click to wink."),
                    ],
                },
                BuildBannerStrip(panelBg, border),
            ],
        };

        var controls = new Div
        {
            Style = $"width: 440px; overflow-y: auto; padding: 20px; display: flex; flex-direction: column; gap: 16px; background: {panelBg}; border-left: 1px solid {border}; color: {fg};",
            Children =
            [
                new Div
                {
                    Style = "display: flex; align-items: center; justify-content: space-between;",
                    Children =
                    [
                        new Text("AwA.Bloub Playground") { Style = $"font-size: 18px; font-weight: 700; color: {fg};" },
                        PillButton(dark ? "Light Theme" : "Dark Theme", false, dark, () => _theme.Value = dark ? BloubTheme.Light : BloubTheme.Dark),
                    ],
                },
                Section("Material", dark, muted, BuildMaterialButtons(dark)),
                Section("Shape", dark, muted, BuildShapeButtons(dark)),
                Section("Color", dark, muted, BuildColorButtons(dark)),
                Section("Expression", dark, muted, BuildExpressionButtons(dark)),
                Section("View", dark, muted, BuildViewButtons(dark)),
                Section("State (Continuous)", dark, muted, BuildStateButtons(dark)),
                Section("Actions (One-Shot)", dark, muted, BuildActionButtons(dark)),
                Section("Playback", dark, muted, BuildPlaybackButtons(dark)),
            ],
        };

        return new Div
        {
            Style = $"width: 100%; height: 100%; display: flex; flex-direction: row; background: {pageBg}; color: {fg}; font-family: system-ui, -apple-system, sans-serif;",
            Children = [stage, controls],
        };
    }

    private Node BuildBannerStrip(string panelBg, string border)
    {
        return new Div
        {
            Style = $"display: flex; flex-direction: row; align-items: center; gap: 18px; padding: 14px 22px; border-radius: 20px; background: {panelBg}; border: 1px solid {border};",
            Children =
            [
                new BloubBot { Shape = BloubShapeId.Cloud, Color = BloubColorId.Blue, Material = BloubMaterialId.Flat, Size = 78, Theme = _theme.Value, Follow = true },
                new BloubBot { Shape = BloubShapeId.Octopus, Color = BloubColorId.Orange, Expression = BloubExpressionId.Smile, Material = BloubMaterials.Plush(true), Size = 78, Theme = _theme.Value },
                new BloubBot { Shape = BloubShapeId.Ghost, Color = BloubColorId.Ink, Expression = BloubExpressionId.Curious, Material = BloubMaterialId.Sticker, Size = 78, Theme = _theme.Value },
                new BloubBot { Shape = BloubShapeId.Squircle, Color = BloubColorId.Turquoise, Material = BloubMaterialId.Matrix, Size = 78, Theme = _theme.Value },
            ],
        };
    }

    private static Node Section(string title, bool dark, string muted, List<Node> items)
    {
        return new Div
        {
            Style = "display: flex; flex-direction: column; gap: 8px;",
            Children =
            [
                new Text(title) { Style = $"font-size: 12px; font-weight: 600; color: {muted}; text-transform: uppercase;" },
                new Div
                {
                    Style = "display: flex; flex-wrap: wrap; gap: 6px;",
                    Children = [.. items],
                },
            ],
        };
    }

    private static Node PillButton(string label, bool active, bool dark, Action onClick)
    {
        string bg = active
            ? (dark ? "#3b82f6" : "#151822")
            : (dark ? "#222635" : "#eef0f6");
        string fg = active
            ? "#ffffff"
            : (dark ? "#d6dae6" : "#222735");
        return new Button
        {
            Style = $"padding: 5px 10px; border-radius: 8px; border: none; font-size: 12px; font-weight: 500; cursor: pointer; background: {bg}; color: {fg};",
            OnClick = _ => onClick(),
            Children = [new Text(label)],
        };
    }

    private List<Node> BuildMaterialButtons(bool dark)
    {
        var list = new List<Node>();
        foreach (var m in BloubMaterials.All)
        {
            var id = m;
            list.Add(PillButton(id.ToString(), _material.Value == id, dark, () => _material.Value = id));
        }
        if (_material.Value == BloubMaterialId.Plush)
        {
            list.Add(PillButton(_plushBrush.Value ? "Brush: ON" : "Brush: OFF", _plushBrush.Value, dark, () => _plushBrush.Value = !_plushBrush.Value));
        }
        return list;
    }

    private List<Node> BuildShapeButtons(bool dark)
    {
        var list = new List<Node>();
        foreach (var s in BloubShapes.All)
        {
            var id = s.Id;
            list.Add(PillButton(id.ToString(), _shape.Value == id, dark, () => _shape.Value = id));
        }
        return list;
    }

    private List<Node> BuildColorButtons(bool dark)
    {
        var list = new List<Node>
        {
            PillButton("Default", _color.Value is null, dark, () => _color.Value = null),
        };
        foreach (var c in BloubColors.All)
        {
            var id = c.Id;
            list.Add(PillButton(id.ToString(), _color.Value == id, dark, () => _color.Value = id));
        }
        return list;
    }

    private List<Node> BuildExpressionButtons(bool dark)
    {
        var list = new List<Node>();
        foreach (var e in BloubExpressions.All)
        {
            var id = e.Id!.Value;
            list.Add(PillButton(id.ToString(), _expression.Value == id, dark, () => _expression.Value = id));
        }
        return list;
    }

    private List<Node> BuildViewButtons(bool dark)
    {
        var list = new List<Node>();
        foreach (var v in Enum.GetValues<BloubView>())
        {
            var view = v;
            list.Add(PillButton(view.ToString(), _view.Value == view, dark, () => _view.Value = view));
        }
        return list;
    }

    private List<Node> BuildStateButtons(bool dark)
    {
        var list = new List<Node>();
        foreach (var st in BloubStates.All)
        {
            var id = st.Id;
            list.Add(PillButton(id.ToString(), _state.Value == id, dark, () => _state.Value = id));
        }
        return list;
    }

    private List<Node> BuildActionButtons(bool dark)
    {
        var list = new List<Node>();
        foreach (var act in BloubActions.All)
        {
            var id = act.Id;
            list.Add(PillButton(id.ToString(), false, dark, () => _heroBot?.Play(id)));
        }
        return list;
    }

    private List<Node> BuildPlaybackButtons(bool dark)
    {
        return
        [
            PillButton(_follow.Value ? "Follow: ON" : "Follow: OFF", _follow.Value, dark, () => _follow.Value = !_follow.Value),
            PillButton(_paused.Value ? "Resume" : "Pause", _paused.Value, dark, () => _paused.Value = !_paused.Value),
            PillButton("Replay", false, dark, () => _heroBot?.Replay()),
            PillButton("128px", MathF.Abs(_size.Value - 128f) < 1f, dark, () => _size.Value = 128f),
            PillButton("200px", MathF.Abs(_size.Value - 200f) < 1f, dark, () => _size.Value = 200f),
            PillButton("280px", MathF.Abs(_size.Value - 280f) < 1f, dark, () => _size.Value = 280f),
            PillButton("320px", MathF.Abs(_size.Value - 320f) < 1f, dark, () => _size.Value = 320f),
        ];
    }
}
