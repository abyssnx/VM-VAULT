using VMVault.Core.Model;

namespace VMVault.Presentation.Services;

/// <summary>What the "Añadir servidor" dialog returns. <see cref="Url"/> is already validated by <see cref="ServerEndpoints.BuildUrl"/>.</summary>
public sealed record ServerChoice(string Name, ServerType Type, string Url);

/// <summary>Rules for remote servers (Proxmox VE, ESXi, vCenter…) kept as machine records with <see cref="HypervisorKind.Server"/>.</summary>
public static class ServerWeb
{
    public static Machine Create(ServerChoice pick, Guid? categoryId)
    {
        var host = ServerEndpoints.HostOf(pick.Url);
        var m = new Machine
        {
            Hypervisor = HypervisorKind.Server,
            ServerType = pick.Type,
            DisplayName = pick.Name.Trim(),
            WebUrl = pick.Url,
            CategoryId = categoryId,
            OsVersion = ServerEndpoints.For(pick.Type).Title,
        };
        if (host is not null)
        {
            if (Uri.CheckHostName(host) is UriHostNameType.IPv4 or UriHostNameType.IPv6) m.ManualIps.Add(host);
            else m.Hostname = host;
        }
        return m;
    }

    /// <summary>URL opened by the Web buttons: the saved one, or for a server the product's default page on its IP/hostname.</summary>
    public static string? UrlOf(Machine m)
    {
        if (!string.IsNullOrWhiteSpace(m.WebUrl)) return m.WebUrl;
        if (!m.IsServer) return null;
        var host = m.PrimaryIp ?? m.Hostname;
        if (string.IsNullOrWhiteSpace(host)) return null;
        if (Uri.CheckHostName(host) == UriHostNameType.IPv6) host = $"[{host}]";
        return ServerEndpoints.BuildUrl(m.ServerType ?? ServerType.Other, host, out _);
    }

    /// <summary>
    /// noVNC console of a Proxmox guest in the server's web interface (the same page Proxmox opens from «Consola»).
    /// Null if the server has no address.
    /// </summary>
    public static string? ConsoleUrl(Machine guest, Machine? server)
    {
        if (server is null || UrlOf(server) is not { } url || !Uri.TryCreate(url, UriKind.Absolute, out var u)) return null;
        if (guest.ExternalId?.Split('/') is not [var type and ("qemu" or "lxc"), var vmid] || !int.TryParse(vmid, out var id)) return null;
        var q = $"console={(type == "lxc" ? "lxc" : "kvm")}&novnc=1&vmid={id}&vmname={Uri.EscapeDataString(guest.Detected.Name)}";
        if (!string.IsNullOrEmpty(guest.Node)) q += $"&node={Uri.EscapeDataString(guest.Node)}";
        return $"{u.Scheme}://{u.Authority}/?{q}&resize=off";
    }

    /// <summary>Starting values for a new Proxmox API token credential.</summary>
    public static void PrefillApiToken(Machine server, Credential c)
    {
        c.AccountType = AccountType.ApiToken;
        c.Title = "Token de API";
        c.Username = "root@pam!vmvault";
        c.Service = "API";
        c.Url = UrlOf(server);
        if (Uri.TryCreate(c.Url, UriKind.Absolute, out var u)) c.Port = u.Port;
    }

    /// <summary>New credentials of a server start as a web login for its interface .</summary>
    public static void PrefillCredential(Machine server, Credential c)
    {
        c.AccountType = AccountType.WebApp;
        c.Url = UrlOf(server);
        c.Service = "HTTPS";
        if (Uri.TryCreate(c.Url, UriKind.Absolute, out var u)) c.Port = u.Port;
        if (server.ServerType is ServerType.ProxmoxVe or ServerType.ProxmoxBackup)
        {
            c.Title = "Interfaz web";
            c.Username = "root"; // the realm (pam / pve) is chosen in the login form, not typed with the user
        }
        else if (server.ServerType is ServerType.Esxi)
        {
            c.Title = "Host Client";
            c.Username = "root";
        }
        else if (server.ServerType is ServerType.VCenter)
        {
            c.Title = "vSphere Client";
            c.Username = "administrator@vsphere.local";
        }
    }
}
