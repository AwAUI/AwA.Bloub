using System;
using System.Globalization;
using AwA.Bloub.Rendering;
using AwAUI;
using AwAUI.Graphics;
using AwAUI.Platform;
using AwAUI.Tailwind;
using AwAUI.UI;

namespace AwA.Bloub;

/// <summary>Imperative playback handle matching Bloub's <c>AvatarHandle</c>.</summary>
public interface IBloubBotHandle
{
    /// <summary>Restart playback and per-avatar material state, preserving current scene and pause flag.</summary>
    void Replay();

    /// <summary>Queue a one-shot gesture action for the next frame (ignored while paused or sleeping).</summary>
    void Play(ActionValue action, ActionDirection? direction = null);
}

/// <summary>
/// Animated AI agent avatar component for AwAUI with 1:1 parity with <c>meowsora/bloub</c> (<c>BloubBot</c>).
/// Supports all 14 shapes, 11 theme-aware colors (+ hex/custom), 9 expressions, 4 views (+ custom gaze),
/// 6 continuous states, 10 one-shot gestures, voice level &amp; speech accent synchronization, pointer gaze tracking,
/// and all 4 finishes (<c>Flat</c>, <c>Plush</c> with interactive brushing, holographic <c>Sticker</c>, LED <c>Matrix</c>)
/// plus custom materials with zero per-frame DOM rebuilds (<see cref="DrawingSurfaceElement.InvalidatePaint()"/> only).
/// </summary>
public sealed partial class BloubBot : Component, IBloubBotHandle
{
    private const double PointerSensitivity = 1.7;

    private readonly Ref<Element> _surfaceRef = new();
    private readonly AvatarSampler _sampler = new();
    private readonly FlatMaterialRenderer _flatRenderer = new();
    private PlushMaterialRenderer? _plushRenderer;
    private StickerMaterialRenderer? _stickerRenderer;
    private MatrixMaterialRenderer? _matrixRenderer;
    private CustomMaterial? _activeCustomMaterial;
    private ICustomMaterialRenderer? _customRenderer;
    private readonly object _materialOwner = new();

    private Action<DrawingSurfacePaintContext>? _drawSurface;

    private BloubScheduler? _scheduler;
    private double _clockSeconds;
    private int _buildCount;

    private AvatarScene? _scene;
    private ResolvedMaterial _resolvedMaterial = new(BloubMaterials.Default, false, null);
    private ResolvedMaterial? _workingFallback;
    private BloubRenderStatus? _renderStatus;

    // Cached prop snapshot to skip re-resolving AvatarScene during 60fps animation frames
    private StateValue _cachedState;
    private ShapeValue _cachedShape;
    private ExpressionValue _cachedExpression;
    private ViewValue _cachedView;
    private ColorValue? _cachedColor;
    private BloubTheme _cachedTheme;
    private float _cachedSize;
    private bool _cachedPaused;
    private bool _cachedFollow;
    private MaterialValue _cachedMaterial;

    private Frame? _lastFrame;
    private long _renderVersion;
    private ActionValue? _queuedAction;
    private ActionDirection? _queuedDirection;

    // The canvas can move under a stationary pointer. Project client positions
    // against its current bounds when the gesture or material consumes them.
    private readonly record struct Contact(Point Position, bool Pressed);
    private Point? _pointerGaze;
    private Contact? _pointerContact;
    private Contact? _pendingTap;

    // --- Public Props (1:1 parity with BloubBotProps / AvatarOptions) ---

    /// <summary>Material finish (<c>Flat</c>, <c>Plush</c>, <c>Sticker</c>, <c>Matrix</c>, <see cref="PlushMaterialOptions"/>, or <see cref="CustomMaterial"/>).</summary>
    public MaterialValue Material { get; set; } = BloubMaterials.Default;

    /// <summary>Continuous animation state (<c>Idle</c>, <c>Listen</c>, <c>Think</c>, <c>Work</c>, <c>Speak</c>, <c>Sleep</c>, or <see cref="CustomState"/>).</summary>
    public StateValue State { get; set; } = BloubStates.Default;

    /// <summary>Normalized voice level in <c>[0, 1]</c> for <c>Listen</c> and <c>Speak</c>. Omit to preview or fade to silence after first input.</summary>
    public double? Level { get; set; }

    /// <summary>Audio position and stressed word accent timestamps during <c>Speak</c>.</summary>
    public SpeechTiming? Speech { get; set; }

    /// <summary>Square logical display size in pixels. Defaults to 320.</summary>
    public float Size { get; set; } = BloubConstants.DefaultSize;

    /// <summary>Body silhouette shape (<see cref="BloubShapeId"/>, key string, <see cref="CustomShape"/>, or <see cref="ShapeGeometry"/>). Defaults to Circle.</summary>
    public ShapeValue Shape { get; set; } = BloubShapes.Default;

    /// <summary>Resting expression (<see cref="BloubExpressionId"/>, key string, or <see cref="Face"/>). Defaults to Natural.</summary>
    public ExpressionValue Expression { get; set; } = BloubExpressions.Default;

    /// <summary>Resting camera view (<see cref="BloubView"/>, key string, or <see cref="GazePatch"/>). Defaults to Auto.</summary>
    public ViewValue View { get; set; } = BloubView.Auto;

    /// <summary>Palette theme variant (<see cref="BloubTheme.Light"/> or <see cref="BloubTheme.Dark"/>). Defaults to Light.</summary>
    public BloubTheme Theme { get; set; } = BloubTheme.Light;

    /// <summary>Body swatch (<see cref="BloubColorId"/>, hex string, or <see cref="CustomColor"/>). Defaults to the shape's signature color.</summary>
    public ColorValue? Color { get; set; }

    /// <summary>Follow the pointer over this avatar during supported states (e.g. <c>Idle</c>) and ease back on exit.</summary>
    public bool Follow { get; set; }

    /// <summary>Suspend playback and input. Mounting paused or switching state while paused displays the state's poster.</summary>
    public bool Paused { get; set; }

    /// <summary>Optional callback invoked if a custom material fails.</summary>
    public Action<BloubMaterialError>? OnMaterialError { get; set; }

    /// <summary>Optional callback invoked on renderer status changes.</summary>
    public Action<BloubRenderStatus, Exception?>? OnRenderStatus { get; set; }

    /// <summary>Optional click callback when the user taps/clicks the avatar.</summary>
    public Action<PointerEvent>? OnClick { get; set; }

    /// <summary>Receives the mounted playback handle, then null when detached. The handle survives parent renders.</summary>
    public Action<IBloubBotHandle?>? HandleRef { get; set; }

    /// <summary>Optional extra CSS classes merged onto the root container.</summary>
    public string? Class { get; set; }

    /// <summary>Optional inline CSS style appended to the root container.</summary>
    public string? Style { get; set; }

    /// <summary>Unmatched attributes forwarded to the root element.</summary>
    [CaptureUnmatchedAttributes] public AttributeDictionary? Rest { get; set; }

    // --- Diagnostics & Inspection ---

    /// <summary>Number of times <see cref="Build"/> executed (remains constant during 60fps animation).</summary>
    public int BuildCount => _buildCount;

    /// <summary>Current playback clock in seconds.</summary>
    public double PlaybackClock => _sampler.Clock;

    /// <summary>Most recently sampled animation <see cref="Frame"/>.</summary>
    public Frame? LastFrame => _lastFrame;

    // --- Imperative Controls ---

    /// <inheritdoc />
    public void Replay()
    {
        _queuedAction = null;
        _queuedDirection = null;
        _sampler.Rewind();
        _plushRenderer?.ResetBrush();
        if (_activeCustomMaterial is not null && _customRenderer is not null)
        {
            try { _customRenderer.Release(_materialOwner); } catch { }
        }
        _workingFallback = null;
        SampleCurrentFrame();
        if (_renderStatus == BloubRenderStatus.Error)
        {
            EnsureLoopOrStop();
            ReportStatus(BloubRenderStatus.Ready);
        }
        InvalidateSurface();
    }

    /// <inheritdoc />
    public void Play(ActionValue action, ActionDirection? direction = null)
    {
        var scene = EnsureScene();
        if (scene.Paused || !scene.AllowActions)
        {
            return;
        }
        action.Validate(direction);
        _queuedAction = action;
        _queuedDirection = direction;
        if (_renderStatus == BloubRenderStatus.Error) EnsureLoopOrStop();
        InvalidateSurface();
    }

    /// <summary>Deterministically advance playback by <paramref name="dtSeconds"/> (for testing and frame capture).</summary>
    public void StepSimulation(double dtSeconds)
    {
        if (dtSeconds < 0.0) dtSeconds = 0.0;
        var scene = EnsureScene();
        if (!scene.Paused)
        {
            _clockSeconds += dtSeconds;
        }
        SampleCurrentFrame();
        InvalidateSurface();
    }

    protected override void OnUnmount()
    {
        StopLoop();
        DisposeCustomRenderer();
        _plushRenderer?.Dispose();
        _plushRenderer = null;
        _stickerRenderer?.Dispose();
        _stickerRenderer = null;
        _matrixRenderer?.Dispose();
        _matrixRenderer = null;
    }

    private AvatarScene EnsureScene()
    {
        float resolvedSize = float.IsFinite(Size) && Size > 0f ? Size : BloubConstants.DefaultSize;
        if (_scene is not null &&
            _cachedState == State &&
            _cachedShape == Shape &&
            _cachedExpression == Expression &&
            _cachedView == View &&
            Nullable.Equals(_cachedColor, Color) &&
            _cachedTheme == Theme &&
            _cachedSize == resolvedSize &&
            _cachedPaused == Paused &&
            _cachedFollow == Follow &&
            _cachedMaterial == Material)
        {
            return _scene;
        }

        var prev = _scene;
        var next = AvatarScene.Resolve(State, Shape, Expression, View, Color, Theme, resolvedSize, Paused, Follow, prev);
        var nextMat = Material.Resolve();

        _cachedState = State;
        _cachedShape = Shape;
        _cachedExpression = Expression;
        _cachedView = View;
        _cachedColor = Color;
        _cachedTheme = Theme;
        _cachedSize = resolvedSize;
        _cachedPaused = Paused;
        _cachedFollow = Follow;
        _cachedMaterial = Material;

        bool matChanged = !Equals(_resolvedMaterial, nextMat);
        _resolvedMaterial = nextMat;
        if (matChanged)
        {
            _workingFallback = null;
        }
        if (!nextMat.NeedsContact || next.Paused)
        {
            _pointerContact = null;
            _pendingTap = null;
        }
        if (next.Paused || !next.Follow)
        {
            _pointerGaze = null;
        }
        if (next.Paused || !next.AllowActions)
        {
            _queuedAction = null;
            _queuedDirection = null;
        }

        _scene = next;
        _renderVersion++;
        if (prev is null || !next.SameHeldFrame(prev) || matChanged)
        {
            if (next.Paused)
            {
                SampleCurrentFrame();
            }
        }
        return next;
    }

    protected override Node Build()
    {
        _buildCount++;
        var scene = EnsureScene();
        float sizePx = (float)scene.Size;
        string sizeStyle = string.Create(CultureInfo.InvariantCulture, $"width: {sizePx:0.##}px; height: {sizePx:0.##}px;");

        var bind = HandleRef;
        UseEffect(() =>
        {
            if (bind is null) return null;
            bind(this);
            return () => bind(null);
        }, bind);

        UseEffect(() =>
        {
            if (_renderStatus is null) ReportStatus(BloubRenderStatus.Ready);
            EnsureLoopOrStop();
            InvalidateSurface();
            return null;
        }, Paused, Size, State, Shape, Expression, View, Theme, Color, Material, Follow);

        var surface = new DrawingSurface(_drawSurface ??= DrawSurface)
        {
            Ref = _surfaceRef,
            Width = sizePx,
            Height = sizePx,
            ClipToBounds = false,
            Class = _resolvedMaterial.PlushBrush ? "block w-full h-full cursor-grab" : "block w-full h-full",
            Style = sizeStyle,
            OnPointerEnter = OnSurfacePointerMove,
            OnPointerMove = OnSurfacePointerMove,
            OnPointerDown = OnSurfacePointerDown,
            OnPointerUp = OnSurfacePointerUp,
            OnPointerLeave = OnSurfacePointerLeave,
            OnPointerCancel = OnSurfacePointerCancel,
        };
        surface.Attributes["data-slot"] = "bloub-bot-canvas";

        var root = new Div
        {
            Style = string.IsNullOrWhiteSpace(Style) ? sizeStyle : $"{sizeStyle} {Style}",
            Children = [surface],
        };
        root.Attributes["data-slot"] = "bloub-bot";
        root.Attributes["data-state"] = scene.StateId;
        root.Attributes["data-paused"] = scene.Paused ? "true" : "false";
        if (Rest is { Count: > 0 }) root.MergeAttributes(Rest);
        root.Class = TailwindMerge.Cn("relative inline-block select-none", root.Class.Text, Class);
        return root;
    }

    private void SampleCurrentFrame()
    {
        var scene = EnsureScene();
        var action = _queuedAction;
        var direction = _queuedDirection;
        _queuedAction = null;
        _queuedDirection = null;

        _lastFrame = _sampler.Sample(
            scene,
            _clockSeconds,
            Level,
            Speech,
            ReadGaze(scene),
            action,
            direction);
        _renderVersion++;
    }

    private void DrawSurface(DrawingSurfacePaintContext ctx)
    {
        var scene = EnsureScene();
        // HandleRef can queue a gesture before the first display tick.
        if (_lastFrame is null && (_renderStatus == BloubRenderStatus.Error || !TrySampleForDisplay())) return;
        var frame = _lastFrame!;
        var activeContact = ReadContact();

        var mat = _workingFallback ?? _resolvedMaterial;
        try
        {
            DrawMaterial(ctx.DrawingContext, ctx.ContentBox, ctx.Scale, mat, frame, scene, activeContact);
        }
        catch (Exception ex)
        {
            OnMaterialError?.Invoke(new BloubMaterialError(BloubMaterialErrorPhase.Draw, Material, ex));
            _workingFallback = new ResolvedMaterial(BloubMaterialId.Flat, false, null);
            _flatRenderer.Draw(ctx.DrawingContext, ctx.ContentBox, frame, scene.Colors);
        }
    }

    private void DrawMaterial(
        DrawingContext dc,
        Rect box,
        float renderScale,
        ResolvedMaterial mat,
        Frame frame,
        AvatarScene scene,
        MaterialContact? contact)
    {
        if (mat.Custom is { } custom)
        {
            if (!ReferenceEquals(_activeCustomMaterial, custom))
            {
                DisposeCustomRenderer();
                _activeCustomMaterial = custom;
                try
                {
                    _customRenderer = custom.Factory();
                }
                catch (Exception ex)
                {
                    _activeCustomMaterial = null;
                    OnMaterialError?.Invoke(new BloubMaterialError(BloubMaterialErrorPhase.Create, Material, ex));
                    throw;
                }
            }
            double side = Math.Max(1.0, Math.Min(box.Width, box.Height));
            double pixel = BloubConstants.ViewExtent / side;
            var painter = new MaterialPainter(dc, box, frame, _flatRenderer);
            var drawCtx = new CustomMaterialDrawContext(
                dc, box, _materialOwner, scene.Size, pixel,
                _sampler.Clock, scene.Paused, custom.Contact ? contact : null,
                frame, scene.Colors, painter);
            _customRenderer!.DrawBody(drawCtx);
            return;
        }

        switch (mat.BuiltIn)
        {
            case BloubMaterialId.Plush:
                _plushRenderer ??= new PlushMaterialRenderer();
                _plushRenderer.Draw(dc, box, frame, scene.Colors, scene.Size, _sampler.Clock, scene.Paused, mat.PlushBrush, contact, _renderVersion, renderScale);
                break;

            case BloubMaterialId.Sticker:
                _stickerRenderer ??= new StickerMaterialRenderer();
                _stickerRenderer.Draw(dc, box, frame, scene, _sampler.Clock, _renderVersion, renderScale);
                break;

            case BloubMaterialId.Matrix:
                _matrixRenderer ??= new MatrixMaterialRenderer();
                _matrixRenderer.Draw(dc, box, frame, scene, _renderVersion, renderScale);
                break;

            default:
                _flatRenderer.Draw(dc, box, frame, scene.Colors);
                break;
        }
    }

    private void DisposeCustomRenderer()
    {
        if (_customRenderer is not null)
        {
            try
            {
                _customRenderer.Release(_materialOwner);
                _customRenderer.Dispose();
            }
            catch (Exception ex)
            {
                OnMaterialError?.Invoke(new BloubMaterialError(BloubMaterialErrorPhase.Dispose, Material, ex));
            }
            _customRenderer = null;
        }
        _activeCustomMaterial = null;
    }

    // --- Pointer Interaction (Gaze follow + Plush brushing) ---

    private void UpdatePointerFromEvent(PointerEvent e, bool isDown, bool? pressedOverride = null)
    {
        if (_scene is not { Paused: false } scene) return;
        bool touch = e.PointerType == PointerType.Touch;
        if (scene.Follow && !touch && pressedOverride is null) _pointerGaze = e.Position;
        if (!_resolvedMaterial.NeedsContact || !e.IsPrimary) return;
        bool pressed = pressedOverride ?? ((e.Buttons & PointerButtons.Left) != 0);
        _pointerContact = touch && !pressed ? null : new Contact(e.Position, pressed);
        if (isDown) _pendingTap = _pointerContact;
    }

    private bool TryLocate(Point position, out Rect rect, out double x, out double y)
    {
        rect = _surfaceRef.Current?.GetBoundingClientRect() ?? default;
        x = position.X - rect.Left;
        y = position.Y - rect.Top;
        return x >= 0 && x < rect.Width && y >= 0 && y < rect.Height;
    }

    private BloubPoint? ReadGaze(AvatarScene scene)
    {
        if (scene.Paused || !scene.Follow || !scene.StateFollowsPointer || _pointerGaze is not { } position
            || !TryLocate(position, out var rect, out double x, out double y)) return null;
        return new BloubPoint((x / rect.Width - 0.5) * PointerSensitivity, (y / rect.Height - 0.5) * PointerSensitivity);
    }

    private MaterialContact? ReadContact()
    {
        var active = _pointerContact is { Pressed: true } ? _pointerContact : (_pendingTap ?? _pointerContact);
        _pendingTap = null;
        if (active is not { } contact || !TryLocate(contact.Position, out var rect, out double x, out double y)) return null;
        double scale = BloubConstants.ViewExtent / Math.Min(rect.Width, rect.Height);
        return new MaterialContact((x - rect.Width * 0.5) * scale, (y - rect.Height * 0.5) * scale, contact.Pressed);
    }

    private void OnSurfacePointerMove(PointerEvent e) => UpdatePointerFromEvent(e, isDown: false);

    private void OnSurfacePointerDown(PointerEvent e)
    {
        UpdatePointerFromEvent(e, isDown: true, pressedOverride: e.Button == PointerButtons.Left);
        if (!Paused && e.IsPrimary && _resolvedMaterial.NeedsContact && e.Button == PointerButtons.Left)
        {
            _surfaceRef.Current?.SetPointerCapture(e.PointerId);
        }
    }

    private void OnSurfacePointerUp(PointerEvent e)
    {
        if (_resolvedMaterial.NeedsContact)
        {
            _surfaceRef.Current?.ReleasePointerCapture(e.PointerId);
        }
        UpdatePointerFromEvent(e, isDown: false, pressedOverride: false);
        OnClick?.Invoke(e);
    }

    private void OnSurfacePointerLeave(PointerEvent e)
    {
        if (e.PointerType != PointerType.Touch) _pointerGaze = null;
        if (e.IsPrimary) _pointerContact = null;
    }

    private void OnSurfacePointerCancel(PointerEvent e)
    {
        OnSurfacePointerLeave(e);
        if (e.IsPrimary) _pendingTap = null;
    }

    // --- 60fps Shared Scheduler Animation Loop (Zero DOM Rebuilds) ---

    private void ReportStatus(BloubRenderStatus status, Exception? cause = null)
    {
        if (_renderStatus == status) return;
        _renderStatus = status;
        OnRenderStatus?.Invoke(status, cause);
    }

    private void EnsureLoopOrStop()
    {
        if (Paused)
        {
            StopLoop();
            _sampler.Suspend();
            _pointerGaze = null;
            _pointerContact = null;
            _pendingTap = null;
            return;
        }

        if (_scheduler is not null || !IsMounted || Root is not { } root) return;
        _scheduler = BloubScheduler.For(root);
        _scheduler.Subscribe(this);
    }

    internal void OnScheduledTick(double dt)
    {
        if (!IsMounted)
        {
            StopLoop();
            return;
        }
        var scene = EnsureScene();
        if (scene.Paused)
        {
            StopLoop();
            _sampler.Suspend();
            return;
        }

        _clockSeconds += dt;
        if (TrySampleForDisplay()) InvalidateSurface();
    }

    private bool TrySampleForDisplay()
    {
        try
        {
            SampleCurrentFrame();
        }
        catch (Exception error)
        {
            // A custom pose runs on the shared display tick. Keep the last
            // good frame and let the other avatars continue animating.
            StopLoop();
            _sampler.Suspend();
            ReportStatus(BloubRenderStatus.Error, error);
            return false;
        }
        ReportStatus(BloubRenderStatus.Ready);
        return true;
    }

    private void StopLoop()
    {
        _scheduler?.Unsubscribe(this);
        _scheduler = null;
    }

    private void InvalidateSurface()
    {
        (_surfaceRef.Current as DrawingSurfaceElement)?.InvalidatePaint();
    }
}
