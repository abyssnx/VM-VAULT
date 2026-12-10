using VMVault.Core.Model;
using VMVault.Security;

namespace VMVault.Presentation;

/// <summary>Spanish (es-ES) display names. Central place for future localisation.</summary>
public static class Labels
{
    public static string Strength(StrengthLevel l) => l switch
    {
        StrengthLevel.VeryWeak => "muy débil", StrengthLevel.Weak => "débil", StrengthLevel.Fair => "aceptable",
        StrengthLevel.Strong => "fuerte", _ => "muy fuerte",
    };

    public static string State(MachineState s) => s switch
    {
        MachineState.Running => "En ejecución", MachineState.Off => "Apagada", MachineState.Paused => "En pausa",
        MachineState.Suspended => "Suspendida", MachineState.Missing => "No encontrada", _ => "Sin estado",
    };

    public static string Health(HealthIssue i) => i switch
    {
        HealthIssue.Weak => "Contraseña débil", HealthIssue.Reused => "Reutilizada", HealthIssue.Expired => "Caducada",
        HealthIssue.ExpiringSoon => "Caduca pronto", HealthIssue.NoPassword => "Sin contraseña", _ => "Sin cambiar en más de un año",
    };

    /// <summary>Plural label used by the Credenciales filter and the health report.</summary>
    public static string HealthFilter(HealthIssue i) => i switch
    {
        HealthIssue.Weak => "Débiles", HealthIssue.Reused => "Reutilizadas", HealthIssue.Expired => "Caducadas",
        HealthIssue.ExpiringSoon => "Caducan pronto", HealthIssue.NoPassword => "Sin contraseña", _ => "Sin cambiar en 1 año",
    };

    public static string Hypervisor(HypervisorKind k) => k switch
    {
        HypervisorKind.VirtualBox => "VirtualBox", HypervisorKind.VMware => "VMware", HypervisorKind.HyperV => "Hyper-V", HypervisorKind.Wsl => "WSL", HypervisorKind.Docker => "Docker", HypervisorKind.Server => "Servidor", HypervisorKind.Proxmox => "Proxmox", _ => "Manual",
    };

    public static string Server(ServerType t) => ServerEndpoints.For(t).Title;

    /// <summary>Label of the "type" chip in lists: the server product for remote servers, the hypervisor otherwise.</summary>
    public static string Kind(Machine m) => m.IsServer && m.ServerType is { } t ? ShortServer(t) : Hypervisor(m.Hypervisor);

    static string ShortServer(ServerType t) => t switch
    {
        ServerType.ProxmoxVe => "Proxmox VE", ServerType.ProxmoxBackup => "Proxmox BS", ServerType.Esxi => "ESXi", ServerType.VCenter => "vCenter",
        ServerType.XcpNg => "XCP-ng", ServerType.Firewall => "Cortafuegos", ServerType.Nas => "NAS", _ => "Web",
    };

    public static string Account(AccountType t) => t switch
    {
        AccountType.LocalUser => "Usuario local", AccountType.LocalAdmin => "Administrador local", AccountType.Root => "root",
        AccountType.DomainUser => "Usuario de dominio", AccountType.DomainAdmin => "Administrador de dominio", AccountType.Ssh => "SSH",
        AccountType.Rdp => "RDP", AccountType.WebApp => "Aplicación web", AccountType.Database => "Base de datos", AccountType.ApiToken => "Token de API", _ => "Personalizada",
    };

    public static string Size(long? bytes) => bytes switch
    {
        null => "—",
        < 1024L * 1024 * 1024 => $"{bytes / 1024.0 / 1024:0} MB",
        _ => $"{bytes / 1024.0 / 1024 / 1024:0.0} GB",
    };

    public static string Ago(DateTime? utc)
    {
        if (utc is null) return "nunca";
        var d = DateTime.UtcNow - utc.Value;
        return d.TotalMinutes < 1 ? "ahora" : d.TotalHours < 1 ? $"hace {d.Minutes} min" : d.TotalDays < 1 ? $"hace {(int)d.TotalHours} h" : utc.Value.ToLocalTime().ToString("dd/MM/yyyy HH:mm");
    }
}

/// <summary>Display text for values bound in the views (states, hypervisors, account types, sizes and dates).</summary>
public static class LabelFormatter
{
    public static string Format(object? value) => value switch
    {
        MachineState s => Labels.State(s),
        HypervisorKind k => Labels.Hypervisor(k),
        ServerType t => Labels.Server(t),
        AccountType a => Labels.Account(a),
        StrengthLevel l => Labels.Strength(l),
        DateTime d => Labels.Ago(d),
        long l => Labels.Size(l),
        null => "—",
        _ => value.ToString() ?? "",
    };
}
