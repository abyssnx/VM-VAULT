using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;

namespace VMVault.App.Services;

/// <summary>
/// Copies secrets excluding them from Windows clipboard history / cloud sync, and clears them after a delay
/// only if the clipboard still holds our copy (sequence number unchanged), so later user copies are kept.
/// </summary>
public sealed class ClipboardService(SettingsService settings)
{
    [DllImport("user32.dll")] static extern uint GetClipboardSequenceNumber();

    DispatcherTimer? _timer;
    uint _ourSeq;
    public event Action<string>? Notice;

    public void CopySecret(char[] secret, string label)
    {
        try
        {
            var data = new DataObject();
            data.SetData(DataFormats.UnicodeText, new string(secret));
            // https://learn.microsoft.com/windows/win32/dataxchg/clipboard-formats#cloud-clipboard-and-clipboard-history-formats
            data.SetData("ExcludeClipboardContentFromMonitorProcessing", new MemoryStream(new byte[] { 0, 0, 0, 0 }));
            data.SetData("CanIncludeInClipboardHistory", new MemoryStream(BitConverter.GetBytes(0)));
            data.SetData("CanUploadToCloudClipboard", new MemoryStream(BitConverter.GetBytes(0)));
            SetWithRetry(data);
        }
        finally { Array.Clear(secret); }
        _ourSeq = GetClipboardSequenceNumber();
        ScheduleClear();
        Notice?.Invoke($"{label} copiado. Se borrará del portapapeles en {settings.Current.ClipboardClearSeconds} s.");
    }

    public void CopyText(string text, string label)
    {
        SetWithRetry(new DataObject(DataFormats.UnicodeText, text));
        Notice?.Invoke($"{label} copiado.");
    }

    void ScheduleClear()
    {
        _timer?.Stop();
        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(Math.Max(5, settings.Current.ClipboardClearSeconds)) };
        _timer.Tick += (_, _) => { _timer.Stop(); ClearIfOurs(); };
        _timer.Start();
    }

    /// <summary>Also called on lock and exit.</summary>
    public void ClearIfOurs()
    {
        if (_ourSeq == 0 || GetClipboardSequenceNumber() != _ourSeq) { _ourSeq = 0; return; }
        try { Clipboard.Clear(); } catch (COMException) { }
        _ourSeq = 0;
    }

    static void SetWithRetry(IDataObject data)
    {
        for (int i = 0; ; i++)
        {
            try { Clipboard.SetDataObject(data, copy: true); return; }
            catch (COMException) when (i < 5) { Thread.Sleep(50); } // clipboard busy in another process
        }
    }
}

/// <summary>Locks after inactivity (system-wide input idle time) and when Windows session is locked.</summary>
public sealed class AutoLockService : IDisposable
{
    [StructLayout(LayoutKind.Sequential)] struct LASTINPUTINFO { public uint cbSize; public uint dwTime; }
    [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LASTINPUTINFO plii);

    readonly SettingsService _settings;
    readonly VaultService _vault;
    readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(15) };

    public AutoLockService(SettingsService settings, VaultService vault)
    {
        _settings = settings; _vault = vault;
        _timer.Tick += (_, _) => Check();
        _timer.Start();
        SystemEvents.SessionSwitch += OnSessionSwitch;
    }

    public static TimeSpan IdleTime()
    {
        var info = new LASTINPUTINFO { cbSize = (uint)Marshal.SizeOf<LASTINPUTINFO>() };
        return GetLastInputInfo(ref info) ? TimeSpan.FromMilliseconds(unchecked((uint)Environment.TickCount - info.dwTime)) : TimeSpan.Zero;
    }

    void Check()
    {
        var minutes = _settings.Current.AutoLockMinutes;
        if (minutes > 0 && _vault.IsUnlocked && IdleTime() >= TimeSpan.FromMinutes(minutes)) _vault.Lock();
    }

    void OnSessionSwitch(object? sender, SessionSwitchEventArgs e)
    {
        if (e.Reason is SessionSwitchReason.SessionLock or SessionSwitchReason.ConsoleDisconnect or SessionSwitchReason.RemoteDisconnect
            && _settings.Current.LockOnSessionLock)
            Application.Current.Dispatcher.Invoke(_vault.Lock);
    }

    public void Dispose() { _timer.Stop(); SystemEvents.SessionSwitch -= OnSessionSwitch; }
}

/// <summary>Per-user autostart through HKCU\...\Run (no admin rights).</summary>
public static class StartupRegistration
{
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run", Name = "VMVault";

    public static void Apply(bool enabled)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey);
        if (enabled) key.SetValue(Name, $"\"{Environment.ProcessPath}\" --minimized");
        else key.DeleteValue(Name, throwOnMissingValue: false);
    }
}

/// <summary>Quick connections. Passwords are never passed on command lines: the user pastes them from the clipboard.</summary>
public static class ConnectionLauncher
{
    public static string? FindOnPath(string exe)
    {
        var dirs = (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries)
            .Append(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "OpenSSH"))
            .Append(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "WindowsApps"));
        return dirs.Select(d => { try { return Path.Combine(d.Trim(), exe); } catch (ArgumentException) { return null; } })
                   .FirstOrDefault(p => p != null && File.Exists(p));
    }

    public static string Describe() =>
        $"OpenSSH: {(FindOnPath("ssh.exe") is null ? "no encontrado" : "disponible")} · Windows Terminal: {(FindOnPath("wt.exe") is null ? "no encontrado" : "disponible")} · mstsc: {(FindOnPath("mstsc.exe") is null ? "no encontrado" : "disponible")}";

    public static void Ssh(string host, int port, string? user)
    {
        ValidateHost(host);
        var ssh = FindOnPath("ssh.exe") ?? throw new InvalidOperationException("No se encuentra el cliente OpenSSH (ssh.exe).");
        var target = string.IsNullOrWhiteSpace(user) ? host : $"{user}@{host}";
        if (target.StartsWith('-')) throw new InvalidOperationException("Destino SSH no válido.");
        var wt = FindOnPath("wt.exe");
        var psi = wt is not null ? new ProcessStartInfo(wt) : new ProcessStartInfo(ssh);
        if (wt is not null) { psi.ArgumentList.Add("new-tab"); psi.ArgumentList.Add("--title"); psi.ArgumentList.Add(target); psi.ArgumentList.Add(ssh); }
        psi.ArgumentList.Add("-p"); psi.ArgumentList.Add(port.ToString());
        psi.ArgumentList.Add("--"); psi.ArgumentList.Add(target);
        psi.UseShellExecute = false;
        Process.Start(psi)?.Dispose();
    }

    public static void Rdp(string host, int port)
    {
        ValidateHost(host);
        var psi = new ProcessStartInfo(FindOnPath("mstsc.exe") ?? "mstsc.exe") { UseShellExecute = false };
        psi.ArgumentList.Add($"/v:{host}:{port}");
        Process.Start(psi)?.Dispose();
    }

    public static void Web(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https"))
            throw new InvalidOperationException("Solo se permiten URL http o https.");
        Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true })?.Dispose();
    }

    public static void OpenFolder(string path)
    {
        var dir = File.Exists(path) ? Path.GetDirectoryName(path)! : path;
        if (!Directory.Exists(dir)) throw new InvalidOperationException("La carpeta no existe.");
        Process.Start(new ProcessStartInfo("explorer.exe") { ArgumentList = { dir }, UseShellExecute = false })?.Dispose();
    }

    /// <summary>Hostnames, IPv4/IPv6 only: rejects anything that could be read as an option.</summary>
    static void ValidateHost(string host)
    {
        if (string.IsNullOrWhiteSpace(host) || host.StartsWith('-') || Uri.CheckHostName(host) == UriHostNameType.Unknown)
            throw new InvalidOperationException($"Destino no válido: {host}");
    }
}
