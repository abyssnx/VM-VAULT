using System.Text;
using VMVault.Core.Model;
using VMVault.Infrastructure;
using VMVault.Security;

namespace VMVault.Tests;

/// <summary>
/// Guards against format regressions: a vault written by 0.1.0 (schema v1) must keep opening in later versions.
/// The fixture is a test vault with a test-only password; regenerate only for a new schema (VMVAULT_GEN_FIXTURE=1).
/// </summary>
public class CompatibilityTests
{
    const string FixturePassword = "fixture-password-v1";
    static readonly Guid MachineId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    static readonly Guid CredId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    static string Fixture => Path.Combine(AppContext.BaseDirectory, "Fixtures", "vault-v1.vmvault");

    [Fact]
    public void Schema_v1_vault_from_0_1_0_still_opens()
    {
        using var dir = new TempDir();
        var copy = Path.Combine(dir.Path, "v1.vmvault");
        File.Copy(Fixture, copy);
        using var s = VaultStore.Open(copy, Encoding.UTF8.GetBytes(FixturePassword));
        var m = Assert.Single(s.Load<Machine>(VaultStore.KindMachine));
        Assert.Equal("Fixture VM", m.Name);
        var c = Assert.Single(s.Load<Credential>(VaultStore.KindCredential));
        Assert.Equal(MachineId, c.MachineId);
        Assert.Equal("fixture-secret", new string(s.Reveal(c.Password, VaultStore.PasswordContext(c.Id))));
    }

    [Fact]
    public void Future_schema_is_rejected_without_modifying_the_file()
    {
        using var dir = new TempDir();
        var copy = Path.Combine(dir.Path, "future.vmvault");
        File.Copy(Fixture, copy);
        using (var db = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={copy};Pooling=False"))
        {
            db.Open();
            using var cmd = db.CreateCommand();
            cmd.CommandText = "UPDATE meta SET value = $v WHERE key = 'schema'";
            cmd.Parameters.AddWithValue("$v", BitConverter.GetBytes(99));
            cmd.ExecuteNonQuery();
        }
        var before = File.ReadAllBytes(copy);
        var ex = Assert.Throws<VaultFormatException>(() => VaultStore.Open(copy, Encoding.UTF8.GetBytes(FixturePassword)));
        Assert.Contains("v99", ex.Message);
        Assert.Equal(before, File.ReadAllBytes(copy));
    }

    [Fact]
    public void Generate_fixture()
    {
        if (Environment.GetEnvironmentVariable("VMVAULT_GEN_FIXTURE") != "1") return;
        var target = Path.Combine(Environment.GetEnvironmentVariable("VMVAULT_FIXTURE_DIR")!, "vault-v1.vmvault");
        using var s = VaultStore.Create(target, Encoding.UTF8.GetBytes(FixturePassword));
        s.Save(VaultStore.KindMachine, MachineId, new Machine { Id = MachineId, Hypervisor = HypervisorKind.Manual, DisplayName = "Fixture VM" });
        var c = new Credential { Id = CredId, MachineId = MachineId, Title = "root", Username = "root" };
        c.Password = s.Seal("fixture-secret", VaultStore.PasswordContext(CredId));
        s.Save(VaultStore.KindCredential, CredId, c);
    }
}
