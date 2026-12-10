namespace VMVault.Core.Model;

public enum HypervisorKind { Manual = 0, VirtualBox = 1, VMware = 2, HyperV = 3, Wsl = 4, Docker = 5,
    /// <summary>Remote host managed through its web interface (Proxmox VE, ESXi, vCenter…). Added in schema v2.</summary>
    Server = 6,
    /// <summary>VM or container read from a Proxmox VE server's API (schema v2). Linked through <see cref="Machine.ParentServerId"/>.</summary>
    Proxmox = 7 }

public enum MachineState { Unknown = 0, Off, Running, Paused, Suspended, Missing }

public enum AccountType
{
    LocalUser, LocalAdmin, Root, DomainUser, DomainAdmin, Ssh, Rdp, WebApp, Database, Custom,
    /// <summary>API token (schema v2): Username holds the token id (user@realm!name), Password the secret.</summary>
    ApiToken
}

/// <summary>Kind of remote server. Decides the default port of its web interface.</summary>
public enum ServerType { ProxmoxVe = 0, ProxmoxBackup, Esxi, VCenter, XcpNg, Firewall, Nas, Other }
