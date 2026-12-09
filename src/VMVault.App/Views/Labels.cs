using System.Globalization;
using System.Windows;
using System.Windows.Data;
using VMVault.Core.Model;
using VMVault.Security;

namespace VMVault.App.Views;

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
        HypervisorKind.VirtualBox => "VirtualBox", HypervisorKind.VMware => "VMware", HypervisorKind.HyperV => "Hyper-V", HypervisorKind.Wsl => "WSL", HypervisorKind.Docker => "Docker", _ => "Manual",
    };

    public static string Account(AccountType t) => t switch
    {
        AccountType.LocalUser => "Usuario local", AccountType.LocalAdmin => "Administrador local", AccountType.Root => "root",
        AccountType.DomainUser => "Usuario de dominio", AccountType.DomainAdmin => "Administrador de dominio", AccountType.Ssh => "SSH",
        AccountType.Rdp => "RDP", AccountType.WebApp => "Aplicación web", AccountType.Database => "Base de datos", _ => "Personalizada",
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

public sealed class LabelConverter : IValueConverter
{
    public object Convert(object value, Type t, object p, CultureInfo c) => value switch
    {
        MachineState s => Labels.State(s),
        HypervisorKind k => Labels.Hypervisor(k),
        AccountType a => Labels.Account(a),
        StrengthLevel l => Labels.Strength(l),
        DateTime d => Labels.Ago(d),
        long l => Labels.Size(l),
        null => "—",
        _ => value.ToString() ?? "",
    };
    public object ConvertBack(object v, Type t, object p, CultureInfo c) => throw new NotSupportedException();
}

public sealed class VisibleIfConverter : IValueConverter
{
    /// <summary>true / non-empty / non-null / non-zero → Visible. Parameter "not" inverts.</summary>
    public object Convert(object value, Type t, object p, CultureInfo c)
    {
        bool v = value switch { bool b => b, string s => s.Length > 0, int i => i != 0, System.Collections.ICollection col => col.Count > 0, null => false, _ => true };
        if (p as string == "not") v = !v;
        return v ? Visibility.Visible : Visibility.Collapsed;
    }
    public object ConvertBack(object v, Type t, object p, CultureInfo c) => throw new NotSupportedException();
}
