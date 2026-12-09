using System.Windows;
using System.Windows.Media;

namespace VMVault.App.Services;

/// <summary>
/// User-selectable look: accent color, density and scale. The accent replaces the Fluent accent brushes
/// (which otherwise follow the Windows accent) with a dictionary built at runtime.
/// </summary>
public static class Appearance
{
    public sealed record AccentOption(string Key, string Name, Color? Color)
    {
        public Brush Swatch => new SolidColorBrush(Color ?? SystemColors.AccentColor);
    }

    /// <summary>"Windows" keeps the system accent (Color = null).</summary>
    public static readonly IReadOnlyList<AccentOption> Accents =
    [
        new("Blue", "Azul VM Vault", Rgb(0x25, 0x63, 0xEB)),
        new("Teal", "Verde azulado", Rgb(0x0D, 0x94, 0x88)),
        new("Green", "Verde", Rgb(0x16, 0xA3, 0x4A)),
        new("Violet", "Violeta", Rgb(0x7C, 0x3A, 0xED)),
        new("Orange", "Naranja", Rgb(0xEA, 0x58, 0x0C)),
        new("Red", "Rojo", Rgb(0xDC, 0x26, 0x26)),
        new("Slate", "Grafito", Rgb(0x47, 0x55, 0x69)),
        new("Windows", "Color de Windows", null),
    ];

    public static readonly IReadOnlyList<KeyValuePair<string, string>> Densities = [new("Normal", "Normal"), new("Compact", "Compacta")];
    public static readonly IReadOnlyList<KeyValuePair<double, string>> Scales = [new(0.9, "90 %"), new(1.0, "100 %"), new(1.1, "110 %"), new(1.25, "125 %")];

    static readonly string[] FillKeys =
    [
        "AccentFillColorDefaultBrush", "AccentFillColorSelectedTextBackgroundBrush", "AccentButtonBackground",
        "CheckBoxCheckBackgroundFillChecked", "CheckBoxCheckBackgroundFillIndeterminate", "CheckBoxCheckBackgroundStrokeChecked", "CheckBoxCheckBackgroundStrokeIndeterminate",
        "ComboBoxBorderBrushFocused", "ComboBoxItemPillFillBrush", "ListViewItemPillFillBrush", "DatePickerBorderBrushFocused", "DatePickerFocusedBorderBrush",
        "ProgressBarForeground", "ProgressRingForegroundThemeBrush", "TextControlFocusedBorderBrush", "ToggleButtonBackgroundChecked", "ToggleSwitchFillOn", "ToggleSwitchStrokeOn",
        "RadioButtonOuterEllipseCheckedFill", "RadioButtonOuterEllipseCheckedStroke", "SliderThumbBackground", "NavigationViewSelectionIndicatorForeground",
        "TreeViewItemSelectionIndicatorForeground", "CalendarViewSelectedBackground", "CalendarViewSelectedBorderBrush", "CalendarViewTodayBackground", "AccentBrush",
    ];
    static readonly string[] HoverKeys =
    [
        "AccentFillColorSecondaryBrush", "AccentButtonBackgroundPointerOver",
        "CheckBoxCheckBackgroundFillCheckedPointerOver", "CheckBoxCheckBackgroundFillIndeterminatePointerOver", "CheckBoxCheckBackgroundStrokeCheckedPointerOver",
        "CheckBoxCheckBackgroundStrokeIndeterminatePointerOver", "ToggleButtonBackgroundCheckedPointerOver", "ToggleSwitchFillOnPointerOver", "ToggleSwitchStrokeOnPointerOver",
        "RadioButtonCheckOuterEllipseCheckedFillPointerOver", "RadioButtonOuterEllipseCheckedStrokePointerOver", "SliderThumbBackgroundPointerOver",
    ];
    static readonly string[] PressedKeys =
    [
        "AccentFillColorTertiaryBrush", "AccentButtonBackgroundPressed",
        "CheckBoxCheckBackgroundFillCheckedPressed", "CheckBoxCheckBackgroundFillIndeterminatePressed", "CheckBoxCheckBackgroundStrokeCheckedPressed",
        "CheckBoxCheckBackgroundStrokeIndeterminatePressed", "ToggleButtonBackgroundCheckedPressed", "RadioButtonCheckOuterEllipseCheckedFillPressed",
        "RadioButtonCheckOuterEllipseCheckedStrokePressed", "HyperlinkButtonForegroundPressed",
    ];
    static readonly string[] OnAccentKeys =
    [
        "AccentButtonForeground", "AccentButtonForegroundPointerOver", "TextOnAccentFillColorPrimaryBrush",
        "CheckBoxCheckGlyphForegroundChecked", "CheckBoxCheckGlyphForegroundCheckedPointerOver", "CheckBoxCheckGlyphForegroundCheckedPressed",
        "CheckBoxCheckGlyphForegroundIndeterminate", "ToggleButtonForegroundChecked", "ToggleButtonForegroundCheckedPointerOver", "ToggleButtonForegroundCheckedPressed",
    ];

    static Color Rgb(byte r, byte g, byte b) => Color.FromRgb(r, g, b);

    /// <summary>Mixes <paramref name="c"/> towards white (t &gt; 0) or black (t &lt; 0).</summary>
    public static Color Shade(Color c, double t)
    {
        byte Mix(byte v) => (byte)Math.Round(t >= 0 ? v + (255 - v) * t : v * (1 + t));
        return Color.FromRgb(Mix(c.R), Mix(c.G), Mix(c.B));
    }

    public static Color AccentColor(string key) =>
        Accents.FirstOrDefault(a => a.Key == key)?.Color ?? Accents[0].Color!.Value;

    /// <summary>Brushes for the accent; for the Windows accent only the app's own AccentBrush (Fluent keeps its brushes).</summary>
    public static ResourceDictionary BuildAccent(string key, bool light)
    {
        if (key == "Windows") return new ResourceDictionary { ["AccentBrush"] = new SolidColorBrush(SystemColors.AccentColor) };
        var c = AccentColor(key);
        var d = new ResourceDictionary();
        void Set(IEnumerable<string> keys, Color col) { var b = new SolidColorBrush(col); b.Freeze(); foreach (var k in keys) d[k] = b; }
        Set(FillKeys, c);
        Set(HoverKeys, Shade(c, 0.15));
        Set(PressedKeys, Shade(c, -0.15));
        Set(OnAccentKeys, Colors.White);
        Set(["AccentButtonForegroundPressed", "TextOnAccentFillColorSecondaryBrush"], Color.FromArgb(0xD0, 0xFF, 0xFF, 0xFF));
        // Accent-coloured text must stay readable on the page background.
        Set(["AccentTextFillColorPrimaryBrush", "AccentTextFillColorSecondaryBrush"], light ? Shade(c, -0.2) : Shade(c, 0.5));
        Set(["AccentTextFillColorTertiaryBrush"], light ? c : Shade(c, 0.3));
        foreach (var k in new[] { "TextControlBorderBrushFocused", "TextControlElevationBorderFocusedBrush" })
            d[k] = FocusUnderline(light ? c : Shade(c, 0.15), light ? Color.FromArgb(0x0F, 0, 0, 0) : Color.FromArgb(0x12, 0xFF, 0xFF, 0xFF));
        return d;
    }

    // Same shape as the Fluent brush: a 1-px accent line at the bottom of the control's border.
    static LinearGradientBrush FocusUnderline(Color accent, Color line)
    {
        var b = new LinearGradientBrush { MappingMode = BrushMappingMode.Absolute, StartPoint = new(0, 0), EndPoint = new(0, 2), RelativeTransform = new ScaleTransform(1, -1, 0, 0.5) };
        b.GradientStops.Add(new GradientStop(accent, 1));
        b.GradientStops.Add(new GradientStop(line, 1));
        b.Freeze();
        return b;
    }

    public static ResourceDictionary BuildDensity(string density)
    {
        bool compact = density == "Compact";
        return new ResourceDictionary
        {
            ["RowHeight"] = compact ? 30.0 : 40.0,
            ["CardPadding"] = new Thickness(compact ? 12 : 16),
            ["ListItemPadding"] = compact ? new Thickness(12, 5, 12, 5) : new Thickness(14, 10, 14, 10),
        };
    }
}
