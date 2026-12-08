using System.Diagnostics;
using System.Text;
using VMVault.Core.Abstractions;

namespace VMVault.Hypervisors;

/// <summary>
/// Runs tools with UseShellExecute=false and ArgumentList, so arguments are never parsed by a shell
/// (no command injection through VM names or paths). Never pass secrets as arguments.
/// </summary>
public sealed class ProcessRunner : IProcessRunner
{
    public async Task<ProcessResult> RunAsync(string fileName, IReadOnlyList<string> args, TimeSpan timeout, CancellationToken ct = default)
    {
        var psi = Create(fileName, args);
        psi.RedirectStandardOutput = psi.RedirectStandardError = true;
        psi.StandardOutputEncoding = psi.StandardErrorEncoding = Encoding.UTF8;
        psi.CreateNoWindow = true;

        using var p = new Process { StartInfo = psi };
        try { p.Start(); }
        catch (System.ComponentModel.Win32Exception ex) { throw new HypervisorException($"No se pudo ejecutar {Path.GetFileName(fileName)}: {ex.Message}"); }

        var stdout = p.StandardOutput.ReadToEndAsync(ct);
        var stderr = p.StandardError.ReadToEndAsync(ct);
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(timeout);
        try { await p.WaitForExitAsync(cts.Token); }
        catch (OperationCanceledException)
        {
            try { p.Kill(entireProcessTree: true); } catch (InvalidOperationException) { }
            ct.ThrowIfCancellationRequested();
            return new ProcessResult(-1, "", "", TimedOut: true);
        }
        return new ProcessResult(p.ExitCode, await stdout, await stderr, false);
    }

    public void Launch(string fileName, IReadOnlyList<string> args)
    {
        try { Process.Start(Create(fileName, args))?.Dispose(); }
        catch (System.ComponentModel.Win32Exception ex) { throw new HypervisorException($"No se pudo abrir {Path.GetFileName(fileName)}: {ex.Message}"); }
    }

    static ProcessStartInfo Create(string fileName, IReadOnlyList<string> args)
    {
        var psi = new ProcessStartInfo(fileName) { UseShellExecute = false };
        foreach (var a in args) psi.ArgumentList.Add(a);
        return psi;
    }
}

public sealed class HypervisorOptions
{
    public string? VBoxManagePath { get; set; }
    public string? VmrunPath { get; set; }
    public List<string> VmwareSearchFolders { get; set; } = new();
}

internal static class ToolLocator
{
    public static string? FirstExisting(params string?[] candidates)
        => candidates.FirstOrDefault(c => !string.IsNullOrWhiteSpace(c) && File.Exists(c));

    public static string? RegistryValue(string subKey, string name)
    {
        if (!OperatingSystem.IsWindows()) return null;
        foreach (var view in new[] { Microsoft.Win32.RegistryView.Registry64, Microsoft.Win32.RegistryView.Registry32 })
        {
            using var hklm = Microsoft.Win32.RegistryKey.OpenBaseKey(Microsoft.Win32.RegistryHive.LocalMachine, view);
            using var k = hklm.OpenSubKey(subKey);
            if (k?.GetValue(name) is string s && s.Length > 0) return s;
        }
        return null;
    }
}
