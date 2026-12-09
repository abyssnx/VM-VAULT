using System.Security.Cryptography;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using VMVault.Presentation.Platform;
using VMVault.Presentation.Services;
using VMVault.Presentation.ViewModels;

namespace VMVault.App;

/// <summary>UI-thread timers on top of Avalonia's dispatcher.</summary>
public sealed class AvaloniaScheduler : IUiScheduler
{
    public IDisposable Delay(TimeSpan delay, Action action) => Start(delay, action, repeat: false);
    public IDisposable Every(TimeSpan interval, Action action) => Start(interval, action, repeat: true);
    public void Post(Action action) => Dispatcher.UIThread.Post(action);

    static IDisposable Start(TimeSpan interval, Action action, bool repeat)
    {
        var t = new DispatcherTimer { Interval = interval };
        t.Tick += (_, _) => { if (!repeat) t.Stop(); action(); };
        t.Start();
        return new Stopper(t);
    }

    sealed class Stopper(DispatcherTimer t) : IDisposable { public void Dispose() => t.Stop(); }
}

/// <summary>Windows currently open, for dialog owners and the clipboard.</summary>
public static class OpenWindows
{
    public static IReadOnlyList<Window> All =>
        (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.Windows ?? [];

    /// <summary>The active window, else the main window, else any visible window.</summary>
    public static Window? Owner =>
        All.FirstOrDefault(w => w.IsActive) ?? All.OfType<MainWindow>().FirstOrDefault(w => w.IsVisible) ?? All.FirstOrDefault(w => w.IsVisible);
}

/// <summary>Theme (light/dark), accent colour and density. Accent replaces the Fluent theme's SystemAccentColor family.</summary>
public sealed class AppearanceHost(SettingsService settings) : IAppearanceHost
{
    public void ApplyTheme(string theme)
    {
        if (Application.Current is not { } app) return;
        app.RequestedThemeVariant = theme == "Light" ? ThemeVariant.Light : ThemeVariant.Dark;
        ApplyAppearance();
    }

    public void ApplyAppearance()
    {
        if (Application.Current is not { } app) return;
        var s = settings.Current;
        var r = app.Resources;
        var c = s.Accent == "Windows" ? SystemAccent() : Color.FromUInt32(0xFF000000 | AccentOption.RgbOf(s.Accent));
        r["SystemAccentColor"] = c;
        r["SystemAccentColorLight1"] = Shade(c, 0.15); r["SystemAccentColorLight2"] = Shade(c, 0.3); r["SystemAccentColorLight3"] = Shade(c, 0.45);
        r["SystemAccentColorDark1"] = Shade(c, -0.15); r["SystemAccentColorDark2"] = Shade(c, -0.3); r["SystemAccentColorDark3"] = Shade(c, -0.45);
        r["AccentBrush"] = new SolidColorBrush(c);
        bool compact = s.Density == "Compact";
        r["RowHeight"] = compact ? 30.0 : 40.0;
        r["CardPadding"] = new Thickness(compact ? 12 : 16);
        r["ListItemPadding"] = compact ? new Thickness(12, 5, 12, 5) : new Thickness(14, 10, 14, 10);
    }

    public static Color SystemAccent() =>
        Application.Current?.PlatformSettings?.GetColorValues().AccentColor1 is { A: > 0 } c ? c : Color.FromRgb(0x25, 0x63, 0xEB);

    /// <summary>Mixes towards white (t &gt; 0) or black (t &lt; 0).</summary>
    public static Color Shade(Color c, double t)
    {
        byte Mix(byte v) => (byte)Math.Round(t >= 0 ? v + (255 - v) * t : v * (1 + t));
        return Color.FromRgb(Mix(c.R), Mix(c.G), Mix(c.B));
    }
}

/// <summary>
/// Cross-platform clipboard through Avalonia. There is no change counter on X11/Wayland/macOS, so "still ours" compares a keyed
/// HMAC of the current text with the one we set (the key is random per run; the secret itself is not kept).
/// </summary>
public sealed class AvaloniaClipboard : IClipboardBackend
{
    readonly byte[] _key = RandomNumberGenerator.GetBytes(32);

    static IClipboard Clipboard => (OpenWindows.Owner ?? OpenWindows.All.FirstOrDefault())?.Clipboard
        ?? throw new InvalidOperationException("No hay ninguna ventana abierta para acceder al portapapeles.");

    public async Task<object?> SetTextAsync(string text, bool sensitive)
    {
        await Clipboard.SetTextAsync(text);
        return sensitive ? Mac(text) : null;
    }

    public async Task<bool> StillOursAsync(object token)
    {
        if (token is not byte[] mac) return false;
        var current = await Clipboard.TryGetTextAsync();
        return current is not null && CryptographicOperations.FixedTimeEquals(mac, Mac(current));
    }

    public Task ClearAsync() => Clipboard.ClearAsync();

    byte[] Mac(string text) => HMACSHA256.HashData(_key, System.Text.Encoding.UTF8.GetBytes(text));
}

/// <summary>Idle time measured from input in VM Vault's own windows (used where the OS offers no system-wide value).</summary>
public sealed class AppInputIdleMonitor : IIdleMonitor
{
    long _lastInput = Environment.TickCount64;

    public AppInputIdleMonitor()
    {
        void Touch(object? s, RoutedEventArgs e) => Interlocked.Exchange(ref _lastInput, Environment.TickCount64);
        InputElement.KeyDownEvent.AddClassHandler<TopLevel>(Touch, RoutingStrategies.Tunnel, handledEventsToo: true);
        InputElement.PointerMovedEvent.AddClassHandler<TopLevel>(Touch, RoutingStrategies.Tunnel, handledEventsToo: true);
        InputElement.PointerPressedEvent.AddClassHandler<TopLevel>(Touch, RoutingStrategies.Tunnel, handledEventsToo: true);
        InputElement.PointerWheelChangedEvent.AddClassHandler<TopLevel>(Touch, RoutingStrategies.Tunnel, handledEventsToo: true);
    }

    public TimeSpan IdleTime => TimeSpan.FromMilliseconds(Environment.TickCount64 - Interlocked.Read(ref _lastInput));
    public string Scope => "la actividad en las ventanas de VM Vault";
}

public sealed class NoSessionLockMonitor : ISessionLockMonitor
{
    public event Action? SessionLocked { add { } remove { } }
    public bool IsSupported => false;
}

public sealed class NoAutoStart : IAutoStart
{
    public bool IsSupported => false;
    public void Apply(bool enabled) => throw new PlatformNotSupportedException("El arranque automático no está disponible en este sistema.");
}

public sealed class PlatformInfo : IPlatformInfo
{
    public string Name => OperatingSystem.IsWindows() ? "Windows" : OperatingSystem.IsMacOS() ? "macOS" : "Linux";
    public string Version => Environment.OSVersion.VersionString;
}
