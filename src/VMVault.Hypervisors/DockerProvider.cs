using System.Text.Json;
using System.Text.RegularExpressions;
using VMVault.Core.Abstractions;
using VMVault.Core.Model;

namespace VMVault.Hypervisors;

/// <summary>Docker containers through the docker CLI (Docker Desktop or any engine the CLI points to).</summary>
public sealed partial class DockerProvider(IProcessRunner runner) : IHypervisorProvider
{
    static readonly TimeSpan Quick = TimeSpan.FromSeconds(20), Slow = TimeSpan.FromSeconds(90);

    public HypervisorKind Kind => HypervisorKind.Docker;
    public string DisplayName => "Docker";
    public IReadOnlySet<MachineAction> SupportedActions { get; } = new HashSet<MachineAction>
        { MachineAction.Start, MachineAction.ShutdownAcpi, MachineAction.Suspend, MachineAction.OpenConsole };

    public static string? ToolPath =>
        (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(d => Path.Combine(d, "docker.exe")).FirstOrDefault(File.Exists)
        ?? ToolLocator.FirstExisting(@"C:\Program Files\Docker\Docker\resources\bin\docker.exe");

    public async Task<HypervisorStatus> DetectAsync(CancellationToken ct = default)
    {
        var tool = ToolPath;
        if (tool is null) return new(false, null, null, "Docker no está instalado.");
        var r = await runner.RunAsync(tool, ["version", "--format", "{{.Server.Version}}"], Quick, ct);
        return r.ExitCode == 0 && !r.TimedOut
            ? new(true, r.StdOut.Trim(), tool, null)
            : new(false, null, tool, "Docker está instalado pero el motor no está en ejecución.");
    }

    public async Task<IReadOnlyList<DiscoveredMachine>> ListMachinesAsync(CancellationToken ct = default)
    {
        var tool = ToolPath ?? throw new HypervisorException("Docker no está instalado.");
        var ids = (await Run(tool, ["ps", "--all", "--quiet", "--no-trunc"], Quick, ct))
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Where(IsId).ToList();
        if (ids.Count == 0) return [];
        return ParseInspect(await Run(tool, ["inspect", .. ids], Slow, ct));
    }

    public async Task<DiscoveredMachine?> RefreshAsync(Machine machine, CancellationToken ct = default)
    {
        var tool = ToolPath ?? throw new HypervisorException("Docker no está instalado.");
        if (!IsId(machine.ExternalId)) return null;
        var r = await runner.RunAsync(tool, ["inspect", machine.ExternalId!], Quick, ct);
        return r.ExitCode == 0 ? ParseInspect(r.StdOut).FirstOrDefault() : null;
    }

    public async Task ExecuteAsync(Machine machine, MachineAction action, CancellationToken ct = default)
    {
        var tool = ToolPath ?? throw new HypervisorException("Docker no está instalado.");
        var id = IsId(machine.ExternalId) ? machine.ExternalId! : throw new HypervisorException("El contenedor no tiene un identificador válido.");
        switch (action)
        {
            case MachineAction.OpenConsole:
                if (machine.State != MachineState.Running) throw new HypervisorException("El contenedor no está en ejecución.");
                runner.Launch(tool, ["exec", "--interactive", "--tty", id, "sh"]); // own console window
                break;
            case MachineAction.Start:
                await Run(tool, [machine.State == MachineState.Paused ? "unpause" : "start", id], Slow, ct);
                break;
            case MachineAction.ShutdownAcpi:
                await Run(tool, ["stop", id], Slow, ct); // SIGTERM, then SIGKILL after Docker's grace period
                break;
            case MachineAction.Suspend:
                await Run(tool, ["pause", id], Slow, ct);
                break;
            default:
                throw new HypervisorException("Docker no permite esta acción.");
        }
    }

    async Task<string> Run(string tool, string[] args, TimeSpan timeout, CancellationToken ct)
    {
        var r = await runner.RunAsync(tool, args, timeout, ct);
        if (r.TimedOut) throw new HypervisorException("Docker no respondió a tiempo.");
        if (r.ExitCode != 0)
            throw new HypervisorException(r.StdErr.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault() ?? $"docker terminó con código {r.ExitCode}.");
        return r.StdOut;
    }

    [GeneratedRegex("^[0-9a-f]{12,64}$")]
    private static partial Regex IdRegex();
    static bool IsId(string? s) => s is not null && IdRegex().IsMatch(s);

    // ---------------- parser (pure, unit-tested) ----------------

    public static IReadOnlyList<DiscoveredMachine> ParseInspect(string json)
    {
        var result = new List<DiscoveredMachine>();
        using var doc = JsonDocument.Parse(json);
        foreach (var c in doc.RootElement.EnumerateArray())
        {
            var id = c.GetProperty("Id").GetString()!;
            var name = c.TryGetProperty("Name", out var n) ? n.GetString()?.TrimStart('/') : null;
            var status = c.TryGetProperty("State", out var st) && st.TryGetProperty("Status", out var s) ? s.GetString() : null;
            var image = c.TryGetProperty("Config", out var cfg) && cfg.TryGetProperty("Image", out var im) ? im.GetString() : null;
            var info = new DetectedInfo { Name = string.IsNullOrEmpty(name) ? id[..12] : name, OsType = image };
            if (c.TryGetProperty("NetworkSettings", out var ns) && ns.TryGetProperty("Networks", out var nets) && nets.ValueKind == JsonValueKind.Object)
            {
                int i = 0;
                foreach (var net in nets.EnumerateObject())
                {
                    var mac = net.Value.TryGetProperty("MacAddress", out var m) ? m.GetString() : null;
                    info.Adapters.Add(new NetworkAdapterInfo(++i, net.Name, string.IsNullOrEmpty(mac) ? null : mac.ToUpperInvariant(), net.Name));
                    if (net.Value.TryGetProperty("IPAddress", out var ip) && ip.GetString() is { Length: > 0 } a) info.IpAddresses.Add(a);
                }
            }
            result.Add(new DiscoveredMachine
            {
                Hypervisor = HypervisorKind.Docker,
                ExternalId = id,
                State = status switch
                {
                    "running" or "restarting" => MachineState.Running,
                    "paused" => MachineState.Paused,
                    "exited" or "created" or "dead" => MachineState.Off,
                    _ => MachineState.Unknown,
                },
                Info = info,
            });
        }
        return result;
    }
}
