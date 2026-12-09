namespace VMVault.Core.Model;

public enum HypervisorKind { Manual = 0, VirtualBox = 1, VMware = 2, HyperV = 3, Wsl = 4, Docker = 5 }

public enum MachineState { Unknown = 0, Off, Running, Paused, Suspended, Missing }

public enum AccountType
{
    LocalUser, LocalAdmin, Root, DomainUser, DomainAdmin, Ssh, Rdp, WebApp, Database, Custom
}
