using System;
using System.Collections.Generic;
using AwA.Bloub.Rendering;
using AwAUI;
using AwAUI.Graphics;

namespace AwA.Bloub;

/// <summary>Built-in Bloub finishes in canonical display order.</summary>
public enum BloubMaterialId
{
    Flat = 0,
    Plush = 1,
    Sticker = 2,
    Matrix = 3,
}

/// <summary>Renderer lifecycle status matching Bloub's RenderStatus.</summary>
public enum BloubRenderStatus
{
    Ready = 0,
    Lost = 1,
    Unavailable = 2,
    Error = 3,
}

/// <summary>Material lifecycle error phase.</summary>
public enum BloubMaterialErrorPhase
{
    Load = 0,
    Create = 1,
    Draw = 2,
    Release = 3,
    Dispose = 4,
}

/// <summary>Error details delivered to <see cref="BloubBot.OnMaterialError"/>.</summary>
public sealed record BloubMaterialError(BloubMaterialErrorPhase Phase, MaterialValue Material, Exception Cause);

/// <summary>Pointer contact sample in world coordinates (reference circle radii, positive Y down).</summary>
public readonly record struct MaterialContact(double X, double Y, bool Pressed);

/// <summary>Interactive options for the Plush finish.</summary>
public sealed record PlushMaterialOptions(bool Brush = false);

/// <summary>Built-in flat body and eye paint helpers passed to custom materials.</summary>
public sealed class MaterialPainter
{
    private readonly DrawingContext _dc;
    private readonly Rect _bounds;
    private readonly Frame _frame;
    private readonly FlatMaterialRenderer _flat;

    internal MaterialPainter(DrawingContext dc, Rect bounds, Frame frame, FlatMaterialRenderer flat)
    {
        _dc = dc;
        _bounds = bounds;
        _frame = frame;
        _flat = flat;
    }

    public void PaintBody(Rgb color) => _flat.DrawBodyOnly(_dc, _bounds, _frame, color);
    public void PaintEyes(Rgb color) => _flat.DrawEyesOnly(_dc, _bounds, _frame, color);
}

/// <summary>Per-frame draw input passed to a custom material renderer.</summary>
public sealed class CustomMaterialDrawContext
{
    public DrawingContext DrawingContext { get; }
    public Rect Bounds { get; }
    public object Instance { get; }
    public double Size { get; }
    public double Pixel { get; }
    public double ViewExtent => BloubConstants.ViewExtent;
    public double Clock { get; }
    public bool Still { get; }
    public MaterialContact? Contact { get; }
    public Frame Frame { get; }
    public AvatarColors Colors { get; }
    public MaterialPainter Paint { get; }

    internal CustomMaterialDrawContext(
        DrawingContext dc,
        Rect bounds,
        object instance,
        double size,
        double pixel,
        double clock,
        bool still,
        MaterialContact? contact,
        Frame frame,
        AvatarColors colors,
        MaterialPainter paint)
    {
        DrawingContext = dc;
        Bounds = bounds;
        Instance = instance;
        Size = size;
        Pixel = pixel;
        Clock = clock;
        Still = still;
        Contact = contact;
        Frame = frame;
        Colors = colors;
        Paint = paint;
    }
}

/// <summary>User-implemented material renderer created by <c>BloubMaterials.Define</c>.</summary>
public interface ICustomMaterialRenderer : IDisposable
{
    void DrawBody(CustomMaterialDrawContext context);
    void Release(object instance) { }
}

/// <summary>Custom material definition usable in <see cref="BloubBot.Material"/>.</summary>
public sealed class CustomMaterial
{
    public string Name { get; }
    public bool Contact { get; }
    internal Func<ICustomMaterialRenderer> Factory { get; }

    internal CustomMaterial(string name, bool contact, Func<ICustomMaterialRenderer> factory)
    {
        Name = name;
        Contact = contact;
        Factory = factory;
    }
}

/// <summary>Material selection accepting a <see cref="BloubMaterialId"/>, material key string, <see cref="PlushMaterialOptions"/>, or <see cref="CustomMaterial"/>.</summary>
public readonly struct MaterialValue : IEquatable<MaterialValue>
{
    private readonly BloubMaterialId? _id;
    private readonly string? _key;
    private readonly PlushMaterialOptions? _plush;
    private readonly CustomMaterial? _custom;

    public MaterialValue(BloubMaterialId id) { _id = id; _key = null; _plush = null; _custom = null; }
    public MaterialValue(string key) { _id = null; _key = key; _plush = null; _custom = null; }
    public MaterialValue(PlushMaterialOptions plush) { _id = null; _key = null; _plush = plush; _custom = null; }
    public MaterialValue(CustomMaterial custom) { _id = null; _key = null; _plush = null; _custom = custom; }

    public bool IsDefault => _id is null && _key is null && _plush is null && _custom is null;

    public static implicit operator MaterialValue(BloubMaterialId id) => new(id);
    public static implicit operator MaterialValue(string key) => new(key);
    public static implicit operator MaterialValue(PlushMaterialOptions plush) => new(plush);
    public static implicit operator MaterialValue(CustomMaterial custom) => new(custom);

    internal ResolvedMaterial Resolve()
    {
        if (_id is { } id) return new ResolvedMaterial(id, false, null);
        if (_plush is not null) return new ResolvedMaterial(BloubMaterialId.Plush, _plush.Brush, null);
        if (_custom is not null) return new ResolvedMaterial(null, _custom.Contact, _custom);
        if (_key is not null)
        {
            var idFromKey = _key.ToLowerInvariant() switch
            {
                "flat" => BloubMaterialId.Flat,
                "plush" => BloubMaterialId.Plush,
                "sticker" => BloubMaterialId.Sticker,
                "matrix" => BloubMaterialId.Matrix,
                _ => throw new ArgumentException($"Invalid material '{_key}'."),
            };
            return new ResolvedMaterial(idFromKey, false, null);
        }
        return new ResolvedMaterial(BloubMaterials.Default, false, null);
    }

    public bool Equals(MaterialValue other)
        => _id == other._id &&
           string.Equals(_key, other._key, StringComparison.Ordinal) &&
           Equals(_plush, other._plush) &&
           ReferenceEquals(_custom, other._custom);

    public override bool Equals(object? obj) => obj is MaterialValue other && Equals(other);
    public override int GetHashCode() => HashCode.Combine(_id, _key, _plush, _custom);
    public static bool operator ==(MaterialValue left, MaterialValue right) => left.Equals(right);
    public static bool operator !=(MaterialValue left, MaterialValue right) => !left.Equals(right);
}

internal sealed record ResolvedMaterial(BloubMaterialId? BuiltIn, bool NeedsContact, CustomMaterial? Custom)
{
    public bool PlushBrush => BuiltIn == BloubMaterialId.Plush && NeedsContact;
}

/// <summary>Built-in Bloub materials and custom material authoring.</summary>
public static class BloubMaterials
{
    public const BloubMaterialId Default = BloubMaterialId.Flat;

    public static readonly IReadOnlyList<BloubMaterialId> All =
    [
        BloubMaterialId.Flat,
        BloubMaterialId.Plush,
        BloubMaterialId.Sticker,
        BloubMaterialId.Matrix,
    ];

    /// <summary>Create a Plush finish with optional interactive fur brushing.</summary>
    public static MaterialValue Plush(bool brush = false) => new PlushMaterialOptions(brush);

    /// <summary>Define a reusable custom material renderer.</summary>
    public static CustomMaterial Define(string name, Func<ICustomMaterialRenderer> create, bool contact = false)
    {
        ArgumentNullException.ThrowIfNull(create);
        return new CustomMaterial(string.IsNullOrWhiteSpace(name) ? "custom" : name, contact, create);
    }

    /// <summary>Define a lightweight stateless custom material using a draw delegate.</summary>
    public static CustomMaterial Define(string name, Action<CustomMaterialDrawContext> drawBody, bool contact = false)
    {
        ArgumentNullException.ThrowIfNull(drawBody);
        return new CustomMaterial(string.IsNullOrWhiteSpace(name) ? "custom" : name, contact, () => new DelegateMaterialRenderer(drawBody));
    }

    private sealed class DelegateMaterialRenderer : ICustomMaterialRenderer
    {
        private readonly Action<CustomMaterialDrawContext> _draw;
        public DelegateMaterialRenderer(Action<CustomMaterialDrawContext> draw) => _draw = draw;
        public void DrawBody(CustomMaterialDrawContext context) => _draw(context);
        public void Dispose() { }
    }
}
