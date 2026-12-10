using VMVault.Presentation.Platform;

namespace VMVault.Presentation.Services;

/// <summary>
/// Copies secrets (excluded from clipboard history where the platform allows it) and clears them after a delay,
/// only if the clipboard still holds our copy, so a later copy made by the user is kept.
/// </summary>
public sealed class ClipboardService(SettingsService settings, IClipboardBackend backend, IUiScheduler scheduler)
{
    IDisposable? _timer;
    object? _ours;
    public event Action<string>? Notice;

    public async Task CopySecretAsync(char[] secret, string label)
    {
        try
        {
            // UI clipboards only take strings: this copy lives in managed memory until collected (see SECURITY.md).
            _ours = await backend.SetTextAsync(new string(secret), sensitive: true);
        }
        finally { Array.Clear(secret); }
        _timer?.Dispose();
        _timer = scheduler.Delay(TimeSpan.FromSeconds(Math.Max(5, settings.Current.ClipboardClearSeconds)), () => _ = ClearIfOursAsync());
        Notice?.Invoke($"{label} en el portapapeles. Se borrará en {settings.Current.ClipboardClearSeconds} s.");
    }

    public async Task CopyTextAsync(string text, string label)
    {
        await backend.SetTextAsync(text, sensitive: false);
        Notice?.Invoke($"{label} en el portapapeles.");
    }

    /// <summary>Also called on lock and exit.</summary>
    public async Task ClearIfOursAsync()
    {
        _timer?.Dispose(); _timer = null;
        var token = _ours;
        _ours = null;
        if (token is null) return;
        try { if (await backend.StillOursAsync(token)) await backend.ClearAsync(); }
        catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.ExternalException) { } // clipboard busy: nothing else to do
    }
}

/// <summary>Locks after inactivity and when the OS session is locked.</summary>
public sealed class AutoLockService : IDisposable
{
    readonly SettingsService _settings;
    readonly VaultService _vault;
    readonly IIdleMonitor _idle;
    readonly ISessionLockMonitor _session;
    readonly IUiScheduler _scheduler;
    readonly IDisposable _timer;

    public AutoLockService(SettingsService settings, VaultService vault, IIdleMonitor idle, ISessionLockMonitor session, IUiScheduler scheduler)
    {
        _settings = settings; _vault = vault; _idle = idle; _session = session; _scheduler = scheduler;
        _timer = scheduler.Every(TimeSpan.FromSeconds(15), Check);
        session.SessionLocked += OnSessionLocked;
    }

    public void Check()
    {
        var minutes = _settings.Current.AutoLockMinutes;
        if (minutes > 0 && _vault.IsUnlocked && _idle.IdleTime >= TimeSpan.FromMinutes(minutes)) _vault.Lock();
    }

    void OnSessionLocked()
    {
        if (_settings.Current.LockOnSessionLock) _scheduler.Post(_vault.Lock);
    }

    public void Dispose() { _timer.Dispose(); _session.SessionLocked -= OnSessionLocked; }
}

/// <summary>Checks shared by every platform's connection launcher.</summary>
public static class ConnectionGuards
{
    /// <summary>Hostnames, IPv4/IPv6 only: rejects anything that could be read as an option.</summary>
    public static void ValidateHost(string host)
    {
        if (string.IsNullOrWhiteSpace(host) || host.StartsWith('-') || Uri.CheckHostName(host) == UriHostNameType.Unknown)
            throw new InvalidOperationException($"Destino no válido: {host}");
    }

    public static string SshTarget(string host, string? user)
    {
        ValidateHost(host);
        // Windows Terminal (wt.exe) splits its own command line on ';' even inside ArgumentList, so a user name such as
        // "x; new-tab cmd" would start another command. Only characters that appear in real account names are accepted.
        if (user is not null && (user.StartsWith('-') || !user.All(c => char.IsLetterOrDigit(c) || c is '.' or '_' or '-' or '\\' or '$' or '@')))
            throw new InvalidOperationException("Usuario SSH no válido.");
        return string.IsNullOrWhiteSpace(user) ? host : $"{user}@{host}";
    }

    public static Uri WebUri(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https"))
            throw new InvalidOperationException("Solo se permiten URL http o https.");
        return uri;
    }

    public static string FolderOf(string path)
    {
        var dir = File.Exists(path) ? Path.GetDirectoryName(path)! : path;
        if (!Directory.Exists(dir)) throw new InvalidOperationException("La carpeta no existe.");
        return dir;
    }
}
