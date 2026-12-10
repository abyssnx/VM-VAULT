using System.Net;
using System.Net.Http.Headers;
using System.Net.Security;
using System.Security.Cryptography;
using System.Text.Json;
using VMVault.Core.Abstractions;
using VMVault.Core.Model;

namespace VMVault.Hypervisors;

/// <summary>A VM (qemu) or container (lxc) as listed by <c>/cluster/resources</c>.</summary>
public sealed record ProxmoxGuest(string Id, string Type, int VmId, string Name, string Node, string Status, int? Cpus, long? MaxMemBytes, long? MaxDiskBytes)
{
    public bool IsContainer => Type == "lxc";

    public DiscoveredMachine ToDiscovered() => new()
    {
        Hypervisor = HypervisorKind.Proxmox,
        ExternalId = Id,
        State = Status switch { "running" => MachineState.Running, "stopped" => MachineState.Off, "paused" => MachineState.Paused, _ => MachineState.Unknown },
        Info = new DetectedInfo
        {
            Name = Name,
            OsType = IsContainer ? "Contenedor LXC" : "Máquina virtual QEMU/KVM",
            Cpus = Cpus,
            MemoryMb = MaxMemBytes is { } m ? (int)(m / 1024 / 1024) : null,
            Disks = MaxDiskBytes is { } d and > 0 ? [new DiskInfo(IsContainer ? "rootfs" : "discos", $"{Node}/{Id}", d)] : [],
        },
    };
}

/// <summary>The server presented a certificate that is not trusted by the system and does not match the pinned one.</summary>
public sealed class ProxmoxCertificateException(string fingerprint)
    : Exception("El certificado del servidor no es de confianza.")
{
    /// <summary>SHA-256 of the presented certificate, upper-case hex without separators.</summary>
    public string Fingerprint { get; } = fingerprint;
}

/// <summary>
/// Read-only client for the Proxmox VE REST API (<c>/api2/json</c>) with an API token. Only GET requests are made.
/// TLS is always verified: a certificate that the system does not trust is accepted only if its SHA-256 matches the one the
/// user pinned for this server (Proxmox installs a self-signed certificate by default). Error messages never include the token.
/// </summary>
public sealed class ProxmoxClient : IDisposable
{
    readonly HttpClient _http;
    readonly CertificateProbe _probe;

    sealed class CertificateProbe { public string? Fingerprint; public bool Rejected; }

    ProxmoxClient(Uri apiBase, HttpMessageHandler handler, CertificateProbe probe)
    {
        _probe = probe;
        _http = new HttpClient(handler, disposeHandler: true) { BaseAddress = apiBase, Timeout = TimeSpan.FromSeconds(20) };
        _http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        _http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("VMVault", "1"));
    }

    /// <summary>Client for the server at <paramref name="webUrl"/> (only scheme, host and port are used).</summary>
    public static ProxmoxClient Create(string webUrl, string? pinnedSha256)
    {
        var probe = new CertificateProbe();
        var handler = new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            ConnectTimeout = TimeSpan.FromSeconds(10),
            SslOptions = new SslClientAuthenticationOptions
            {
                RemoteCertificateValidationCallback = (_, cert, _, errors) =>
                {
                    if (cert is null) return false;
                    var fp = Convert.ToHexString(cert.GetCertHash(HashAlgorithmName.SHA256));
                    probe.Fingerprint = fp;
                    if (errors == SslPolicyErrors.None) return true;
                    if (pinnedSha256 is not null && string.Equals(fp, Normalize(pinnedSha256), StringComparison.Ordinal)) return true;
                    probe.Rejected = true;
                    return false;
                },
            },
        };
        return new ProxmoxClient(ApiBase(webUrl), handler, probe);
    }

    /// <summary>For tests: any handler (no TLS involved).</summary>
    public static ProxmoxClient CreateForTests(string webUrl, HttpMessageHandler handler) => new(ApiBase(webUrl), handler, new CertificateProbe());

    public static Uri ApiBase(string webUrl)
    {
        if (!Uri.TryCreate(webUrl, UriKind.Absolute, out var u) || u.Scheme is not ("https" or "http") || u.UserInfo.Length > 0)
            throw new HypervisorException("La dirección del servidor no es válida.");
        return new Uri($"{u.Scheme}://{u.Authority}/api2/json/");
    }

    /// <summary>"AA:BB:…" or "aabb…" → "AABB…".</summary>
    public static string Normalize(string fingerprint) => new string(fingerprint.Where(Uri.IsHexDigit).ToArray()).ToUpperInvariant();

    /// <summary>"AABB…" → "AA:BB:…", the format Proxmox shows under Sistema → Certificados.</summary>
    public static string Pretty(string fingerprint) => string.Join(':', Normalize(fingerprint).Chunk(2).Select(c => new string(c)));

    /// <summary>
    /// Builds the Authorization value. Token id: <c>usuario@realm!nombre</c>. The value is a managed string the caller
    /// cannot clear; keep it only for the duration of the request (see SECURITY.md).
    /// </summary>
    public static string AuthorizationValue(string tokenId, ReadOnlySpan<char> secret)
    {
        tokenId = tokenId.Trim();
        if (tokenId.Length == 0 || !tokenId.Contains('@') || !tokenId.Contains('!') || tokenId.Any(c => char.IsWhiteSpace(c) || char.IsControl(c) || c == '='))
            throw new HypervisorException("El identificador del token debe tener la forma usuario@realm!nombre (por ejemplo root@pam!vmvault).");
        if (secret.IsEmpty || secret.IndexOfAny(" \t\r\n") >= 0)
            throw new HypervisorException("El secreto del token está vacío o contiene espacios.");
        return $"PVEAPIToken={tokenId}={secret}";
    }

    public async Task<string> GetVersionAsync(string authorization, CancellationToken ct = default)
    {
        using var doc = await GetAsync("version", authorization, ct);
        var d = doc.RootElement.GetProperty("data");
        return d.TryGetProperty("version", out var v) ? v.GetString() ?? "?" : "?";
    }

    /// <summary>Every VM and container of the cluster (templates excluded). Needs the VM.Audit privilege.</summary>
    public async Task<IReadOnlyList<ProxmoxGuest>> ListGuestsAsync(string authorization, CancellationToken ct = default)
    {
        using var doc = await GetAsync("cluster/resources?type=vm", authorization, ct);
        var list = new List<ProxmoxGuest>();
        foreach (var e in doc.RootElement.GetProperty("data").EnumerateArray())
        {
            var type = Str(e, "type");
            if (type is not ("qemu" or "lxc") || Long(e, "template") == 1) continue;
            var vmid = (int)(Long(e, "vmid") ?? 0);
            if (vmid <= 0) continue;
            list.Add(new ProxmoxGuest(Str(e, "id") ?? $"{type}/{vmid}", type, vmid, Str(e, "name") ?? $"{type} {vmid}", Str(e, "node") ?? "",
                Str(e, "status") ?? "unknown", (int?)Long(e, "maxcpu"), Long(e, "maxmem"), Long(e, "maxdisk")));
        }
        return list;
    }

    async Task<JsonDocument> GetAsync(string path, string authorization, CancellationToken ct)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, path);
        req.Headers.TryAddWithoutValidation("Authorization", authorization);
        HttpResponseMessage resp;
        try { resp = await _http.SendAsync(req, ct); }
        catch (HttpRequestException) when (_probe.Rejected && _probe.Fingerprint is { } fp) { throw new ProxmoxCertificateException(fp); }
        catch (HttpRequestException ex) { throw new HypervisorException($"No se pudo conectar con el servidor: {ex.HttpRequestError switch { HttpRequestError.NameResolutionError => "nombre no encontrado", HttpRequestError.ConnectionError => "conexión rechazada o sin respuesta", HttpRequestError.SecureConnectionError => "error TLS", _ => "error de red" }}."); }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested) { throw new HypervisorException("El servidor no responde (tiempo agotado)."); }

        using (resp)
        {
            switch (resp.StatusCode)
            {
                case HttpStatusCode.Unauthorized: throw new HypervisorException("Proxmox rechaza el token (401): revisa el identificador y el secreto.");
                case HttpStatusCode.Forbidden: throw new HypervisorException("El token no tiene permisos (403): necesita al menos VM.Audit en «/».");
            }
            if (!resp.IsSuccessStatusCode) throw new HypervisorException($"Proxmox respondió {(int)resp.StatusCode}.");
            await using var body = await resp.Content.ReadAsStreamAsync(ct);
            try { return await JsonDocument.ParseAsync(body, cancellationToken: ct); }
            catch (JsonException) { throw new HypervisorException("Respuesta de Proxmox no válida."); }
        }
    }

    static string? Str(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    static long? Long(JsonElement e, string name) => e.TryGetProperty(name, out var v) ? v.ValueKind switch
    {
        JsonValueKind.Number when v.TryGetInt64(out var l) => l,
        JsonValueKind.Number => (long)v.GetDouble(),
        JsonValueKind.String when long.TryParse(v.GetString(), out var l) => l,
        _ => null,
    } : null;

    public void Dispose() => _http.Dispose();
}
