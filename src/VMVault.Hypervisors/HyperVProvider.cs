using System.Text.Json;
using VMVault.Core.Abstractions;
using VMVault.Core.Model;

namespace VMVault.Hypervisors;

/// <summary>
/// Microsoft Hyper-V through the official Hyper-V PowerShell module (Get-VM, Start-VM, Stop-VM, Save-VM)
/// and vmconnect.exe for the console. Scripts are constant; the only interpolated value is a VM id that has
/// been parsed as a GUID, so nothing user-controlled reaches the PowerShell parser.
/// Requires membership in the local «Hyper-V Administrators» group (or an elevated process).
/// </summary>
public sealed class HyperVProvider(IProcessRunner runner) : IHypervisorProvider
{
    static readonly TimeSpan Quick = TimeSpan.FromSeconds(30), Slow = TimeSpan.FromSeconds(120);
    static string System32 => Environment.GetFolderPath(Environment.SpecialFolder.System);
    static string PowerShell => Path.Combine(System32, "WindowsPowerShell", "v1.0", "powershell.exe");

    public HypervisorKind Kind => HypervisorKind.HyperV;
    public string DisplayName => "Hyper-V";
    public IReadOnlySet<MachineAction> SupportedActions { get; } = new HashSet<MachineAction>
        { MachineAction.Start, MachineAction.ShutdownAcpi, MachineAction.Suspend, MachineAction.OpenConsole };

    const string Prelude = "$ErrorActionPreference='Stop';$ProgressPreference='SilentlyContinue';[Console]::OutputEncoding=[Text.Encoding]::UTF8;";

    // One JSON object per VM. Snapshots/IPs are cheap enough to read in the same call.
    const string Project =
        "|ForEach-Object{[pscustomobject]@{Id=$_.Id.Guid;Name=$_.Name;State=$_.State.ToString();Cpus=$_.ProcessorCount;" +
        "MemoryMb=[int]($_.MemoryStartup/1MB);Path=$_.Path;Generation=$_.Generation;" +
        "Adapters=@($_.NetworkAdapters|ForEach-Object{[pscustomobject]@{Name=$_.Name;Switch=$_.SwitchName;Mac=$_.MacAddress;Ips=@($_.IPAddresses)}});" +
        "Disks=@($_.HardDrives|ForEach-Object{[pscustomobject]@{Controller=\"$($_.ControllerType) $($_.ControllerNumber):$($_.ControllerLocation)\";Path=$_.Path}});" +
        "Snapshots=@(Get-VMSnapshot -VM $_|ForEach-Object Name)}}";

    public async Task<HypervisorStatus> DetectAsync(CancellationToken ct = default)
    {
        var vmms = Path.Combine(System32, "vmms.exe");
        if (!File.Exists(vmms)) return new(false, null, null, "Hyper-V no está habilitado en este equipo.");
        var version = System.Diagnostics.FileVersionInfo.GetVersionInfo(vmms).ProductVersion;
        var r = await RunScript("Get-VM|Select-Object -First 1|Out-Null;'ok'", Quick, ct);
        if (r.ExitCode == 0) return new(true, version, PowerShell, null);
        return new(false, version, PowerShell, IsPermissionError(r.StdErr)
            ? "Sin permiso: añade tu usuario al grupo local «Administradores de Hyper-V» y vuelve a iniciar sesión."
            : "El módulo de PowerShell de Hyper-V no responde.");
    }

    public async Task<IReadOnlyList<DiscoveredMachine>> ListMachinesAsync(CancellationToken ct = default)
        => ParseVms(await Run("ConvertTo-Json -Depth 4 -Compress -InputObject @(Get-VM" + Project + ")", Slow, ct));

    public async Task<DiscoveredMachine?> RefreshAsync(Machine machine, CancellationToken ct = default)
    {
        if (!Guid.TryParse(machine.ExternalId, out var id)) return null;
        var r = await RunScript($"ConvertTo-Json -Depth 4 -Compress -InputObject @(Get-VM -Id '{id:D}'" + Project + ")", Quick, ct);
        if (r.TimedOut) throw new HypervisorException("Hyper-V no respondió a tiempo.");
        return r.ExitCode == 0 ? ParseVms(r.StdOut).FirstOrDefault() : null;
    }

    public async Task ExecuteAsync(Machine machine, MachineAction action, CancellationToken ct = default)
    {
        if (!Guid.TryParse(machine.ExternalId, out var id)) throw new HypervisorException("La máquina no tiene identificador de Hyper-V.");
        if (action == MachineAction.OpenConsole)
        {
            runner.Launch(Path.Combine(System32, "vmconnect.exe"), ["localhost", "-G", id.ToString("D")]);
            return;
        }
        var cmd = action switch
        {
            MachineAction.Start => "Start-VM",
            MachineAction.ShutdownAcpi => "Stop-VM", // guest shutdown through integration services; no -Force/-TurnOff
            MachineAction.Suspend => "Save-VM",
            _ => throw new HypervisorException("Acción no soportada por Hyper-V."),
        };
        await Run($"Get-VM -Id '{id:D}'|{cmd} -Confirm:$false", Slow, ct);
    }

    Task<ProcessResult> RunScript(string script, TimeSpan timeout, CancellationToken ct)
        => runner.RunAsync(PowerShell, ["-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-Command", Prelude + script], timeout, ct);

    async Task<string> Run(string script, TimeSpan timeout, CancellationToken ct)
    {
        var r = await RunScript(script, timeout, ct);
        if (r.TimedOut) throw new HypervisorException("Hyper-V no respondió a tiempo.");
        if (r.ExitCode != 0)
            throw new HypervisorException(IsPermissionError(r.StdErr)
                ? "Sin permiso para gestionar Hyper-V: añade tu usuario al grupo «Administradores de Hyper-V»."
                : FirstLine(r.StdErr) ?? $"PowerShell terminó con código {r.ExitCode}.");
        return r.StdOut;
    }

    static bool IsPermissionError(string stderr) =>
        stderr.Contains("permiso", StringComparison.OrdinalIgnoreCase) || stderr.Contains("permission", StringComparison.OrdinalIgnoreCase)
        || stderr.Contains("authorization", StringComparison.OrdinalIgnoreCase) || stderr.Contains("autorización", StringComparison.OrdinalIgnoreCase);

    static string? FirstLine(string s) => s.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault();

    // ---------------- parser (pure, unit-tested) ----------------

    public static MachineState MapState(string? s) => s switch
    {
        "Running" or "Starting" or "Stopping" or "Saving" or "Resuming" or "Reset" => MachineState.Running,
        "Off" => MachineState.Off,
        "Saved" => MachineState.Suspended,
        "Paused" or "Pausing" => MachineState.Paused,
        _ => MachineState.Unknown,
    };

    public static IReadOnlyList<DiscoveredMachine> ParseVms(string json)
    {
        var result = new List<DiscoveredMachine>();
        if (string.IsNullOrWhiteSpace(json)) return result;
        using var doc = JsonDocument.Parse(json);
        var items = doc.RootElement.ValueKind == JsonValueKind.Array ? doc.RootElement.EnumerateArray().ToList() : [doc.RootElement];
        foreach (var vm in items)
        {
            var id = Str(vm, "Id");
            if (id is null) continue;
            var info = new DetectedInfo
            {
                Name = Str(vm, "Name") ?? id,
                OsType = vm.TryGetProperty("Generation", out var g) && g.ValueKind == JsonValueKind.Number ? $"Hyper-V generación {g.GetInt32()}" : null,
                Cpus = Int(vm, "Cpus"),
                MemoryMb = Int(vm, "MemoryMb"),
            };
            int i = 0;
            foreach (var a in Arr(vm, "Adapters"))
            {
                var mac = Str(a, "Mac");
                if (mac is { Length: 12 }) mac = string.Join(':', Enumerable.Range(0, 6).Select(k => mac.Substring(k * 2, 2)));
                info.Adapters.Add(new NetworkAdapterInfo(++i, "Conmutador virtual", mac, Str(a, "Switch")));
                foreach (var ip in Arr(a, "Ips"))
                    if (ip.GetString() is { } s && !s.Contains(':')) info.IpAddresses.Add(s); // IPv4 only, like the other providers
            }
            foreach (var d in Arr(vm, "Disks"))
                if (Str(d, "Path") is { } p) info.Disks.Add(new DiskInfo(Str(d, "Controller") ?? "", p, null));
            foreach (var s in Arr(vm, "Snapshots"))
                if (s.GetString() is { } n) info.Snapshots.Add(n);
            result.Add(new DiscoveredMachine
            {
                Hypervisor = HypervisorKind.HyperV,
                ExternalId = id,
                ConfigPath = Str(vm, "Path"),
                State = MapState(Str(vm, "State")),
                Info = info,
            });
        }
        return result;
    }

    static string? Str(JsonElement e, string n) => e.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
    static int? Int(JsonElement e, string n) => e.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetInt32() : null;
    static IEnumerable<JsonElement> Arr(JsonElement e, string n) =>
        e.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.Array ? v.EnumerateArray() : [];
}
