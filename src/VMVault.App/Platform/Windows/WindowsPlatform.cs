using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32;
using VMVault.Presentation.Platform;
using VMVault.Presentation.Services;

namespace VMVault.App;

/// <summary>
/// Win32 clipboard. Sensitive copies carry the formats that exclude them from clipboard history and cloud sync
/// (https://learn.microsoft.com/windows/win32/dataxchg/clipboard-formats#cloud-clipboard-and-clipboard-history-formats).
/// The sequence number identifies our copy, so a later copy made by the user is never cleared.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed partial class WindowsClipboard(Func<IntPtr> ownerWindow) : IClipboardBackend
{
    const uint CfUnicodeText = 13, GmemMoveable = 0x0002;

    [LibraryImport("user32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool OpenClipboard(IntPtr hWnd);
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool CloseClipboard();
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool EmptyClipboard();
    [LibraryImport("user32.dll")] private static partial IntPtr SetClipboardData(uint format, IntPtr mem);
    [LibraryImport("user32.dll", EntryPoint = "RegisterClipboardFormatW", StringMarshalling = StringMarshalling.Utf16)] private static partial uint RegisterClipboardFormat(string name);
    [LibraryImport("user32.dll")] private static partial uint GetClipboardSequenceNumber();
    [LibraryImport("kernel32.dll")] private static partial IntPtr GlobalAlloc(uint flags, nuint bytes);
    [LibraryImport("kernel32.dll")] private static partial IntPtr GlobalLock(IntPtr mem);
    [LibraryImport("kernel32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool GlobalUnlock(IntPtr mem);
    [LibraryImport("kernel32.dll")] private static partial IntPtr GlobalFree(IntPtr mem);

    public Task<object?> SetTextAsync(string text, bool sensitive)
    {
        WithClipboard(() =>
        {
            EmptyClipboard();
            Put(CfUnicodeText, text.AsSpan(), terminate: true);
            if (sensitive)
            {
                ReadOnlySpan<char> dwordZero = ['\0', '\0'];
                Put(RegisterClipboardFormat("ExcludeClipboardContentFromMonitorProcessing"), dwordZero, terminate: false);
                Put(RegisterClipboardFormat("CanIncludeInClipboardHistory"), dwordZero, terminate: false);
                Put(RegisterClipboardFormat("CanUploadToCloudClipboard"), dwordZero, terminate: false);
            }
        });
        return Task.FromResult<object?>(sensitive ? GetClipboardSequenceNumber() : null);
    }

    public Task<bool> StillOursAsync(object token) => Task.FromResult(token is uint seq && seq == GetClipboardSequenceNumber());

    public Task ClearAsync()
    {
        WithClipboard(() => EmptyClipboard());
        return Task.CompletedTask;
    }

    /// <summary>Copies UTF-16 data (a DWORD 0 is two zero chars) into movable global memory owned by the clipboard afterwards.</summary>
    static unsafe void Put(uint format, ReadOnlySpan<char> data, bool terminate)
    {
        var bytes = (nuint)((data.Length + (terminate ? 1 : 0)) * sizeof(char));
        var mem = GlobalAlloc(GmemMoveable, bytes);
        if (mem == IntPtr.Zero) throw new ExternalException("No se pudo reservar memoria para el portapapeles.");
        var dst = new Span<char>((void*)GlobalLock(mem), data.Length + (terminate ? 1 : 0));
        data.CopyTo(dst);
        if (terminate) dst[^1] = '\0';
        GlobalUnlock(mem);
        if (SetClipboardData(format, mem) == IntPtr.Zero)
        {
            GlobalFree(mem);
            throw new ExternalException("No se pudo escribir en el portapapeles.");
        }
    }

    void WithClipboard(Action action)
    {
        for (int i = 0; !OpenClipboard(ownerWindow()); i++)
        {
            if (i >= 10) throw new ExternalException("El portapapeles está ocupado por otra aplicación.");
            Thread.Sleep(30); // clipboard held by another process
        }
        try { action(); }
        finally { CloseClipboard(); }
    }
}

/// <summary>System-wide idle time (GetLastInputInfo).</summary>
[SupportedOSPlatform("windows")]
public sealed partial class WindowsIdleMonitor : IIdleMonitor
{
    [StructLayout(LayoutKind.Sequential)] struct LastInputInfo { public uint cbSize; public uint dwTime; }
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool GetLastInputInfo(ref LastInputInfo info);

    public TimeSpan IdleTime
    {
        get
        {
            var info = new LastInputInfo { cbSize = (uint)Marshal.SizeOf<LastInputInfo>() };
            return GetLastInputInfo(ref info) ? TimeSpan.FromMilliseconds(unchecked((uint)Environment.TickCount - info.dwTime)) : TimeSpan.Zero;
        }
    }

    public string Scope => "la actividad de todo el sistema";
}

/// <summary>Raises <see cref="SessionLocked"/> on Win+L, console or remote disconnect.</summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsSessionLockMonitor : ISessionLockMonitor, IDisposable
{
    public event Action? SessionLocked;
    public bool IsSupported => true;

    public WindowsSessionLockMonitor() => SystemEvents.SessionSwitch += OnSwitch;

    void OnSwitch(object? sender, SessionSwitchEventArgs e)
    {
        if (e.Reason is SessionSwitchReason.SessionLock or SessionSwitchReason.ConsoleDisconnect or SessionSwitchReason.RemoteDisconnect)
            SessionLocked?.Invoke();
    }

    public void Dispose() => SystemEvents.SessionSwitch -= OnSwitch;
}

/// <summary>Per-user autostart through HKCU\...\Run (no admin rights).</summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsAutoStart : IAutoStart
{
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run", Name = "VMVault";
    public bool IsSupported => true;

    public void Apply(bool enabled)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey);
        if (enabled) key.SetValue(Name, $"\"{Environment.ProcessPath}\" --minimized");
        else key.DeleteValue(Name, throwOnMissingValue: false);
    }
}

/// <summary>OpenSSH (in Windows Terminal when present), mstsc, default browser and Explorer.</summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsConnectionLauncher : IConnectionLauncher
{
    public bool CanSsh => true;
    public bool CanRdp => true;

    public static string? FindOnPath(string exe)
    {
        var dirs = (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries)
            .Append(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "OpenSSH"))
            .Append(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "WindowsApps"));
        // Relative PATH entries (".", "bin") would resolve against the working directory: ignored.
        return dirs.Select(d => d.Trim().Trim('"')).Where(Path.IsPathFullyQualified)
                   .Select(d => { try { return Path.Combine(d, exe); } catch (ArgumentException) { return null; } })
                   .FirstOrDefault(p => p != null && File.Exists(p));
    }

    public string Describe() =>
        $"OpenSSH: {(FindOnPath("ssh.exe") is null ? "no encontrado" : "disponible")} · Windows Terminal: {(FindOnPath("wt.exe") is null ? "no encontrado" : "disponible")} · mstsc: {(FindOnPath("mstsc.exe") is null ? "no encontrado" : "disponible")}";

    public void Ssh(string host, int port, string? user)
    {
        var target = ConnectionGuards.SshTarget(host, user);
        var ssh = FindOnPath("ssh.exe") ?? throw new InvalidOperationException("No se encuentra el cliente OpenSSH (ssh.exe).");
        var wt = FindOnPath("wt.exe");
        var psi = wt is not null ? new ProcessStartInfo(wt) : new ProcessStartInfo(ssh);
        if (wt is not null) { psi.ArgumentList.Add("new-tab"); psi.ArgumentList.Add("--title"); psi.ArgumentList.Add(target); psi.ArgumentList.Add(ssh); }
        psi.ArgumentList.Add("-p"); psi.ArgumentList.Add(port.ToString());
        psi.ArgumentList.Add("--"); psi.ArgumentList.Add(target);
        psi.UseShellExecute = false;
        Process.Start(psi)?.Dispose();
    }

    public void Rdp(string host, int port)
    {
        ConnectionGuards.ValidateHost(host);
        var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "mstsc.exe")) { UseShellExecute = false };
        psi.ArgumentList.Add($"/v:{host}:{port}");
        Process.Start(psi)?.Dispose();
    }

    public void Web(string url) => Process.Start(new ProcessStartInfo(ConnectionGuards.WebUri(url).AbsoluteUri) { UseShellExecute = true })?.Dispose();

    public void OpenFolder(string path) =>
        Process.Start(new ProcessStartInfo("explorer.exe") { ArgumentList = { ConnectionGuards.FolderOf(path) }, UseShellExecute = false })?.Dispose();
}

[SupportedOSPlatform("windows")]
public static partial class WindowsShell
{
    // Internal identity, never shown. Changing it would break icons already pinned to the taskbar (keep in sync with VMVault.iss).
    public const string AppUserModelId = "Ares.VMVault";
    [LibraryImport("shell32.dll", StringMarshalling = StringMarshalling.Utf16)] private static partial int SetCurrentProcessExplicitAppUserModelID(string appId);
    public static void SetAppUserModelId() => SetCurrentProcessExplicitAppUserModelID(AppUserModelId);
}
