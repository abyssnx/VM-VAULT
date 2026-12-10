using VMVault.Core.Abstractions;
using VMVault.Core.Model;
using VMVault.Hypervisors;

namespace VMVault.Presentation.Services;

public sealed record ProxmoxSyncSummary(string Version, int Guests, int Added, int Missing);

/// <summary>
/// Read-only inventory of a Proxmox VE server through its API. The token is a credential of the server record
/// (<see cref="AccountType.ApiToken"/>): its secret is decrypted only to build the request header and cleared right after.
/// Guests are merged with <see cref="InventorySync"/> scoped to that server: records are never deleted, and notes,
/// credentials and other manual data are never touched.
/// </summary>
public sealed class ProxmoxService(VaultService vault)
{
    /// <summary>Creates the HTTP client for (web URL, pinned certificate). Replaced in tests.</summary>
    public Func<string, string?, ProxmoxClient> ClientFactory { get; set; } = ProxmoxClient.Create;

    public Credential? TokenOf(Machine server) => vault.Credentials
        .Where(c => c.MachineId == server.Id && c.AccountType == AccountType.ApiToken)
        .OrderByDescending(c => c.Favorite).ThenByDescending(c => c.ModifiedUtc).FirstOrDefault();

    public IEnumerable<Machine> GuestsOf(Machine server) => vault.Machines.Where(m => m.IsRemoteGuest && m.ParentServerId == server.Id);

    public Machine? ServerOf(Machine guest) => guest.ParentServerId is { } id ? vault.Machines.FirstOrDefault(m => m.Id == id) : null;

    /// <summary>Throws <see cref="ProxmoxCertificateException"/> for an untrusted certificate (ask the user, then <see cref="PinCertificate"/>).</summary>
    public async Task<ProxmoxSyncSummary> SyncAsync(Machine server, CancellationToken ct = default)
    {
        if (!server.IsServer || server.ServerType != ServerType.ProxmoxVe) throw new HypervisorException("Solo los servidores Proxmox VE admiten lectura por API.");
        var url = ServerWeb.UrlOf(server) ?? throw new HypervisorException("Define la IP o la URL del servidor.");
        var token = TokenOf(server) ?? throw new HypervisorException("Añade primero un token de API en las credenciales del servidor.");

        string auth;
        var secret = vault.RevealPassword(token);
        try { auth = ProxmoxClient.AuthorizationValue(token.Username, secret); }
        finally { Array.Clear(secret); }

        string version;
        IReadOnlyList<ProxmoxGuest> guests;
        using (var client = ClientFactory(url, server.PinnedCertificate))
        {
            version = await client.GetVersionAsync(auth, ct);
            guests = await client.ListGuestsAsync(auth, ct);
        }

        var now = DateTime.UtcNow;
        var pool = GuestsOf(server).ToList();
        var known = pool.Select(m => m.Id).ToHashSet();
        var r = InventorySync.Merge(pool, HypervisorKind.Proxmox, guests.Select(g => g.ToDiscovered()).ToList(), now);
        var byId = guests.GroupBy(g => g.Id, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        foreach (var m in r.Changed)
        {
            m.ParentServerId = server.Id;
            if (m.ExternalId is { } ext && byId.TryGetValue(ext, out var g)) m.Node = g.Node;
            if (!known.Contains(m.Id))
            {
                m.CategoryId ??= server.CategoryId; // new guests start in the server's category
                vault.Machines.Add(m);
            }
        }
        if (r.Changed.Count > 0) vault.SaveMachines(r.Changed);

        server.Detected.OsType = $"Proxmox VE {version}";
        server.Detected.RefreshedUtc = now;
        server.LastSeenUtc = now;
        vault.Save(server);
        return new ProxmoxSyncSummary(version, guests.Count, r.Added, r.Missing);
    }

    public void PinCertificate(Machine server, string fingerprint)
    {
        server.PinnedCertificate = ProxmoxClient.Normalize(fingerprint);
        vault.Save(server);
    }

    public void ForgetCertificate(Machine server)
    {
        server.PinnedCertificate = null;
        vault.Save(server);
    }
}
