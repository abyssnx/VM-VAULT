namespace VMVault.Core.Model;

/// <summary>
/// Builds the address of a remote server's web interface from what the user types (an IP, a hostname, host:port or a full URL).
/// Only http/https is ever produced, and user names or passwords inside the URL are rejected: credentials live in the vault.
/// </summary>
public static class ServerEndpoints
{
    public sealed record Info(ServerType Type, string Title, int DefaultPort, string Hint);

    public static IReadOnlyList<Info> All { get; } =
    [
        new(ServerType.ProxmoxVe, "Proxmox VE", 8006, "Interfaz web en https://IP:8006. Usuario habitual: root, dominio (realm) pam."),
        new(ServerType.ProxmoxBackup, "Proxmox Backup Server", 8007, "Interfaz web en https://IP:8007."),
        new(ServerType.Esxi, "VMware ESXi", 443, "Host Client en https://IP/ui."),
        new(ServerType.VCenter, "VMware vCenter", 443, "vSphere Client en https://IP/ui."),
        new(ServerType.XcpNg, "XCP-ng / Xen Orchestra", 443, "Xen Orchestra o XO Lite en https://IP."),
        new(ServerType.Firewall, "Cortafuegos (pfSense, OPNsense…)", 443, "Interfaz web de administración en https://IP."),
        new(ServerType.Nas, "NAS (TrueNAS, Synology…)", 443, "Interfaz web de administración."),
        new(ServerType.Other, "Otro servidor web", 443, "Cualquier consola de administración web."),
    ];

    public static Info For(ServerType t) => All.First(i => i.Type == t);

    /// <summary>Path appended when the user gives only a host (the page each product opens on).</summary>
    static string DefaultPath(ServerType t) => t is ServerType.Esxi or ServerType.VCenter ? "/ui/" : "/";

    /// <summary>
    /// Turns user input into the web interface URL. Returns null and a Spanish message when the input is not a valid address.
    /// Examples for Proxmox VE: "192.168.1.10" → https://192.168.1.10:8006/, "pve:8443" → https://pve:8443/.
    /// </summary>
    public static string? BuildUrl(ServerType type, string? input, out string? error)
    {
        error = null;
        var text = input?.Trim() ?? "";
        if (text.Length == 0) { error = "Indica la IP, el nombre del equipo o la URL."; return null; }
        if (text.Any(c => char.IsWhiteSpace(c) || char.IsControl(c))) { error = "La dirección no puede contener espacios."; return null; }

        bool explicitScheme = text.Contains("://", StringComparison.Ordinal);
        if (!explicitScheme) text = "https://" + text;
        if (!Uri.TryCreate(text, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https"))
        {
            error = "Solo se admiten direcciones http o https.";
            return null;
        }
        if (uri.UserInfo.Length > 0) { error = "No incluyas usuario ni contraseña en la dirección: guárdalos como credencial."; return null; }
        if (uri.HostNameType is UriHostNameType.Unknown || uri.Host.Length == 0 || uri.Host.StartsWith('-'))
        {
            error = "La IP o el nombre del equipo no es válido.";
            return null;
        }

        // A bare host gets the product's default port and landing page; anything the user typed explicitly is kept.
        bool portGiven = HasExplicitPort(text, uri);
        var b = new UriBuilder(uri);
        if (!portGiven) b.Port = For(type).DefaultPort == 443 ? -1 : For(type).DefaultPort; // 443-type products: the scheme's own port
        if (!explicitScheme && b.Path is "" or "/") b.Path = DefaultPath(type);
        if (b.Port == (uri.Scheme == "https" ? 443 : 80)) b.Port = -1;
        return b.Uri.AbsoluteUri;
    }

    /// <summary>Host part of a URL built by <see cref="BuildUrl"/> (for the IP field and SSH), or null.</summary>
    public static string? HostOf(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var u) && u.Host.Length > 0 ? u.Host.Trim('[', ']') : null;

    static bool HasExplicitPort(string text, Uri uri)
    {
        // Uri normalises away default ports, so look at the authority as typed.
        var afterScheme = text[(text.IndexOf("://", StringComparison.Ordinal) + 3)..];
        var authority = afterScheme.Split('/', '?', '#')[0];
        if (uri.HostNameType == UriHostNameType.IPv6) return authority.Contains("]:", StringComparison.Ordinal);
        return authority.Contains(':');
    }
}
