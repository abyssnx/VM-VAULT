using System.Globalization;
using System.Text.RegularExpressions;
using VMVault.Core.Abstractions;
using VMVault.Core.Model;

namespace VMVault.Hypervisors;

/// <summary>
/// VMware Workstation through vmrun (official CLI) plus read-only parsing of .vmx files.
/// VMs are found in Workstation's inventory (inventory.vmls), the running list and user-configured folders.
/// Encrypted VMs need a password for vmrun (-vp); not supported on purpose (no secrets on command lines).
/// </summary>
public sealed partial class VmwareProvider(IProcessRunner runner, Func<HypervisorOptions> options) : IHypervisorProvider, ISnapshotSupport
{
    static readonly TimeSpan Quick = TimeSpan.FromSeconds(20), Slow = TimeSpan.FromSeconds(120);
    const int MaxScanDepth = 4;

    public HypervisorKind Kind => HypervisorKind.VMware;
    public string DisplayName => "VMware Workstation";
    public IReadOnlySet<MachineAction> SupportedActions { get; } = new HashSet<MachineAction>
        { MachineAction.Start, MachineAction.StartHeadless, MachineAction.ShutdownAcpi, MachineAction.Suspend, MachineAction.OpenConsole };

    public string? ToolPath
    {
        get
        {
            var reg = ToolLocator.RegistryValue(@"SOFTWARE\VMware, Inc.\VMware Workstation", "InstallPath");
            return ToolLocator.FirstExisting(options().VmrunPath,
                reg is null ? null : Path.Combine(reg, "vmrun.exe"),
                @"C:\Program Files (x86)\VMware\VMware Workstation\vmrun.exe",
                @"C:\Program Files\VMware\VMware Workstation\vmrun.exe");
        }
    }

    public static string InventoryPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "VMware", "inventory.vmls");

    public async Task<HypervisorStatus> DetectAsync(CancellationToken ct = default)
    {
        var tool = ToolPath;
        if (tool is null) return new(false, null, null, "vmrun no encontrado.");
        string? version = null;
        var exe = Path.Combine(Path.GetDirectoryName(tool)!, "vmware.exe");
        try { if (File.Exists(exe)) version = System.Diagnostics.FileVersionInfo.GetVersionInfo(exe).ProductVersion; } catch (IOException) { }
        var r = await runner.RunAsync(tool, ["-T", "ws", "list"], Quick, ct);
        return r.ExitCode == 0 ? new(true, version, tool, null) : new(false, version, tool, "vmrun no responde.");
    }

    public async Task<IReadOnlyList<DiscoveredMachine>> ListMachinesAsync(CancellationToken ct = default)
    {
        var tool = ToolPath ?? throw new HypervisorException("VMware Workstation no está instalado.");
        var running = await RunningAsync(tool, ct);

        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (File.Exists(InventoryPath)) foreach (var p in ParseInventory(await File.ReadAllTextAsync(InventoryPath, ct))) paths.Add(Norm(p));
        foreach (var p in running) paths.Add(Norm(p));
        foreach (var folder in options().VmwareSearchFolders) foreach (var p in ScanFolder(folder, ct)) paths.Add(Norm(p));

        var result = new List<DiscoveredMachine>();
        foreach (var p in paths)
        {
            if (!File.Exists(p)) continue; // inventory may reference deleted/moved VMs
            try { result.Add(FromVmx(p, await File.ReadAllTextAsync(p, ct), running.Contains(p))); }
            catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
        return result;
    }

    public async Task<DiscoveredMachine?> RefreshAsync(Machine machine, CancellationToken ct = default)
    {
        var tool = ToolPath ?? throw new HypervisorException("VMware Workstation no está instalado.");
        var path = machine.ConfigPath;
        if (path is null || !File.Exists(path)) return null;
        var running = await RunningAsync(tool, ct);
        var d = FromVmx(path, await File.ReadAllTextAsync(path, ct), running.Contains(Norm(path)));

        var snaps = await runner.RunAsync(tool, ["-T", "ws", "listSnapshots", path], Quick, ct);
        if (snaps.ExitCode == 0) d.Info.Snapshots = ParseSnapshots(snaps.StdOut);

        if (d.State == MachineState.Running)
        {
            // requires VMware Tools in the guest; no -wait so it fails fast when unavailable
            var ip = await runner.RunAsync(tool, ["-T", "ws", "getGuestIPAddress", path], Quick, ct);
            var addr = ip.StdOut.Trim();
            if (ip.ExitCode == 0 && System.Net.IPAddress.TryParse(addr, out _)) d.Info.IpAddresses = [addr];
        }
        return d;
    }

    public async Task ExecuteAsync(Machine machine, MachineAction action, CancellationToken ct = default)
    {
        var tool = ToolPath ?? throw new HypervisorException("VMware Workstation no está instalado.");
        var path = machine.ConfigPath ?? throw new HypervisorException("La máquina no tiene ruta .vmx.");
        if (!File.Exists(path)) throw new HypervisorException("No se encuentra el archivo .vmx. ¿Se ha movido la máquina?");
        if (action == MachineAction.OpenConsole)
        {
            runner.Launch(Path.Combine(Path.GetDirectoryName(tool)!, "vmware.exe"), [path]);
            return;
        }
        string[] args = action switch
        {
            MachineAction.Start => ["-T", "ws", "start", path, "gui"],
            MachineAction.StartHeadless => ["-T", "ws", "start", path, "nogui"],
            MachineAction.ShutdownAcpi => ["-T", "ws", "stop", path, "soft"],
            MachineAction.Suspend => ["-T", "ws", "suspend", path, "soft"],
            _ => throw new HypervisorException("Acción no soportada."),
        };
        var r = await runner.RunAsync(tool, args, Slow, ct);
        if (r.TimedOut) throw new HypervisorException("vmrun no respondió a tiempo.");
        // vmrun prints errors on stdout ("Error: ...")
        if (r.ExitCode != 0) throw new HypervisorException((r.StdOut + r.StdErr).Trim() is { Length: > 0 } m ? m : $"vmrun terminó con código {r.ExitCode}.");
    }

    public Task TakeSnapshotAsync(Machine machine, string name, CancellationToken ct = default) =>
        Vmrun(machine, ["snapshot", ISnapshotSupport.ValidName(name)], ct);

    public Task RestoreSnapshotAsync(Machine machine, string name, CancellationToken ct = default) =>
        Vmrun(machine, ["revertToSnapshot", ISnapshotSupport.ValidName(name)], ct);

    /// <summary>vmrun -T ws &lt;command&gt; &lt;vmx&gt; &lt;args…&gt;</summary>
    async Task Vmrun(Machine machine, string[] commandAndArgs, CancellationToken ct)
    {
        var tool = ToolPath ?? throw new HypervisorException("VMware Workstation no está instalado.");
        var path = machine.ConfigPath ?? throw new HypervisorException("La máquina no tiene ruta .vmx.");
        if (!File.Exists(path)) throw new HypervisorException("No se encuentra el archivo .vmx. ¿Se ha movido la máquina?");
        var r = await runner.RunAsync(tool, ["-T", "ws", commandAndArgs[0], path, .. commandAndArgs[1..]], Slow, ct);
        if (r.TimedOut) throw new HypervisorException("vmrun no respondió a tiempo.");
        if (r.ExitCode != 0) throw new HypervisorException((r.StdOut + r.StdErr).Trim() is { Length: > 0 } m ? m : $"vmrun terminó con código {r.ExitCode}.");
    }

    async Task<HashSet<string>> RunningAsync(string tool, CancellationToken ct)
    {
        var r = await runner.RunAsync(tool, ["-T", "ws", "list"], Quick, ct);
        return r.ExitCode == 0 ? ParseRunningList(r.StdOut).Select(Norm).ToHashSet(StringComparer.OrdinalIgnoreCase) : new(StringComparer.OrdinalIgnoreCase);
    }

    static IEnumerable<string> ScanFolder(string root, CancellationToken ct)
    {
        if (!Directory.Exists(root)) yield break;
        var opts = new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = MaxScanDepth, IgnoreInaccessible = true, MatchCasing = MatchCasing.CaseInsensitive };
        foreach (var f in Directory.EnumerateFiles(root, "*.vmx", opts))
        {
            ct.ThrowIfCancellationRequested();
            yield return f;
        }
    }

    static string Norm(string p) { try { return Path.GetFullPath(p); } catch (ArgumentException) { return p; } }

    // ---------------- parsers (pure, unit-tested) ----------------

    /// <summary>Parses a .vmx/.vmls file: `key = "value"` lines; |XX sequences are hex escapes.</summary>
    public static Dictionary<string, string> ParseVmx(string text)
    {
        var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line[0] == '#') continue;
            int eq = line.IndexOf('=');
            if (eq <= 0) continue;
            var v = line[(eq + 1)..].Trim();
            if (v.Length >= 2 && v[0] == '"' && v[^1] == '"') v = v[1..^1];
            d[line[..eq].Trim()] = HexEscape().Replace(v, m => ((char)int.Parse(m.Groups[1].Value, NumberStyles.HexNumber)).ToString());
        }
        return d;
    }

    [GeneratedRegex(@"\|([0-9A-Fa-f]{2})")]
    private static partial Regex HexEscape();

    public static IEnumerable<string> ParseInventory(string text)
        => ParseVmx(text).Where(p => Regex.IsMatch(p.Key, @"^vmlist\d+\.config$", RegexOptions.IgnoreCase) && p.Value.EndsWith(".vmx", StringComparison.OrdinalIgnoreCase)).Select(p => p.Value);

    public static IEnumerable<string> ParseRunningList(string output)
        => output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Where(l => l.EndsWith(".vmx", StringComparison.OrdinalIgnoreCase));

    public static List<string> ParseSnapshots(string output)
        => output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Where(l => !l.StartsWith("Total snapshots", StringComparison.OrdinalIgnoreCase)).ToList();

    public static DiscoveredMachine FromVmx(string path, string text, bool running)
    {
        var kv = ParseVmx(text);
        string? Get(string k) => kv.TryGetValue(k, out var v) && v.Length > 0 ? v : null;
        int? Int(string k) => int.TryParse(Get(k), out var v) ? v : null;
        var dir = Path.GetDirectoryName(path)!;

        var info = new DetectedInfo
        {
            Name = Get("displayName") ?? Path.GetFileNameWithoutExtension(path),
            OsType = Get("guestOS"),
            Cpus = Int("numvcpus") ?? 1,
            MemoryMb = Int("memsize"),
        };

        foreach (var (k, v) in kv)
        {
            var m = DiskKey().Match(k);
            if (!m.Success || !v.EndsWith(".vmdk", StringComparison.OrdinalIgnoreCase)) continue;
            if (Get($"{m.Groups[1].Value}.present") is "FALSE" or "false") continue;
            var full = Path.IsPathRooted(v) ? v : Path.Combine(dir, v);
            info.Disks.Add(new DiskInfo(m.Groups[1].Value, full, DiskSize(full)));
        }

        for (int i = 0; i < 10; i++)
        {
            if (!string.Equals(Get($"ethernet{i}.present"), "TRUE", StringComparison.OrdinalIgnoreCase)) continue;
            var type = Get($"ethernet{i}.connectionType") ?? "bridged";
            var mac = Get($"ethernet{i}.address") ?? Get($"ethernet{i}.generatedAddress");
            var net = Get($"ethernet{i}.vnet") ?? Get($"ethernet{i}.pvnID");
            info.Adapters.Add(new NetworkAdapterInfo(i, type, mac?.ToUpperInvariant(), net));
        }

        var uuid = Get("uuid.bios")?.Replace(" ", "").Replace("-", "").ToLowerInvariant();
        var suspended = Get("checkpoint.vmState") is not null || Directory.EnumerateFiles(dir, "*.vmss").Any();
        return new DiscoveredMachine
        {
            Hypervisor = HypervisorKind.VMware,
            ExternalId = uuid ?? Norm(path).ToLowerInvariant(),
            ConfigPath = path,
            State = running ? MachineState.Running : suspended ? MachineState.Suspended : MachineState.Off,
            Info = info,
        };
    }

    [GeneratedRegex(@"^((?:scsi|sata|nvme|ide)\d+:\d+)\.fileName$", RegexOptions.IgnoreCase)]
    private static partial Regex DiskKey();

    /// <summary>Sum of the descriptor's extents on disk (split / monolithic vmdk).</summary>
    static long? DiskSize(string vmdk)
    {
        try
        {
            if (!File.Exists(vmdk)) return null;
            var dir = Path.GetDirectoryName(vmdk)!;
            var stem = Path.GetFileNameWithoutExtension(vmdk);
            return new FileInfo(vmdk).Length + Directory.EnumerateFiles(dir, stem + "-*.vmdk").Sum(f => new FileInfo(f).Length);
        }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }
}
