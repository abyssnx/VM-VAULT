using VMVault.Core.Abstractions;
using VMVault.Core.Model;

namespace VMVault.Hypervisors;

/// <summary>
/// WSL distributions through wsl.exe. The distribution name is the external id; it is passed as a separate
/// argument (never through a shell). Docker Desktop's internal distributions are skipped.
/// </summary>
public sealed class WslProvider(IProcessRunner runner) : IHypervisorProvider
{
    static readonly TimeSpan Quick = TimeSpan.FromSeconds(20);
    static string Wsl => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "wsl.exe");

    public HypervisorKind Kind => HypervisorKind.Wsl;
    public string DisplayName => "WSL";
    public IReadOnlySet<MachineAction> SupportedActions { get; } = new HashSet<MachineAction>
        { MachineAction.Start, MachineAction.ShutdownAcpi, MachineAction.OpenConsole };

    public async Task<HypervisorStatus> DetectAsync(CancellationToken ct = default)
    {
        if (!File.Exists(Wsl)) return new(false, null, null, "WSL no está instalado.");
        var r = await runner.RunAsync(Wsl, ["--version"], Quick, ct);
        if (r.ExitCode != 0 || r.TimedOut) return new(false, null, Wsl, "WSL no está habilitado (wsl --install).");
        var first = Clean(r.StdOut).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault();
        var version = first?.Split(':', 2) is [_, var v] ? v.Trim() : first;
        return new(true, version, Wsl, null);
    }

    public async Task<IReadOnlyList<DiscoveredMachine>> ListMachinesAsync(CancellationToken ct = default)
    {
        var r = await runner.RunAsync(Wsl, ["--list", "--verbose"], Quick, ct);
        if (r.TimedOut) throw new HypervisorException("WSL no respondió a tiempo.");
        if (r.ExitCode != 0) return []; // no distributions installed
        var list = ParseList(Clean(r.StdOut));
        foreach (var d in list.Where(d => d.State == MachineState.Running)) await AddIps(d, ct);
        return list;
    }

    public async Task<DiscoveredMachine?> RefreshAsync(Machine machine, CancellationToken ct = default)
    {
        var all = await ListMachinesAsync(ct);
        return all.FirstOrDefault(d => d.ExternalId == machine.ExternalId);
    }

    public async Task ExecuteAsync(Machine machine, MachineAction action, CancellationToken ct = default)
    {
        var name = machine.ExternalId;
        if (string.IsNullOrEmpty(name) || name.StartsWith('-')) throw new HypervisorException("La distribución no tiene un nombre válido.");
        switch (action)
        {
            case MachineAction.Start or MachineAction.OpenConsole:
                runner.Launch(Wsl, ["--distribution", name, "--cd", "~"]); // own console window
                break;
            case MachineAction.ShutdownAcpi:
                var r = await runner.RunAsync(Wsl, ["--terminate", name], Quick, ct);
                if (r.ExitCode != 0) throw new HypervisorException(Clean(r.StdOut + r.StdErr).Trim() is { Length: > 0 } m ? m : "No se pudo detener la distribución.");
                break;
            default:
                throw new HypervisorException("WSL no permite esta acción.");
        }
    }

    async Task AddIps(DiscoveredMachine d, CancellationToken ct)
    {
        // Reads the guest's own IPv4 list (no secrets). Only for running distributions: it would start a stopped one.
        var r = await runner.RunAsync(Wsl, ["--distribution", d.ExternalId, "--exec", "hostname", "-I"], Quick, ct);
        if (r.ExitCode == 0) d.Info.IpAddresses = ParseIps(r.StdOut);
    }

    // ---------------- parsers (pure, unit-tested) ----------------

    /// <summary>wsl.exe writes UTF-16LE; read as UTF-8 that leaves NULs between ASCII characters.</summary>
    public static string Clean(string s) => s.Replace("\0", "").Replace("\r", "").TrimStart('﻿');

    public static IReadOnlyList<DiscoveredMachine> ParseList(string output)
    {
        var result = new List<DiscoveredMachine>();
        foreach (var raw in output.Split('\n').Skip(1))
        {
            var parts = raw.TrimStart('*', ' ').Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 3) continue;
            var name = string.Join(' ', parts[..^2]);
            if (name.StartsWith("docker-desktop", StringComparison.OrdinalIgnoreCase)) continue; // Docker Desktop internals
            result.Add(new DiscoveredMachine
            {
                Hypervisor = HypervisorKind.Wsl,
                ExternalId = name,
                State = parts[^2] switch { "Running" => MachineState.Running, "Stopped" => MachineState.Off, _ => MachineState.Unknown },
                Info = new DetectedInfo { Name = name, OsType = $"WSL {parts[^1]}" },
            });
        }
        return result;
    }

    public static List<string> ParseIps(string s) =>
        s.Split([' ', '\n', '\r', '\t'], StringSplitOptions.RemoveEmptyEntries).Where(ip => System.Net.IPAddress.TryParse(ip, out var a) && a.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork).ToList();
}
