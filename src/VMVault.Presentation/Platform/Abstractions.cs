using VMVault.Core.Model;
using VMVault.Presentation.ViewModels;

namespace VMVault.Presentation.Platform;

/// <summary>
/// Everything the view models need from the UI framework or the operating system. The desktop front end (Avalonia)
/// implements these per platform; tests use fakes. Nothing here may log or persist secrets.
/// </summary>
public interface IUiScheduler
{
    /// <summary>Runs <paramref name="action"/> once on the UI thread after <paramref name="delay"/>. Dispose to cancel.</summary>
    IDisposable Delay(TimeSpan delay, Action action);
    /// <summary>Runs <paramref name="action"/> on the UI thread every <paramref name="interval"/>. Dispose to stop.</summary>
    IDisposable Every(TimeSpan interval, Action action);
    /// <summary>Queues <paramref name="action"/> on the UI thread.</summary>
    void Post(Action action);
}

public sealed record LabChoice(LabTemplates.Template Template, string Name, string? Domain);

/// <summary>Modal dialogs and pickers. Password results are char arrays the caller must clear.</summary>
public interface IDialogService
{
    Task<bool> ConfirmAsync(string title, string message, bool warning = false, string yes = "Sí", string no = "No");
    Task AlertAsync(string title, string message, bool error = false);
    Task<string?> AskTextAsync(string title, string label, string initial);
    Task<char[]?> AskPasswordAsync(string title, string label);
    Task<(char[] Current, char[] Next)?> AskNewMasterPasswordAsync();
    Task<string?> SaveFileAsync(string title, string suggestedName, string filterName, string extension);
    Task<string?> OpenFileAsync(string title, string filterName, IReadOnlyList<string> extensions, string? startFolder = null);
    Task<string?> PickFolderAsync(string title);
    Task<bool> EditCredentialAsync(MainViewModel main, Credential credential, bool isNew);
    Task<LabChoice?> PickLabTemplateAsync();
    /// <summary>"Añadir servidor": name, product and address, validated with <see cref="ServerEndpoints.BuildUrl"/>.</summary>
    Task<VMVault.Presentation.Services.ServerChoice?> AddServerAsync();
    Task ShowPersonalizationAsync(MainViewModel main);
    void OpenQuickPalette(MainViewModel main);
}

/// <summary>Theme, accent and density are applied by the front end.</summary>
public interface IAppearanceHost
{
    void ApplyTheme(string theme);
    void ApplyAppearance();
}

/// <summary>System clipboard. Implementations exclude sensitive copies from clipboard history where the OS allows it.</summary>
public interface IClipboardBackend
{
    /// <summary>Sets the text and returns a token that identifies this copy (used to avoid clearing a later copy of the user).</summary>
    Task<object?> SetTextAsync(string text, bool sensitive);
    /// <summary>True if the clipboard still holds the copy identified by <paramref name="token"/>.</summary>
    Task<bool> StillOursAsync(object token);
    Task ClearAsync();
}

/// <summary>Time since the last user input. Where the OS gives no system-wide value, input in VM Vault's own windows.</summary>
public interface IIdleMonitor
{
    TimeSpan IdleTime { get; }
    /// <summary>Short description for Configuración (e.g. "actividad de todo el sistema").</summary>
    string Scope { get; }
}

/// <summary>Raised when the OS session is locked or disconnected. Implementations may never raise it (unsupported).</summary>
public interface ISessionLockMonitor
{
    event Action? SessionLocked;
    bool IsSupported { get; }
}

/// <summary>Per-user start at login (no administrator rights).</summary>
public interface IAutoStart
{
    bool IsSupported { get; }
    void Apply(bool enabled);
}

/// <summary>Quick connections. Passwords are never passed on command lines: the user pastes them from the clipboard.</summary>
public interface IConnectionLauncher
{
    string Describe();
    /// <summary>False where VM Vault cannot open an SSH client yet: the button is hidden instead of failing.</summary>
    bool CanSsh { get; }
    bool CanRdp { get; }
    void Ssh(string host, int port, string? user);
    void Rdp(string host, int port);
    void Web(string url);
    void OpenFolder(string path);
}

/// <summary>Names used in the interface for the current operating system.</summary>
public interface IPlatformInfo
{
    /// <summary>"Windows", "Linux" or "macOS".</summary>
    string Name { get; }
    string Version { get; }
}
