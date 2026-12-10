namespace VMVault.Core.Model;

public enum HypervisorKind { Manual = 0, VirtualBox = 1, VMware = 2, HyperV = 3, Wsl = 4, Docker = 5,
    /// <summary>Remote host managed through its web interface (Proxmox VE, ESXi, vCenter…). Added in schema v2.</summary>
    Server = 6 }

public enum MachineState { Unknown = 0, Off, Running, Paused, Suspended, Missing }

public enum AccountType
{
    LocalUser, LocalAdmin, Root, DomainUser, DomainAdmin, Ssh, Rdp, WebApp, Database, Custom
}

/// <summary>Kind of remote server. Decides the default port of its web interface.</summary>
public enum ServerType { ProxmoxVe = 0, ProxmoxBackup, Esxi, VCenter, XcpNg, Firewall, Nas, Other }
