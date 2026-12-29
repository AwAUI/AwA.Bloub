using System;
using System.Collections.Generic;
using System.Globalization;
using AwAUI;
using AwAUI.Icons.Lucide;
using AwAUI.UI;
using Controls = AwAUI.Controls;

namespace AwA.Bloub.Playground;

internal sealed partial class PlaygroundView
{
    private static readonly BloubExpressionId[] Gallery =
    [
        BloubExpressionId.Natural, BloubExpressionId.Smile, BloubExpressionId.Focus, BloubExpressionId.Curious,
        BloubExpressionId.Focus, BloubExpressionId.Smile, BloubExpressionId.Unsure, BloubExpressionId.Smile,
        BloubExpressionId.Surprise, BloubExpressionId.Unsure, BloubExpressionId.Smile, BloubExpressionId.Smile,
        BloubExpressionId.Curious, BloubExpressionId.Smile,
    ];

    private static readonly string[] ShapesZh = ["圆形", "三角形", "菱形", "圆角方形", "胶囊", "六边形", "卵石", "云朵", "水滴", "幽灵", "星芒", "五边形", "章鱼", "花朵"];
    private static readonly string[] ColorsZh = ["墨色", "棕色", "红色", "橙色", "琥珀", "绿色", "青色", "蓝色", "紫色", "粉色", "灰色"];
    private static readonly string[] GesturesZh = ["点头", "摇头", "歪头", "侧看", "一惊", "轻跳", "轻笑", "眨单眼", "偷看", "伸懒腰"];
    private static readonly string[] Materials = ["Flat", "Plush", "Sticker", "Matrix"];
    private static readonly string[] MaterialsZh = ["平面", "毛绒", "贴纸", "点阵"];
    private static readonly string[] Expressions = ["Natural", "Focused", "Curious", "Unsure", "Smile", "Surprised", "Concerned", "Firm", "Drowsy"];
    private static readonly string[] ExpressionsZh = ["自然", "专注", "好奇", "困惑", "微笑", "惊讶", "担心", "坚定", "困倦"];
    private static readonly string[] Gazes = ["Auto", "Center", "Up", "Side"];
    private static readonly string[] GazesZh = ["自动", "居中", "向上", "侧向"];
    private static readonly string[] States = ["Idle", "Listening", "Thinking", "Working", "Speaking", "Sleeping"];
    private static readonly string[] StatesZh = ["待机", "倾听", "思考", "执行任务", "说话", "休眠"];
    private static readonly string[] Directions = ["Auto", "Left", "Right"];
    private static readonly string[] DirectionsZh = ["自动", "左", "右"];
    private readonly State<string?> _draft = new(null);

    private Node Panel(int width, int availableHeight)
    {
        var label = T("Avatar settings", "头像设置");
        var sections = new List<Node>();
        if (Compact)
        {
            sections.Add(new Div
            {
                Class = "pg-sheet-title",
                Children = [new Text(label), Symbol(T("Close", "关闭"), LucideIcons.X, () => _sheet.Value = false)],
            });
        }
        sections.Add(new Div
        {
            Class = "pg-scroll",
            Children = [Appearance(width - 40), Behavior(), Gestures(width - 40)],
        });
        return new Div
        {
            Class = Compact ? "pg-panel pg-compact" : "pg-panel",
            AriaLabel = label,
            Style = $"width:{width}px; {(Compact ? "height" : "max-height")}:{availableHeight}px;",
            Children = [.. sections],
        };
    }

    private static Div Field(string label, Node value) =>
        new() { Class = "pg-field", Children = [new Text(label), value] };

    private static Button SelectButton(string label, string css, bool selected, Node child, Action click)
    {
        var button = new Button
        {
            AriaLabel = label,
            Class = "pg-btn " + css + (selected ? " pg-selected" : ""),
            OnClick = _ => click(),
            Children = [child],
        };
        button.Attributes["aria-pressed"] = selected ? "true" : "false";
        return button;
    }

    private static Div Grid(List<Node> items, int columns, string css)
    {
        var rows = new List<Node>();
        for (int i = 0; i < items.Count; i += columns)
        {
            var cells = items.GetRange(i, Math.Min(columns, items.Count - i));
            while (cells.Count < columns) cells.Add(new Div { Style = "flex:1;" });
            rows.Add(new Div { Class = "pg-row", Children = [.. cells] });
        }
        return new Div { Class = css, Children = [.. rows] };
    }

    // Use the catalog keys even on trimmed platforms without enum name metadata.
    private static string DisplayName(string key) => char.ToUpperInvariant(key[0]) + key[1..];
    private string ShapeName(BloubShapeId id) => T(DisplayName(BloubShapes.Get(id).Key), ShapesZh[(int)id]);

    private Node Appearance(int width)
    {
        var shapes = new List<Node>();
        foreach (var shape in BloubShapes.All)
        {
            var id = shape.Id;
            var face = Gallery[(int)id];
            var thumbnail = new BloubBot
            {
                Shape = id, Expression = face, Color = SelectedColor, Material = _material.Value,
                Size = 34, Theme = Theme, Paused = true, Style = "pointer-events:none; flex-shrink:0;",
            };
            shapes.Add(SelectButton(ShapeName(id), "pg-shape", _shape.Value == id, thumbnail, () =>
            {
                _shape.Value = id;
                _expression.Value = face;
            }));
        }

        var materials = new List<Node>();
        foreach (var id in BloubMaterials.All)
        {
            var name = T(Materials[(int)id], MaterialsZh[(int)id]);
            materials.Add(SelectButton(name, "pg-tab", id == _material.Value, new Text(name), () => _material.Value = id));
        }

        var contents = new List<Node>
        {
            Field(T("Shape", "形状"), new Text(ShapeName(_shape.Value)) { Class = "pg-note" }),
            Grid(shapes, Compact ? Math.Max(1, (width + 5) / 43) : 7, "pg-shapes"),
            Colors(width),
            new Div
            {
                Class = "pg-group",
                Children =
                [
                    new Text(T("Material", "材质")),
                    new Div { Class = "pg-tabs", Children = [.. materials] },
                ],
            },
        };
        if (_material.Value == BloubMaterialId.Plush)
            contents.Add(Toggle(T("Brush fur", "梳毛"), _brush, true));
        contents.Add(Slider(T("Size", "尺寸"), $"{_size.Value} px", 16, 768, 1, _size.Value, v => _size.Value = (int)Math.Round(v)));
        return new Div { Class = "pg-section", Children = [.. contents] };
    }

    private void EditHex(string text)
    {
        if (text.Length > 7) text = text[..7];
        _draft.Value = text.ToUpperInvariant();
        string hex = text.StartsWith('#') ? text : "#" + text;
        if (BloubColors.IsHex(hex)) _custom.Value = hex;
    }

    private Node Colors(int width)
    {
        var swatches = new List<Node>();
        foreach (var swatch in BloubColors.All)
        {
            var id = swatch.Id;
            var hex = _dark.Value ? swatch.DarkHex : swatch.LightHex;
            bool selected = _custom.Value is null && _color.Value == id;
            var dot = new Div
            {
                Class = "pg-dot",
                Style = $"background:{hex}; color:{(id == BloubColorId.Ink && _dark.Value ? "#000" : "#fff")};",
            };
            if (selected) dot.Children = [new Icon(LucideIcons.Check) { Size = "12px" }];
            swatches.Add(SelectButton(T(DisplayName(swatch.Key), ColorsZh[(int)id]), "pg-swatch", selected, dot, () =>
            {
                _color.Value = id;
                _custom.Value = null;
                _draft.Value = null;
            }));
        }
        var current = BloubColors.Get(_color.Value);
        string value = _custom.Value ?? (_dark.Value ? current.DarkHex : current.LightHex);
        var custom = new Div
        {
            Class = "pg-row",
            Children =
            [
                new Controls.ColorPicker
                {
                    AriaLabel = T("Custom color", "自定义颜色"), Color = Color.Parse(value),
                    IsAlphaEnabled = false, Placement = Controls.Primitives.Placement.BottomEnd,
                    ColorChanged = color => _custom.Value = Controls.ColorMath.FormatHex(color),
                },
                new Input
                {
                    Class = "pg-hex",
                    AriaLabel = "HEX",
                    Value = _draft.Value ?? value.ToUpperInvariant(),
                    OnInput = e => EditHex(e.Value),
                    OnBlur = _ => _draft.Value = null,
                    OnSubmit = e => e.CurrentTarget?.Blur(),
                },
            ],
        };
        return new Div
        {
            Class = "pg-group",
            Children = [Field(T("Color", "颜色"), custom), Grid(swatches, width < 264 ? 6 : 11, "pg-swatches")],
        };
    }

    private static Node Toggle(string label, State<bool> state, bool enabled)
    {
        bool on = enabled && state.Value;
        var button = new Button
        {
            Class = on ? "pg-btn pg-switch pg-on" : "pg-btn pg-switch",
            AriaLabel = label,
            Disabled = !enabled,
            Role = Role.Switch,
            OnClick = _ => state.Value = !state.Value,
            Children = [new Div { Class = "pg-thumb" }],
        };
        button.Attributes["aria-checked"] = on ? "true" : "false";
        return Field(label, button);
    }

    private static Node Slider(string label, string display, double min, double max, double step, double value,
        Action<double> change, Node? tools = null)
    {
        var heading = new List<Node> { new Text(label), new Div { Style = "flex:1;" } };
        if (tools is not null) heading.Add(tools);
        heading.Add(new Text(display) { Class = "pg-note pg-number" });
        return new Div
        {
            Class = "pg-group",
            Children =
            [
                new Div { Class = "pg-field", Children = [.. heading] },
                new Controls.Slider
                {
                    AriaLabel = label, Minimum = min, Maximum = max, SmallChange = step, Value = value,
                    ValueText = display, ValueChanged = change,
                },
            ],
        };
    }

    private static Node Choice(string label, string[] options, int selected, Action<int> changed,
        bool direction = false, bool disabled = false) => Field(label, new Controls.ComboBox
        {
            Class = direction ? (disabled ? "pg-inactive" : "pg-direction") : "pg-select",
            AriaLabel = label,
            ItemsSource = options,
            SelectedIndex = selected,
            SelectedIndexChanged = index => { if (!disabled && (uint)index < (uint)options.Length) changed(index); },
            Disabled = disabled,
        });

    private Node Behavior()
    {
        var items = new List<Node>
        {
            Choice(T("Expression", "表情"), _chinese.Value ? ExpressionsZh : Expressions, (int)_expression.Value,
                i => _expression.Value = (BloubExpressionId)i),
            Choice(T("Gaze", "视线"), _chinese.Value ? GazesZh : Gazes, (int)_view.Value,
                i => _view.Value = (BloubView)i),
            Toggle(CanFollow ? T("Follow pointer", "视线跟随") : T("Follow pointer (idle only)", "视线跟随（仅待机）"), _follow, CanFollow),
            Choice(T("Agent state", "Agent 状态"), _chinese.Value ? StatesZh : States, (int)_state.Value, i =>
            {
                _state.Value = (BloubStateId)i;
                if (!HasLevel) _level.Value = null;
            }),
        };
        if (HasLevel)
        {
            var tools = new Div
            {
                Class = "pg-row",
                Children =
                [
                    new Button
                    {
                        Class = _level.Value is null ? "pg-btn pg-auto" : "pg-btn",
                        Children = [new Text(T("Auto", "自动"))],
                        OnClick = _ =>
                        {
                            if (_level.Value is null) return;
                            _level.Value = null;
                            RewindAfterUpdate();
                        },
                    },
                    new Button
                    {
                        Class = _level.Value == 0 ? "pg-btn pg-auto" : "pg-btn",
                        Children = [new Text(T("Mute", "静音"))],
                        OnClick = _ => _level.Value = 0,
                    },
                ],
            };
            items.Add(Slider(T("Voice level", "语音强度"), _level.Value?.ToString("F2", CultureInfo.InvariantCulture) ?? "—",
                0, 1, 0.01, _level.Value ?? 0, v => _level.Value = v, tools));
        }
        return new Div { Class = "pg-section pg-divided", Children = [.. items] };
    }

    private Node Gestures(int width)
    {
        string[] directions = GesturesDisabled ? [T("Not applicable", "不适用")] : _chinese.Value ? DirectionsZh : Directions;
        var direction = Choice(T("Direction", "方向"), directions,
            GesturesDisabled ? 0 : _direction.Value switch { ActionDirection.Left => 1, ActionDirection.Right => 2, _ => 0 },
            i => _direction.Value = i switch { 1 => ActionDirection.Left, 2 => ActionDirection.Right, _ => null },
            direction: true, disabled: GesturesDisabled);
        var buttons = new List<Node>();
        foreach (var action in BloubActions.All)
        {
            string label = T(DisplayName(action.Key), GesturesZh[(int)action.Id]);
            buttons.Add(new Button
            {
                Class = "pg-btn pg-gesture",
                AriaLabel = label, Disabled = GesturesDisabled,
                OnClick = _ => Trigger(action),
                Children = [new Text(label)],
            });
        }

        var items = new List<Node>
        {
            Field(T("Gesture", "单次动作"), direction),
            Grid(buttons, width < 264 ? 2 : 5, "pg-gestures"),
        };
        if (GesturesDisabled)
        {
            items.Add(new Text(_paused.Value
                ? T("Resume to play a gesture.", "继续播放后可以触发动作。")
                : T("Switch out of sleep to play a gesture.", "切换到非休眠状态后即可触发动作。")) { Class = "pg-note" });
        }
        return new Div { Class = "pg-section pg-divided", Children = [.. items] };
    }
}
