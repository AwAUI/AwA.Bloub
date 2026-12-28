using System;
using System.Collections.Generic;
using System.Globalization;

namespace AwA.Bloub;

/// <summary>Host palette theme variant.</summary>
public enum BloubTheme
{
    Light = 0,
    Dark = 1,
}

/// <summary>Built-in Bloub color palette identifiers in canonical display order.</summary>
public enum BloubColorId
{
    Ink = 0,
    Brown = 1,
    Red = 2,
    Orange = 3,
    Amber = 4,
    Green = 5,
    Turquoise = 6,
    Blue = 7,
    Purple = 8,
    Pink = 9,
    Gray = 10,
}

/// <summary>Named palette entry with light and dark hex values.</summary>
public sealed record PaletteColor(BloubColorId Id, string Key, string LightHex, string DarkHex)
{
    public AvatarColors Light { get; } = BloubColors.FromPresetHex(LightHex);
    public AvatarColors Dark { get; } = BloubColors.FromPresetHex(DarkHex);
    public AvatarColors ForTheme(BloubTheme theme) => theme == BloubTheme.Dark ? Dark : Light;
}

/// <summary>User-defined custom color with light and dark theme palettes.</summary>
public sealed class CustomColor
{
    public string Name { get; }
    public AvatarColors Light { get; }
    public AvatarColors Dark { get; }

    internal CustomColor(string name, AvatarColors light, AvatarColors dark)
    {
        Name = name;
        Light = light;
        Dark = dark;
    }

    public AvatarColors ForTheme(BloubTheme theme) => theme == BloubTheme.Dark ? Dark : Light;
}

/// <summary>Options for <see cref="BloubColors.Define"/>.</summary>
public sealed class ColorOptions
{
    public string? Name { get; init; }
    public required string Body { get; init; }
    public string? Eyes { get; init; }
    public string? DarkBody { get; init; }
    public string? DarkEyes { get; init; }
}

/// <summary>Color selection accepting a built-in <see cref="BloubColorId"/>, hex string (<c>#rrggbb</c>), palette key, or <see cref="CustomColor"/>.</summary>
public readonly struct ColorValue : IEquatable<ColorValue>
{
    private readonly BloubColorId? _id;
    private readonly string? _raw;
    private readonly CustomColor? _custom;

    public ColorValue(BloubColorId id) { _id = id; _raw = null; _custom = null; }
    public ColorValue(string idOrHex) { _id = null; _raw = idOrHex; _custom = null; }
    public ColorValue(CustomColor custom) { _id = null; _raw = null; _custom = custom; }

    public bool IsDefault => _id is null && _raw is null && _custom is null;

    public static implicit operator ColorValue(BloubColorId id) => new(id);
    public static implicit operator ColorValue(string idOrHex) => new(idOrHex);
    public static implicit operator ColorValue(CustomColor custom) => new(custom);

    internal AvatarColors Resolve(BloubTheme theme)
    {
        if (_id is { } id) return BloubColors.Get(id).ForTheme(theme);
        if (_custom is not null) return _custom.ForTheme(theme);
        if (_raw is not null) return BloubColors.ResolveString(_raw, theme);
        return BloubColors.Get(BloubColors.Default).ForTheme(theme);
    }

    public bool Equals(ColorValue other)
        => _id == other._id && string.Equals(_raw, other._raw, StringComparison.Ordinal) && ReferenceEquals(_custom, other._custom);

    public override bool Equals(object? obj) => obj is ColorValue other && Equals(other);
    public override int GetHashCode() => HashCode.Combine(_id, _raw, _custom);
    public static bool operator ==(ColorValue left, ColorValue right) => left.Equals(right);
    public static bool operator !=(ColorValue left, ColorValue right) => !left.Equals(right);
}

/// <summary>Built-in Bloub color swatches and custom color definitions.</summary>
public static class BloubColors
{
    private const string Black = "#000000";
    private const string White = "#ffffff";

    public const BloubColorId Default = BloubColorId.Ink;

    public static readonly IReadOnlyList<PaletteColor> All =
    [
        new(BloubColorId.Ink, "ink", Black, White),
        new(BloubColorId.Brown, "brown", "#a16c39", "#a36e3a"),
        new(BloubColorId.Red, "red", "#fb2c3f", "#fe3342"),
        new(BloubColorId.Orange, "orange", "#fe6a10", "#fd690d"),
        new(BloubColorId.Amber, "amber", "#f69312", "#f79411"),
        new(BloubColorId.Green, "green", "#13c16f", "#13c16f"),
        new(BloubColorId.Turquoise, "turquoise", "#15b8a3", "#15baa6"),
        new(BloubColorId.Blue, "blue", "#1e86fc", "#1f87fc"),
        new(BloubColorId.Purple, "purple", "#905afa", "#935efd"),
        new(BloubColorId.Pink, "pink", "#f93498", "#fd369b"),
        new(BloubColorId.Gray, "gray", "#959595", "#777777"),
    ];

    private static readonly Dictionary<string, PaletteColor> s_byKey = BuildLookup();

    private static Dictionary<string, PaletteColor> BuildLookup()
    {
        var map = new Dictionary<string, PaletteColor>(StringComparer.OrdinalIgnoreCase);
        foreach (var color in All) map[color.Key] = color;
        return map;
    }

    public static PaletteColor Get(BloubColorId id)
    {
        int idx = (int)id;
        if ((uint)idx >= (uint)All.Count)
        {
            throw new ArgumentOutOfRangeException(nameof(id), id, "Unknown color id.");
        }
        return All[idx];
    }

    public static bool IsHex(string? value)
    {
        if (value is null || value.Length != 7 || value[0] != '#') return false;
        for (int i = 1; i < 7; i++)
        {
            char c = value[i];
            bool hex = (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F');
            if (!hex) return false;
        }
        return true;
    }

    public static Rgb ParseHex(string hex)
    {
        if (!IsHex(hex))
        {
            throw new FormatException($"Expected a six-digit hex color, got '{hex}'.");
        }
        int val = int.Parse(hex.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        return new Rgb(((val >> 16) & 255) / 255.0, ((val >> 8) & 255) / 255.0, (val & 255) / 255.0);
    }

    internal static AvatarColors FromPresetHex(string hex)
        => new(ParseHex(hex), ParseHex(string.Equals(hex, White, StringComparison.OrdinalIgnoreCase) ? Black : White));

    /// <summary>Pick the higher-contrast eye color using relative luminance in linear RGB.</summary>
    public static Rgb ContrastEye(Rgb body)
    {
        static double Linear(double v) => v <= 0.04045 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
        double y = 0.2126 * Linear(body.R) + 0.7152 * Linear(body.G) + 0.0722 * Linear(body.B);
        return ParseHex((y + 0.05) * (y + 0.05) > 0.05 * 1.05 ? Black : White);
    }

    private static AvatarColors CustomPalette(string bodyHex, string? eyesHex)
    {
        var body = ParseHex(bodyHex);
        var eyes = eyesHex is null ? ContrastEye(body) : ParseHex(eyesHex);
        return new AvatarColors(body, eyes);
    }

    /// <summary>Define a reusable custom color with optional dark theme overrides.</summary>
    public static CustomColor Define(ColorOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var light = CustomPalette(options.Body, options.Eyes);
        var dark = (options.DarkBody is not null || options.DarkEyes is not null)
            ? CustomPalette(options.DarkBody ?? options.Body, options.DarkEyes ?? options.Eyes)
            : light;
        return new CustomColor(options.Name ?? "custom", light, dark);
    }

    internal static AvatarColors ResolveString(string idOrHex, BloubTheme theme)
    {
        if (IsHex(idOrHex))
        {
            return CustomPalette(idOrHex, null);
        }
        if (s_byKey.TryGetValue(idOrHex, out var preset))
        {
            return preset.ForTheme(theme);
        }
        throw new ArgumentException($"Invalid color '{idOrHex}'.", nameof(idOrHex));
    }

    public static AvatarColors Resolve(ColorValue value, BloubTheme theme = BloubTheme.Light)
        => value.Resolve(theme);
}
