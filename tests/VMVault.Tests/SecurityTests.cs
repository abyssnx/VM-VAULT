using System.Text;
using Konscious.Security.Cryptography;
using Microsoft.Data.Sqlite;
using VMVault.Core.Model;
using VMVault.Infrastructure;
using VMVault.Security;

namespace VMVault.Tests;

public static class TestKdf
{
    // Fast parameters for unit tests only (production default is 64 MiB / t=3 / p=4).
    public static KdfParameters Fast() => new(System.Security.Cryptography.RandomNumberGenerator.GetBytes(16), 8 * 1024, 1, 1);
    public static byte[] Pw(string s) => Encoding.UTF8.GetBytes(s);
}

public sealed class TempDir : IDisposable
{
    public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "vmvault tests " + Guid.NewGuid().ToString("N"));
    public TempDir() => Directory.CreateDirectory(Path);
    public string File(string name) => System.IO.Path.Combine(Path, name);
    public void Dispose() { SqliteConnection.ClearAllPools(); try { Directory.Delete(Path, true); } catch (IOException) { } }
}

public class CryptoTests
{
    [Fact]
    public void Argon2id_matches_RFC9106_test_vector()
    {
        var a = new Argon2id(Enumerable.Repeat((byte)1, 32).ToArray())
        {
            Salt = Enumerable.Repeat((byte)2, 16).ToArray(),
            KnownSecret = Enumerable.Repeat((byte)3, 8).ToArray(),
            AssociatedData = Enumerable.Repeat((byte)4, 12).ToArray(),
            MemorySize = 32, Iterations = 3, DegreeOfParallelism = 4,
        };
        Assert.Equal("0D640DF58D78766C08C037A34A8B53C9D01EF0452D75B65EB52520E96B01E659", Convert.ToHexString(a.GetBytes(32)));
    }

    [Fact]
    public void AesGcm_roundtrip_and_tamper_detection()
    {
        var key = new byte[32];
        var blob = AesGcmBox.Seal(key, "hola"u8, "ctx"u8);
        Assert.Equal("hola", Encoding.UTF8.GetString(AesGcmBox.Open(key, blob, "ctx"u8)));
        Assert.Throws<VaultIntegrityException>(() => AesGcmBox.Open(key, blob, "otro"u8));
        blob[^1] ^= 1;
        Assert.Throws<VaultIntegrityException>(() => AesGcmBox.Open(key, blob, "ctx"u8));
    }

    [Fact]
    public void Nonces_are_unique()
    {
        var key = new byte[32];
        var nonces = Enumerable.Range(0, 1000).Select(_ => Convert.ToHexString(AesGcmBox.Seal(key, "x"u8, default).AsSpan(0, 12))).ToHashSet();
        Assert.Equal(1000, nonces.Count);
    }

    [Fact]
    public void Wrong_master_password_is_rejected()
    {
        var (header, key) = VaultKeyring.Create(TestKdf.Pw("correcta"), TestKdf.Fast());
        key.Dispose();
        Assert.Throws<WrongPasswordException>(() => VaultKeyring.Unlock(header, TestKdf.Pw("incorrecta")));
        using var ok = VaultKeyring.Unlock(header, TestKdf.Pw("correcta"));
    }

    [Fact]
    public void Tampered_kdf_parameters_are_rejected()
    {
        var (header, key) = VaultKeyring.Create(TestKdf.Pw("pw"), TestKdf.Fast());
        key.Dispose();
        var bad = header with { Kdf = header.Kdf with { Iterations = 2 } };
        Assert.Throws<WrongPasswordException>(() => VaultKeyring.Unlock(bad, TestKdf.Pw("pw")));
    }

    [Fact]
    public void Disposed_key_cannot_be_used()
    {
        var (_, key) = VaultKeyring.Create(TestKdf.Pw("pw"), TestKdf.Fast());
        key.Dispose();
        Assert.Throws<VaultLockedException>(() => key.Seal("x"u8, "c"));
    }

    [Fact]
    public void Generator_respects_options_and_is_random()
    {
        var a = new string(PasswordGenerator.Generate(new(Length: 32)));
        var b = new string(PasswordGenerator.Generate(new(Length: 32)));
        Assert.Equal(32, a.Length);
        Assert.NotEqual(a, b);
        Assert.Contains(a, char.IsUpper); Assert.Contains(a, char.IsLower); Assert.Contains(a, char.IsDigit);
        var digits = new string(PasswordGenerator.Generate(new(Length: 12, Upper: false, Lower: false, Symbols: false)));
        Assert.All(digits, c => Assert.True(char.IsDigit(c)));
    }

    [Theory]
    [InlineData("password", StrengthLevel.VeryWeak)]
    [InlineData("P@ssw0rd123", StrengthLevel.VeryWeak)]
    [InlineData("Debil123", StrengthLevel.Weak)]
    [InlineData("Tq7#vLm2$Xp9!Rz4wK", StrengthLevel.VeryStrong)]
    public void Strength_estimates(string pw, StrengthLevel expected) => Assert.Equal(expected, PasswordStrength.Evaluate(pw).Level);
}

public class VaultStoreTests
{
    [Fact]
    public void Persists_records_encrypted_and_reopens()
    {
        using var dir = new TempDir();
        var path = dir.File("vault with spaces.vmvault");
        var cred = new Credential { Title = "Administrador AD", Username = "Administrator", Domain = "LAB" };
        using (var s = VaultStore.Create(path, TestKdf.Pw("maestra"), TestKdf.Fast()))
        {
            cred.Password = s.Seal("SuperSecreta-123", VaultStore.PasswordContext(cred.Id));
            s.Save(VaultStore.KindCredential, cred.Id, cred);
            s.Save(VaultStore.KindMachine, Guid.NewGuid(), new Machine { DisplayName = "DC01-secret-name", Hostname = "dc01.lab.local" });
        }
        var raw = File.ReadAllBytes(path);
        foreach (var needle in new[] { "SuperSecreta", "Administrator", "DC01-secret-name", "dc01.lab.local" })
            Assert.Equal(-1, raw.AsSpan().IndexOf(Encoding.UTF8.GetBytes(needle)));

        using var s2 = VaultStore.Open(path, TestKdf.Pw("maestra"));
        var loaded = Assert.Single(s2.Load<Credential>(VaultStore.KindCredential));
        Assert.Equal("LAB\\Administrator", loaded.QualifiedUser);
        Assert.Equal("SuperSecreta-123", new string(s2.Reveal(loaded.Password, VaultStore.PasswordContext(loaded.Id))));
        Assert.Throws<VaultIntegrityException>(() => s2.Reveal(loaded.Password, VaultStore.NotesContext(loaded.Id)));
    }

    [Fact]
    public void Wrong_password_and_non_vault_files()
    {
        using var dir = new TempDir();
        var path = dir.File("v.db");
        VaultStore.Create(path, TestKdf.Pw("a"), TestKdf.Fast()).Dispose();
        Assert.Throws<WrongPasswordException>(() => VaultStore.Open(path, TestKdf.Pw("b")));
        var junk = dir.File("junk.db");
        File.WriteAllText(junk, "no soy una base de datos");
        Assert.Throws<VaultFormatException>(() => VaultStore.Open(junk, TestKdf.Pw("a")));
    }

    [Fact]
    public void Tampered_record_is_detected()
    {
        using var dir = new TempDir();
        var path = dir.File("v.db");
        var id = Guid.NewGuid();
        using (var s = VaultStore.Create(path, TestKdf.Pw("a"), TestKdf.Fast()))
            s.Save(VaultStore.KindMachine, id, new Machine { Id = id, DisplayName = "x" });
        using (var db = new SqliteConnection($"Data Source={path};Pooling=False"))
        {
            db.Open();
            var read = db.CreateCommand();
            read.CommandText = "SELECT data FROM items";
            var blob = (byte[])read.ExecuteScalar()!;
            blob[20] ^= 0x01; // flip one ciphertext bit
            var cmd = db.CreateCommand();
            cmd.CommandText = "UPDATE items SET data = $d";
            cmd.Parameters.AddWithValue("$d", blob);
            cmd.ExecuteNonQuery();
        }
        using var s2 = VaultStore.Open(path, TestKdf.Pw("a"));
        Assert.Throws<VaultIntegrityException>(() => s2.Load<Machine>(VaultStore.KindMachine));
    }

    [Fact]
    public void Swapping_records_between_ids_is_detected()
    {
        using var dir = new TempDir();
        var path = dir.File("v.db");
        using (var s = VaultStore.Create(path, TestKdf.Pw("a"), TestKdf.Fast()))
        {
            s.Save(VaultStore.KindMachine, Guid.NewGuid(), new Machine { DisplayName = "a" });
            s.Save(VaultStore.KindMachine, Guid.NewGuid(), new Machine { DisplayName = "b" });
        }
        using (var db = new SqliteConnection($"Data Source={path};Pooling=False"))
        {
            db.Open();
            var cmd = db.CreateCommand();
            cmd.CommandText = "UPDATE items SET data = (SELECT data FROM items ORDER BY id LIMIT 1)";
            cmd.ExecuteNonQuery();
        }
        using var s2 = VaultStore.Open(path, TestKdf.Pw("a"));
        Assert.Throws<VaultIntegrityException>(() => s2.Load<Machine>(VaultStore.KindMachine));
    }

    [Fact]
    public void Change_master_password_keeps_data()
    {
        using var dir = new TempDir();
        var path = dir.File("v.db");
        var id = Guid.NewGuid();
        using (var s = VaultStore.Create(path, TestKdf.Pw("vieja"), TestKdf.Fast()))
        {
            s.Save(VaultStore.KindMachine, id, new Machine { Id = id, DisplayName = "kali" });
            Assert.Throws<WrongPasswordException>(() => s.ChangeMasterPassword(TestKdf.Pw("mal"), TestKdf.Pw("nueva")));
            s.ChangeMasterPassword(TestKdf.Pw("vieja"), TestKdf.Pw("nueva"));
        }
        Assert.Throws<WrongPasswordException>(() => VaultStore.Open(path, TestKdf.Pw("vieja")));
        using var s2 = VaultStore.Open(path, TestKdf.Pw("nueva"));
        Assert.Equal("kali", Assert.Single(s2.Load<Machine>(VaultStore.KindMachine)).Name);
    }

    [Fact]
    public void Backup_and_verify()
    {
        using var dir = new TempDir();
        var path = dir.File("v.db");
        var backup = dir.File("copia 1.vmvbak");
        using (var s = VaultStore.Create(path, TestKdf.Pw("a"), TestKdf.Fast()))
        {
            s.Save(VaultStore.KindMachine, Guid.NewGuid(), new Machine());
            s.Save(VaultStore.KindCredential, Guid.NewGuid(), new Credential());
            s.BackupTo(backup);
        }
        Assert.Equal((1, 1, 0), VaultStore.Verify(backup, TestKdf.Pw("a")));
        Assert.Throws<WrongPasswordException>(() => VaultStore.Verify(backup, TestKdf.Pw("b")));
    }

    [Fact]
    public void Locked_store_refuses_access()
    {
        using var dir = new TempDir();
        var s = VaultStore.Create(dir.File("v.db"), TestKdf.Pw("a"), TestKdf.Fast());
        s.Lock();
        Assert.True(s.IsLocked);
        Assert.Throws<VaultLockedException>(() => s.Load<Machine>(VaultStore.KindMachine));
        Assert.Throws<VaultLockedException>(() => s.Seal("x", "c"));
    }
}

public class UnlockThrottleTests
{
    [Fact]
    public void Delay_starts_after_free_attempts_doubles_and_caps()
    {
        var now = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var t = new UnlockThrottle(() => now);
        t.RegisterFailure(); t.RegisterFailure();
        Assert.Equal(TimeSpan.Zero, t.Remaining);
        t.RegisterFailure();
        Assert.Equal(TimeSpan.FromSeconds(1), t.Remaining);
        t.RegisterFailure();
        Assert.Equal(TimeSpan.FromSeconds(2), t.Remaining);
        for (int i = 0; i < 10; i++) t.RegisterFailure();
        Assert.Equal(UnlockThrottle.MaxDelay, t.Remaining);
        now += UnlockThrottle.MaxDelay;
        Assert.Equal(TimeSpan.Zero, t.Remaining);
        t.RegisterSuccess();
        Assert.Equal(0, t.Failures);
        t.RegisterFailure();
        Assert.Equal(TimeSpan.Zero, t.Remaining);
    }
}
