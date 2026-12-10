namespace VMVault.Core.Model;

/// <summary>Data obtained from the hypervisor. Overwritten on every inventory refresh.</summary>
public sealed class DetectedInfo
{
    public string Name { get; set; } = "";
    public string? OsType { get; set; }
    public int? Cpus { get; set; }
    public int? MemoryMb { get; set; }
    public List<DiskInfo> Disks { get; set; } = new();
    public List<NetworkAdapterInfo> Adapters { get; set; } = new();
    public List<string> IpAddresses { get; set; } = new();
    public List<string> Snapshots { get; set; } = new();
    public string? CurrentSnapshot { get; set; }
    public DateTime? RefreshedUtc { get; set; }
}

public sealed record DiskInfo(string Controller, string Path, long? SizeBytes);

public sealed record NetworkAdapterInfo(int Index, string Mode, string? Mac, string? Network);

public sealed class Machine
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public HypervisorKind Hypervisor { get; set; }
    /// <summary>VirtualBox UUID or VMware uuid.bios. Null for manual machines.</summary>
    public string? ExternalId { get; set; }
    /// <summary>.vbox / .vmx path, used to re-identify moved or cloned machines.</summary>
    public string? ConfigPath { get; set; }
    public MachineState State { get; set; }
    public DetectedInfo Detected { get; set; } = new();

    // ---- manual data: never touched by inventory refresh ----
    public string? DisplayName { get; set; }
    public string? OsVersion { get; set; }
    public string? Hostname { get; set; }
    public string? Domain { get; set; }
    public List<string> ManualIps { get; set; } = new();
    public string? ServicesAndPorts { get; set; }
    public string Notes { get; set; } = "";
    public Guid? CategoryId { get; set; }
    public List<string> Tags { get; set; } = new();
    public bool Favorite { get; set; }
    public int? SshPort { get; set; }
    public int? RdpPort { get; set; }
    public string? WebUrl { get; set; }
    /// <summary>Only for <see cref="HypervisorKind.Server"/> records.</summary>
    public ServerType? ServerType { get; set; }
    /// <summary>Server: SHA-256 of a self-signed TLS certificate the user accepted for API access (hex, no separators).</summary>
    public string? PinnedCertificate { get; set; }
    /// <summary>Proxmox guests: the server record they were read from.</summary>
    public Guid? ParentServerId { get; set; }
    /// <summary>Proxmox guests: cluster node currently running them (changes on migration).</summary>
    public string? Node { get; set; }

    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
    public DateTime? LastSeenUtc { get; set; }
    public DateTime? LastUsedUtc { get; set; }

    public string Name => string.IsNullOrWhiteSpace(DisplayName) ? (Detected.Name is { Length: > 0 } n ? n : "(sin nombre)") : DisplayName!;
    public IEnumerable<string> AllIps => ManualIps.Concat(Detected.IpAddresses).Distinct(StringComparer.OrdinalIgnoreCase);
    public string? PrimaryIp => AllIps.FirstOrDefault();
    public bool IsManual => Hypervisor == HypervisorKind.Manual;
    public bool IsServer => Hypervisor == HypervisorKind.Server;
    /// <summary>True when a local hypervisor provider detects and controls this record (not manual machines or remote servers).</summary>
    public bool IsInventoried => Hypervisor is not (HypervisorKind.Manual or HypervisorKind.Server or HypervisorKind.Proxmox);
    /// <summary>VM or container read from a remote server's API (read-only in VM Vault).</summary>
    public bool IsRemoteGuest => Hypervisor == HypervisorKind.Proxmox;
}
