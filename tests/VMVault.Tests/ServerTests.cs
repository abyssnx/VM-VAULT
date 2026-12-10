using System.Text;
using VMVault.Core.Model;
using VMVault.Infrastructure;
using VMVault.Presentation.Services;

namespace VMVault.Tests;

/// <summary>Remote servers (Proxmox VE, ESXi…): web address rules, records and the schema v2 migration.</summary>
public class ServerTests
{
    [Theory]
    [InlineData(ServerType.ProxmoxVe, "192.168.1.10", "https://192.168.1.10:8006/")]
    [InlineData(ServerType.ProxmoxVe, " pve.lab.local ", "https://pve.lab.local:8006/")]
    [InlineData(ServerType.ProxmoxVe, "pve:8443", "https://pve:8443/")]
    [InlineData(ServerType.ProxmoxVe, "https://10.0.0.5:8006", "https://10.0.0.5:8006/")]
    [InlineData(ServerType.ProxmoxBackup, "10.0.0.6", "https://10.0.0.6:8007/")]
    [InlineData(ServerType.Esxi, "10.0.0.7", "https://10.0.0.7/ui/")]
    [InlineData(ServerType.VCenter, "vcsa.lab.local", "https://vcsa.lab.local/ui/")]
    [InlineData(ServerType.Esxi, "https://10.0.0.7", "https://10.0.0.7/")]
    [InlineData(ServerType.Firewall, "http://192.168.1.1", "http://192.168.1.1/")]
    [InlineData(ServerType.Other, "nas:5001/login", "https://nas:5001/login")]
    [InlineData(ServerType.ProxmoxVe, "[fd00::10]", "https://[fd00::10]:8006/")]
    [InlineData(ServerType.ProxmoxVe, "[fd00::10]:9000", "https://[fd00::10]:9000/")]
    public void Builds_the_web_interface_url(ServerType type, string input, string expected)
    {
        Assert.Equal(expected, ServerEndpoints.BuildUrl(type, input, out var error));
        Assert.Null(error);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("192.168.1.10 --proxy x")]
    [InlineData("javascript:alert(1)")]
    [InlineData("file:///C:/Windows")]
    [InlineData("ftp://10.0.0.1")]
    [InlineData("https://root:secreto@10.0.0.1:8006")]
    [InlineData("root@10.0.0.1")]
    [InlineData("https://-evil")]
    public void Rejects_invalid_or_credential_carrying_addresses(string input)
    {
        Assert.Null(ServerEndpoints.BuildUrl(ServerType.ProxmoxVe, input, out var error));
        Assert.False(string.IsNullOrWhiteSpace(error));
        Assert.DoesNotContain("secreto", error);
    }

    [Fact]
    public void New_server_keeps_ip_or_hostname_and_is_not_inventoried()
    {
        var byIp = ServerWeb.Create(new ServerChoice(" pve01 ", ServerType.ProxmoxVe, "https://192.168.1.10:8006/"), null);
        Assert.True(byIp.IsServer);
        Assert.False(byIp.IsInventoried);
        Assert.False(byIp.IsManual);
        Assert.Equal("pve01", byIp.Name);
        Assert.Equal(new[] { "192.168.1.10" }, byIp.ManualIps);
        Assert.Null(byIp.Hostname);

        var byName = ServerWeb.Create(new ServerChoice("esx", ServerType.Esxi, "https://esx01.lab.local/ui/"), null);
        Assert.Equal("esx01.lab.local", byName.Hostname);
        Assert.Empty(byName.ManualIps);
    }

    [Fact]
    public void Web_url_falls_back_to_the_host_and_default_port()
    {
        var m = new Machine { Hypervisor = HypervisorKind.Server, ServerType = ServerType.ProxmoxVe, ManualIps = ["10.1.1.1"] };
        Assert.Equal("https://10.1.1.1:8006/", ServerWeb.UrlOf(m));
        m.ManualIps = ["fd00::1"];
        Assert.Equal("https://[fd00::1]:8006/", ServerWeb.UrlOf(m));
        m.WebUrl = "https://custom:9443/";
        Assert.Equal("https://custom:9443/", ServerWeb.UrlOf(m));
        Assert.Null(ServerWeb.UrlOf(new Machine { Hypervisor = HypervisorKind.Manual, ManualIps = ["10.1.1.1"] })); // VMs keep their own rule
    }

    [Fact]
    public void Server_credentials_start_as_web_logins()
    {
        var pve = ServerWeb.Create(new ServerChoice("pve", ServerType.ProxmoxVe, "https://10.0.0.5:8006/"), null);
        var c = new Credential { MachineId = pve.Id };
        ServerWeb.PrefillCredential(pve, c);
        Assert.Equal(AccountType.WebApp, c.AccountType);
        Assert.Equal("root", c.Username);
        Assert.Equal(8006, c.Port);
        Assert.Equal("https://10.0.0.5:8006/", c.Url);
        Assert.True(c.Password.IsEmpty); // passwords are always typed by the user
    }

    [Fact]
    public void Server_record_round_trips_through_the_encrypted_vault()
    {
        using var dir = new TempDir();
        var path = Path.Combine(dir.Path, "v.vmvault");
        var pw = Encoding.UTF8.GetBytes("test-password-123");
        var m = ServerWeb.Create(new ServerChoice("pve01", ServerType.ProxmoxVe, "https://192.168.1.10:8006/"), null);
        using (var s = VaultStore.Create(path, pw, TestKdf.Fast())) s.Save(VaultStore.KindMachine, m.Id, m);
        using (var s2 = VaultStore.Open(path, pw))
        {
            Assert.Equal(VaultStore.SchemaVersion, s2.StoredSchema);
            var back = Assert.Single(s2.Load<Machine>(VaultStore.KindMachine));
            Assert.Equal(HypervisorKind.Server, back.Hypervisor);
            Assert.Equal(ServerType.ProxmoxVe, back.ServerType);
            Assert.Equal("https://192.168.1.10:8006/", back.WebUrl);
        }
        // read the file only once it is closed (Windows keeps it locked while open)
        Assert.DoesNotContain("192.168.1.10", Encoding.Latin1.GetString(File.ReadAllBytes(path))); // records stay encrypted
    }

    [Fact]
    public void Schema_v1_vault_is_upgraded_to_v2_and_keeps_its_data()
    {
        using var dir = new TempDir();
        var copy = Path.Combine(dir.Path, "v1.vmvault");
        File.Copy(Path.Combine(AppContext.BaseDirectory, "Fixtures", "vault-v1.vmvault"), copy);
        var pw = Encoding.UTF8.GetBytes("fixture-password-v1");
        using (var s = VaultStore.Open(copy, pw))
        {
            Assert.Equal(1, s.StoredSchema);
            s.UpgradeSchema();
            Assert.Equal(2, s.StoredSchema);
            s.UpgradeSchema(); // idempotent
        }
        using var again = VaultStore.Open(copy, pw);
        Assert.Equal(2, again.StoredSchema);
        Assert.Equal("Fixture VM", Assert.Single(again.Load<Machine>(VaultStore.KindMachine)).Name);
        var c = Assert.Single(again.Load<Credential>(VaultStore.KindCredential));
        Assert.Equal("fixture-secret", new string(again.Reveal(c.Password, VaultStore.PasswordContext(c.Id))));
    }

    [Fact]
    public void Verifying_a_v1_backup_does_not_modify_it()
    {
        using var dir = new TempDir();
        var copy = Path.Combine(dir.Path, "backup.vmvbak");
        File.Copy(Path.Combine(AppContext.BaseDirectory, "Fixtures", "vault-v1.vmvault"), copy);
        var before = File.ReadAllBytes(copy);
        VaultStore.Verify(copy, Encoding.UTF8.GetBytes("fixture-password-v1"));
        Assert.Equal(before, File.ReadAllBytes(copy));
    }
}
