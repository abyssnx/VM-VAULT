using System.Collections;
using System.Globalization;
using Avalonia;
using Avalonia.Data.Converters;
using Avalonia.Media;
using FluentIcons.Common;
using VMVault.Presentation;

namespace VMVault.App;

/// <summary>Spanish display text for enums, dates and sizes (see <see cref="LabelFormatter"/>).</summary>
public sealed class LabelConverter : IValueConverter
{
    public object? Convert(object? value, Type t, object? p, CultureInfo c) => LabelFormatter.Format(value);
    public object? ConvertBack(object? v, Type t, object? p, CultureInfo c) => throw new NotSupportedException();
}

/// <summary>true / non-empty / non-null / non-zero → true. Parameter "not" inverts. Replaces WPF's Visibility converter.</summary>
public sealed class TruthyConverter : IValueConverter
{
    public static bool IsTruthy(object? value) => value switch
    {
        bool b => b, string s => s.Length > 0, int i => i != 0, ICollection col => col.Count > 0,
        IEnumerable e => e.GetEnumerator().MoveNext(), null => false, _ => true,
    };

    public object? Convert(object? value, Type t, object? p, CultureInfo c) => IsTruthy(value) != (p as string == "not");
    public object? ConvertBack(object? v, Type t, object? p, CultureInfo c) => throw new NotSupportedException();
}

/// <summary>
/// Maps the Segoe MDL2 code points stored in view-model data (sidebar, presets, lab templates) to Fluent System Icons,
/// which ship with the app and render the same on every operating system.
/// </summary>
public sealed class GlyphConverter : IValueConverter
{
    static readonly Dictionary<char, Symbol> Map = new()
    {
        [''] = Symbol.Home, [''] = Symbol.Desktop, [''] = Symbol.Window, [''] = Symbol.WindowConsole,
        [''] = Symbol.Cube, [''] = Symbol.Edit, [''] = Symbol.Key, [''] = Symbol.Star,
        [''] = Symbol.Tag, [''] = Symbol.Archive, [''] = Symbol.Settings, [''] = Symbol.Table,
        [''] = Symbol.Organization, [''] = Symbol.Target, [''] = Symbol.Shield, [''] = Symbol.Bug,
        [''] = Symbol.Open, [''] = Symbol.Server,
    };

    public static Symbol ToSymbol(string? glyph) => glyph is { Length: > 0 } g && Map.TryGetValue(g[0], out var s) ? s : Symbol.Circle;
    public object? Convert(object? value, Type t, object? p, CultureInfo c) => ToSymbol(value as string);
    public object? ConvertBack(object? v, Type t, object? p, CultureInfo c) => throw new NotSupportedException();
}

/// <summary>UI scale (double) → ScaleTransform for a LayoutTransformControl.</summary>
public sealed class ScaleConverter : IValueConverter
{
    public object? Convert(object? value, Type t, object? p, CultureInfo c) => value is double d ? new ScaleTransform(d, d) : new ScaleTransform(1, 1);
    public object? ConvertBack(object? v, Type t, object? p, CultureInfo c) => throw new NotSupportedException();
}

/// <summary>Left indentation (double) → Thickness.</summary>
public sealed class IndentConverter : IValueConverter
{
    public object? Convert(object? value, Type t, object? p, CultureInfo c) => new Thickness(value is double d ? d : 0, 0, 0, 0);
    public object? ConvertBack(object? v, Type t, object? p, CultureInfo c) => throw new NotSupportedException();
}

/// <summary>0xRRGGBB (or null for the system accent) → brush, for the accent swatches.</summary>
public sealed class RgbBrushConverter : IValueConverter
{
    public object? Convert(object? value, Type t, object? p, CultureInfo c) =>
        new SolidColorBrush(value is uint rgb ? Color.FromUInt32(0xFF000000 | rgb) : AppearanceHost.SystemAccent());
    public object? ConvertBack(object? v, Type t, object? p, CultureInfo c) => throw new NotSupportedException();
}
