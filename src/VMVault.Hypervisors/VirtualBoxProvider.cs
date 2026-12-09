using System.Text.RegularExpressions;
using VMVault.Core.Abstractions;
using VMVault.Core.Model;

namespace VMVault.Hypervisors;

/// <summary>Oracle VirtualBox through VBoxManage (official CLI).</summary>
public sealed partial class VirtualBoxProvider(IProcessRunner runner, Func<HypervisorOptions> options) : IHypervisorProvider, ISnapshotSupport
{
    static readonly TimeSpan Quick = TimeSpan.FromSeconds(20), Slow = TimeSpan.FromSeconds(60);

    public HypervisorKind Kind => HypervisorKind.VirtualBox;
    public string DisplayName => "VirtualBox";
    public IReadOnlySet<MachineAction> SupportedActions { get; } = new HashSet<MachineAction>
        { MachineAction.Start, MachineAction.StartHeadless, MachineAction.ShutdownAcpi, MachineAction.Suspend, MachineAction.OpenConsole };

    public string? ToolPath
    {
        get
        {
            var dir1 = Environment.GetEnvironmentVariable("VBOX_MSI_INSTALL_PATH");
            var dir2 = Environment.GetEnvironmentVariable("VBOX_INSTALL_PATH");
            var reg = ToolLocator.RegistryValue(@"SOFTWARE\Oracle\VirtualBox", "InstallDir");
            return ToolLocator.FirstExisting(options().VBoxManagePath,
                dir1 is null ? null : Path.Combine(dir1, "VBoxManage.exe"),
                dir2 is null ? null : Path.Combine(dir2, "VBoxManage.exe"),
                reg is null ? null : Path.Combine(reg, "VBoxManage.exe"),
                @"C:\Program Files\Oracle\VirtualBox\VBoxManage.exe");
        }
    }

    public async Task<HypervisorStatus> DetectAsync(CancellationToken ct = default)
    {
        var tool = ToolPath;
        if (tool is null) return new(false, null, null, "VBoxManage no encontrado.");
        var r = await runner.RunAsync(tool, ["--version"], Quick, ct);
        return r.ExitCode == 0 ? new(true, r.StdOut.Trim(), tool, null) : new(false, null, tool, "VBoxManage no responde.");
    }

    public async Task<IReadOnlyList<DiscoveredMachine>> ListMachinesAsync(CancellationToken ct = default)
    {
        var tool = ToolPath ?? throw new HypervisorException("VirtualBox no está instalado.");
        var list = await Run(tool, ["list", "vms"], Quick, ct);
        var result = new List<DiscoveredMachine>();
        foreach (var (_, uuid) in ParseVmList(list))
        {
            var info = await runner.RunAsync(tool, ["showvminfo", uuid, "--machinereadable"], Quick, ct);
            if (info.ExitCode != 0) continue; // inaccessible VM: keep stored record, it will be marked missing only if not listed
            result.Add(ParseShowVmInfo(info.StdOut, uuid));
        }
        return result;
    }

    public async Task<DiscoveredMachine?> RefreshAsync(Machine machine, CancellationToken ct = default)
    {
        var tool = ToolPath ?? throw new HypervisorException("VirtualBox no está instalado.");
        if (machine.ExternalId is null) return null;
        var info = await runner.RunAsync(tool, ["showvminfo", machine.ExternalId, "--machinereadable"], Quick, ct);
        if (info.ExitCode != 0) return null;
        var d = ParseShowVmInfo(info.StdOut, machine.ExternalId);
        if (d.State == MachineState.Running)
        {
            var props = await runner.RunAsync(tool, ["guestproperty", "enumerate", machine.ExternalId, "--patterns", "/VirtualBox/GuestInfo/Net/*/V4/IP"], Quick, ct);
            if (props.ExitCode == 0) d.Info.IpAddresses = ParseGuestIps(props.StdOut);
        }
        return d;
    }

    public async Task ExecuteAsync(Machine machine, MachineAction action, CancellationToken ct = default)
    {
        var tool = ToolPath ?? throw new HypervisorException("VirtualBox no está instalado.");
        var id = machine.ExternalId ?? throw new HypervisorException("La máquina no tiene identificador de VirtualBox.");
        string[] args = action switch
        {
            MachineAction.Start => ["startvm", id, "--type", "gui"],
            MachineAction.StartHeadless => ["startvm", id, "--type", "headless"],
            MachineAction.ShutdownAcpi => ["controlvm", id, "acpipowerbutton"],
            MachineAction.Suspend => ["controlvm", id, "savestate"],
            MachineAction.OpenConsole => machine.State is MachineState.Running or MachineState.Paused
                ? [] // already running: show the VirtualBox manager
                : ["startvm", id, "--type", "gui"],
            _ => throw new HypervisorException("Acción no soportada."),
        };
        if (args.Length == 0)
        {
            var gui = Path.Combine(Path.GetDirectoryName(tool)!, "VirtualBox.exe");
            runner.Launch(gui, []);
            return;
        }
        await Run(tool, args, Slow, ct);
    }

    public async Task TakeSnapshotAsync(Machine machine, string name, CancellationToken ct = default)
    {
        var tool = ToolPath ?? throw new HypervisorException("VirtualBox no está instalado.");
        var id = machine.ExternalId ?? throw new HypervisorException("La máquina no tiene identificador de VirtualBox.");
        await Run(tool, ["snapshot", id, "take", ISnapshotSupport.ValidName(name)], Slow, ct);
    }

    public async Task RestoreSnapshotAsync(Machine machine, string name, CancellationToken ct = default)
    {
        var tool = ToolPath ?? throw new HypervisorException("VirtualBox no está instalado.");
        var id = machine.ExternalId ?? throw new HypervisorException("La máquina no tiene identificador de VirtualBox.");
        await Run(tool, ["snapshot", id, "restore", ISnapshotSupport.ValidName(name)], Slow, ct);
    }

    async Task<string> Run(string tool, string[] args, TimeSpan timeout, CancellationToken ct)
    {
        var r = await runner.RunAsync(tool, args, timeout, ct);
        if (r.TimedOut) throw new HypervisorException("VBoxManage no respondió a tiempo.");
        if (r.ExitCode != 0) throw new HypervisorException(FirstLine(r.StdErr) ?? $"VBoxManage terminó con código {r.ExitCode}.");
        return r.StdOut;
    }

    static string? FirstLine(string s) => s.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault();

    // ---------------- parsers (pure, unit-tested) ----------------

    [GeneratedRegex("^\"(?<name>.*)\" \\{(?<uuid>[0-9a-fA-F-]{36})\\}\\s*$", RegexOptions.Multiline)]
    private static partial Regex VmLine();

    public static IEnumerable<(string Name, string Uuid)> ParseVmList(string output)
        => VmLine().Matches(output).Select(m => (m.Groups["name"].Value, m.Groups["uuid"].Value));

    /// <summary>Parses `showvminfo --machinereadable` (key="value" lines, values with \\ and \" escapes).</summary>
    public static Dictionary<string, string> ParseMachineReadable(string output)
    {
        var d = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var raw in output.Split('\n'))
        {
            var line = raw.TrimEnd('\r');
            int eq = FindSeparator(line);
            if (eq <= 0) continue;
            d[Unquote(line[..eq])] = Unquote(line[(eq + 1)..]);
        }
        return d;
    }

    static int FindSeparator(string line)
    {
        if (!line.StartsWith('"')) return line.IndexOf('=');
        for (int i = 1; i < line.Length; i++)
        {
            if (line[i] == '\\') { i++; continue; }
            if (line[i] == '"') return i + 1 < line.Length && line[i + 1] == '=' ? i + 1 : -1;
        }
        return -1;
    }

    static string Unquote(string s)
    {
        if (s.Length < 2 || s[0] != '"' || s[^1] != '"') return s;
        return s[1..^1].Replace("\\\"", "\"").Replace("\\\\", "\\");
    }

    public static DiscoveredMachine ParseShowVmInfo(string output, string uuid)
    {
        var kv = ParseMachineReadable(output);
        string? Get(string k) => kv.TryGetValue(k, out var v) ? v : null;
        int? Int(string k) => int.TryParse(Get(k), out var v) ? v : null;

        var info = new DetectedInfo
        {
            Name = Get("name") ?? "",
            OsType = Get("ostype"),
            Cpus = Int("cpus"),
            MemoryMb = Int("memory"),
        };

        foreach (var (k, v) in kv)
        {
            // storage attachments look like "SATA-0-0"="C:\...\disk.vdi"
            if (StorageKey().IsMatch(k) && v is not ("none" or "emptydrive") && !k.Contains("ImageUUID") && LooksLikeImage(v))
            {
                long? size = null;
                try { if (File.Exists(v)) size = new FileInfo(v).Length; } catch (IOException) { } catch (UnauthorizedAccessException) { }
                info.Disks.Add(new DiskInfo(k, v, size));
            }
        }

        for (int i = 1; i <= 8; i++)
        {
            var mode = Get($"nic{i}");
            if (mode is null or "none") continue;
            var net = Get($"bridgeadapter{i}") ?? Get($"hostonlyadapter{i}") ?? Get($"intnet{i}") ?? Get($"nat-network{i}") ?? Get($"natnet{i}");
            info.Adapters.Add(new NetworkAdapterInfo(i, mode, FormatMac(Get($"macaddress{i}")), net));
        }

        info.Snapshots = kv.Where(p => p.Key == "SnapshotName" || p.Key.StartsWith("SnapshotName-", StringComparison.Ordinal)).Select(p => p.Value).ToList();
        info.CurrentSnapshot = Get("CurrentSnapshotName");

        return new DiscoveredMachine
        {
            Hypervisor = HypervisorKind.VirtualBox,
            ExternalId = Get("UUID") ?? uuid,
            ConfigPath = Get("CfgFile"),
            State = MapState(Get("VMState")),
            Info = info,
        };
    }

    [GeneratedRegex(@"^[A-Za-z0-9 ]+-\d+-\d+$")]
    private static partial Regex StorageKey();

    static bool LooksLikeImage(string v) => v.Contains('\\') || v.Contains('/');

    public static MachineState MapState(string? s) => s switch
    {
        "running" or "starting" or "stopping" or "restoring" or "saving" => MachineState.Running,
        "paused" => MachineState.Paused,
        "saved" => MachineState.Suspended,
        "poweroff" or "aborted" or "aborted-saved" => MachineState.Off,
        "inaccessible" => MachineState.Missing,
        _ => MachineState.Unknown,
    };

    public static string? FormatMac(string? raw)
    {
        if (raw is null || raw.Length != 12) return raw;
        return string.Join(":", Enumerable.Range(0, 6).Select(i => raw.Substring(i * 2, 2))).ToUpperInvariant();
    }

    [GeneratedRegex(@"/V4/IP\D*?(?<ip>\b(?:\d{1,3}\.){3}\d{1,3}\b)")]
    private static partial Regex GuestIp();

    public static List<string> ParseGuestIps(string output)
        => GuestIp().Matches(output).Select(m => m.Groups["ip"].Value).Where(ip => ip != "0.0.0.0").Distinct().ToList();
}
