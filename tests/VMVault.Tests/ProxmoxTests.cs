using System.Net;
using System.Text;
using VMVault.Core.Abstractions;
using VMVault.Core.Model;
using VMVault.Hypervisors;
using VMVault.Infrastructure;
using VMVault.Presentation.Services;

namespace VMVault.Tests;

/// <summary>Proxmox VE API inventory with simulated HTTP responses (no real server involved).</summary>
public class ProxmoxTests
{
    const string Secret = "11111111-2222-3333-4444-555555555555";

    sealed class FakeApi(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public readonly List<(HttpMethod Method, string Path, string? Auth)> Requests = [];
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken ct)
        {
            Requests.Add((r.Method, r.RequestUri!.PathAndQuery, r.Headers.TryGetValues("Authorization", out var v) ? v.Single() : null));
            return Task.FromResult(respond(r));
        }
    }

    static HttpResponseMessage Json(string json, HttpStatusCode code = HttpStatusCode.OK) => new(code) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    static string Resources(params string[] items) => $$"""{"data":[{{string.Join(",", items)}}]}""";
    static string Vm(int id, string name, string status = "running", string node = "pve1", string type = "qemu", int template = 0) =>
        $$"""{"id":"{{type}}/{{id}}","type":"{{type}}","vmid":{{id}},"name":"{{name}}","node":"{{node}}","status":"{{status}}","maxcpu":2,"maxmem":4294967296,"maxdisk":34359738368,"template":{{template}}}""";

    static FakeApi Api(Func<string> resources) => new(r => r.RequestUri!.AbsolutePath.EndsWith("/version")
        ? Json("""{"data":{"version":"8.2.4","release":"8.2"}}""")
        : Json(resources()));

    [Fact]
    public void Authorization_value_uses_the_token_format_and_rejects_bad_input()
    {
        Assert.Equal($"PVEAPIToken=root@pam!vmvault={Secret}", ProxmoxClient.AuthorizationValue(" root@pam!vmvault ", Secret));
        Assert.Throws<HypervisorException>(() => ProxmoxClient.AuthorizationValue("root@pam", Secret));      // no token name
        Assert.Throws<HypervisorException>(() => ProxmoxClient.AuthorizationValue("root@pam!a=b", Secret)); // header splitting
        var ex = Assert.Throws<HypervisorException>(() => ProxmoxClient.AuthorizationValue("root@pam!vmvault", "abc\r\nX-Evil: 1"));
        Assert.DoesNotContain("abc", ex.Message);
    }

    [Fact]
    public async Task Lists_vms_and_containers_with_read_only_gets()
    {
        var api = Api(() => Resources(Vm(100, "dc01"), Vm(101, "web", "stopped", "pve2", "lxc"), Vm(9000, "plantilla", "stopped", template: 1)));
        using var c = ProxmoxClient.CreateForTests("https://10.0.0.5:8006/", api);
        var auth = ProxmoxClient.AuthorizationValue("root@pam!vmvault", Secret);
        var guests = await c.ListGuestsAsync(auth);

        Assert.Equal(new[] { "qemu/100", "lxc/101" }, guests.Select(g => g.Id));
        var (method, path, sent) = Assert.Single(api.Requests);
        Assert.Equal(HttpMethod.Get, method);
        Assert.Equal("/api2/json/cluster/resources?type=vm", path);
        Assert.Equal(auth, sent);

        var vm = guests[0].ToDiscovered();
        Assert.Equal(HypervisorKind.Proxmox, vm.Hypervisor);
        Assert.Equal(MachineState.Running, vm.State);
        Assert.Equal(4096, vm.Info.MemoryMb);
        Assert.Equal(2, vm.Info.Cpus);
        Assert.Equal(MachineState.Off, guests[1].ToDiscovered().State);
        Assert.True(guests[1].IsContainer);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, "401")]
    [InlineData(HttpStatusCode.Forbidden, "VM.Audit")]
    [InlineData(HttpStatusCode.InternalServerError, "500")]
    public async Task Http_errors_become_messages_without_the_secret(HttpStatusCode code, string expected)
    {
        using var c = ProxmoxClient.CreateForTests("https://pve:8006/", new FakeApi(_ => Json("{}", code)));
        var ex = await Assert.ThrowsAsync<HypervisorException>(() => c.ListGuestsAsync(ProxmoxClient.AuthorizationValue("root@pam!vmvault", Secret)));
        Assert.Contains(expected, ex.Message);
        Assert.DoesNotContain(Secret, ex.Message);
    }

    [Fact]
    public void Api_base_and_fingerprints()
    {
        Assert.Equal("https://10.0.0.5:8006/api2/json/", ProxmoxClient.ApiBase("https://10.0.0.5:8006/#v1:0").AbsoluteUri);
        Assert.Throws<HypervisorException>(() => ProxmoxClient.ApiBase("https://root:x@10.0.0.5:8006/"));
        Assert.Throws<HypervisorException>(() => ProxmoxClient.ApiBase("file:///etc/passwd"));
        Assert.Equal("AABB01", ProxmoxClient.Normalize("aa:bb:01"));
        Assert.Equal("AA:BB:01", ProxmoxClient.Pretty("aabb01"));
    }

    [Fact]
    public void Console_url_opens_novnc_for_the_guest()
    {
        var server = new Machine { Hypervisor = HypervisorKind.Server, ServerType = ServerType.ProxmoxVe, WebUrl = "https://10.0.0.5:8006/" };
        var vm = new Machine { Hypervisor = HypervisorKind.Proxmox, ExternalId = "qemu/100", Node = "pve1", Detected = new DetectedInfo { Name = "dc 01" } };
        Assert.Equal("https://10.0.0.5:8006/?console=kvm&novnc=1&vmid=100&vmname=dc%2001&node=pve1&resize=off", ServerWeb.ConsoleUrl(vm, server));
        vm.ExternalId = "lxc/101";
        Assert.StartsWith("https://10.0.0.5:8006/?console=lxc&novnc=1&vmid=101", ServerWeb.ConsoleUrl(vm, server));
        vm.ExternalId = "qemu/100&evil=1";
        Assert.Null(ServerWeb.ConsoleUrl(vm, server));
        Assert.Null(ServerWeb.ConsoleUrl(vm, null));
    }

    [Fact]
    public async Task Sync_links_guests_to_their_server_and_never_deletes_records()
    {
        using var dir = new TempDir();
        var paths = new AppPaths(dir.Path);
        using (VaultStore.Create(paths.VaultFile, Encoding.UTF8.GetBytes("test-password-123"), TestKdf.Fast())) { }
        var vault = new VaultService(paths);
        await vault.UnlockAsync("test-password-123".ToCharArray());

        var pve = ServerWeb.Create(new ServerChoice("pve", ServerType.ProxmoxVe, "https://10.0.0.5:8006/"), null);
        var other = ServerWeb.Create(new ServerChoice("pve-b", ServerType.ProxmoxVe, "https://10.0.0.6:8006/"), null);
        vault.Save(pve); vault.Save(other);
        var foreign = new Machine { Hypervisor = HypervisorKind.Proxmox, ParentServerId = other.Id, ExternalId = "qemu/100", Notes = "de otro servidor" };
        vault.Save(foreign);
        var token = new Credential { MachineId = pve.Id };
        ServerWeb.PrefillApiToken(pve, token);
        vault.SetPassword(token, Secret.ToCharArray());
        vault.Save(token);

        var svc = new ProxmoxService(vault);
        var listing = Resources(Vm(100, "dc01"), Vm(101, "web", "stopped", "pve2", "lxc"));
        FakeApi? last = null;
        svc.ClientFactory = (url, pinned) => ProxmoxClient.CreateForTests(url, last = Api(() => listing));

        var r = await svc.SyncAsync(pve);
        Assert.Equal(("8.2.4", 2, 2, 0), (r.Version, r.Guests, r.Added, r.Missing));
        Assert.All(last!.Requests, q => Assert.Equal(HttpMethod.Get, q.Method));
        Assert.All(last.Requests, q => Assert.Equal($"PVEAPIToken=root@pam!vmvault={Secret}", q.Auth));
        var dc = Assert.Single(svc.GuestsOf(pve), g => g.ExternalId == "qemu/100");
        Assert.Equal("pve1", dc.Node);
        Assert.Equal("Proxmox VE 8.2.4", pve.Detected.OsType);
        dc.Notes = "mis notas";
        vault.Save(dc);

        // the VM disappears from Proxmox: its record stays, marked missing, with its notes
        listing = Resources(Vm(101, "web", "running", "pve2", "lxc"));
        r = await svc.SyncAsync(pve);
        Assert.Equal(1, r.Missing);
        Assert.Equal(MachineState.Missing, dc.State);
        Assert.Equal("mis notas", dc.Notes);
        Assert.Equal(2, svc.GuestsOf(pve).Count());
        Assert.NotEqual(MachineState.Missing, foreign.State); // other servers' guests are untouched
        Assert.Equal(other.Id, foreign.ParentServerId);

        // persisted encrypted: reopen and find the same records
        vault.Lock();
        await vault.UnlockAsync("test-password-123".ToCharArray());
        Assert.Equal(3, vault.Machines.Count(m => m.IsRemoteGuest));
        Assert.Equal("mis notas", vault.Machines.Single(m => m.ParentServerId == pve.Id && m.ExternalId == "qemu/100").Notes);
        vault.Lock();
    }

    [Fact]
    public async Task Sync_requires_a_token()
    {
        using var dir = new TempDir();
        var paths = new AppPaths(dir.Path);
        using (VaultStore.Create(paths.VaultFile, Encoding.UTF8.GetBytes("test-password-123"), TestKdf.Fast())) { }
        var vault = new VaultService(paths);
        await vault.UnlockAsync("test-password-123".ToCharArray());
        var pve = ServerWeb.Create(new ServerChoice("pve", ServerType.ProxmoxVe, "https://10.0.0.5:8006/"), null);
        vault.Save(pve);
        var ex = await Assert.ThrowsAsync<HypervisorException>(() => new ProxmoxService(vault).SyncAsync(pve));
        Assert.Contains("token", ex.Message);
        vault.Lock();
    }
}
