using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Data.Sqlite;
using VMVault.Core.Model;
using VMVault.Security;

namespace VMVault.Infrastructure;

/// <summary>
/// Encrypted SQLite vault. Every record (machines, credentials, categories) is a JSON document sealed with
/// AES-256-GCM under the data key; only id/kind/timestamp are plaintext. Secrets inside credentials are sealed
/// a second time so they stay encrypted in memory until explicitly revealed.
/// </summary>
public sealed class VaultStore : IDisposable
{
    public const string KindMachine = "machine", KindCredential = "credential", KindCategory = "category";
    /// <summary>
    /// v1: 0.1.0–0.7.0. v2: machine records may use <c>Hypervisor = "Server"</c> and <c>ServerType</c> (remote servers);
    /// earlier versions cannot read those values, so they must refuse the file instead of failing on a record.
    /// </summary>
    public const int SchemaVersion = 2;

    static readonly JsonSerializerOptions Json = new()
    {
        Converters = { new JsonStringEnumConverter() },
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    readonly SqliteConnection _db;
    VaultKey? _key;

    public string Path { get; }
    public bool IsLocked => _key is null;

    VaultStore(string path, SqliteConnection db, VaultKey key) { Path = path; _db = db; _key = key; }

    public static bool Exists(string path) => File.Exists(path);

    public static VaultStore Create(string path, byte[] password, KdfParameters? kdf = null)
    {
        if (File.Exists(path)) throw new VaultException("Ya existe una bóveda en esa ruta.");
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(path))!);
        var db = OpenConnection(path, create: true);
        try
        {
            Exec(db, """
                CREATE TABLE meta (key TEXT PRIMARY KEY, value BLOB NOT NULL);
                CREATE TABLE items (id TEXT NOT NULL, kind TEXT NOT NULL, updated INTEGER NOT NULL, data BLOB NOT NULL, PRIMARY KEY(kind, id));
                """);
            var (header, key) = VaultKeyring.Create(password, kdf);
            using (var tx = db.BeginTransaction())
            {
                WriteHeader(db, tx, header);
                SetMeta(db, tx, "schema", BitConverter.GetBytes(SchemaVersion));
                tx.Commit();
            }
            return new VaultStore(path, db, key);
        }
        catch { db.Dispose(); SqliteConnection.ClearAllPools(); TryDelete(path); throw; }
    }

    /// <summary>Opens and unlocks. Throws <see cref="WrongPasswordException"/> or <see cref="VaultFormatException"/>.</summary>
    public static VaultStore Open(string path, byte[] password)
    {
        if (!File.Exists(path)) throw new VaultFormatException("No se encuentra el archivo de la bóveda.");
        var db = OpenConnection(path, create: false);
        try
        {
            var schema = BitConverter.ToInt32(GetMeta(db, "schema") ?? throw new VaultFormatException("El archivo no es una bóveda de VM Vault."));
            if (schema > SchemaVersion) throw new VaultFormatException($"Esquema v{schema} creado por una versión más reciente de VM Vault.");
            var key = VaultKeyring.Unlock(ReadHeader(db), password);
            return new VaultStore(path, db, key);
        }
        catch (SqliteException) { db.Dispose(); throw new VaultFormatException("El archivo no es una base de datos de bóveda válida."); }
        catch { db.Dispose(); throw; }
    }

    /// <summary>Schema stored in the file (1 for vaults created before 0.8.0 and not yet upgraded).</summary>
    public int StoredSchema => BitConverter.ToInt32(GetMeta(_db, "schema")!);

    /// <summary>
    /// Migrates the open vault to <see cref="SchemaVersion"/>. v1 → v2 only adds optional fields and enum values, so the
    /// records stay as they are and only the version marker changes. Called for the working vault, never for a backup
    /// being verified, so verifying a copy does not modify it.
    /// </summary>
    public void UpgradeSchema()
    {
        _ = Key;
        if (StoredSchema >= SchemaVersion) return;
        using var tx = _db.BeginTransaction();
        SetMeta(_db, tx, "schema", BitConverter.GetBytes(SchemaVersion));
        tx.Commit();
    }

    // ---------------- records ----------------

    public List<T> Load<T>(string kind)
    {
        var key = Key;
        var list = new List<T>();
        using var cmd = _db.CreateCommand();
        cmd.CommandText = "SELECT id, data FROM items WHERE kind = $k";
        cmd.Parameters.AddWithValue("$k", kind);
        using var r = cmd.ExecuteReader();
        while (r.Read())
        {
            var id = r.GetString(0);
            var plain = key.Open((byte[])r[1], ItemContext(kind, id));
            try { list.Add(JsonSerializer.Deserialize<T>(plain, Json)!); }
            finally { CryptographicOperations.ZeroMemory(plain); }
        }
        return list;
    }

    public void Save<T>(string kind, Guid id, T item) => SaveMany(kind, new[] { (id, item) });

    public void SaveMany<T>(string kind, IEnumerable<(Guid Id, T Item)> items)
    {
        var key = Key;
        using var tx = _db.BeginTransaction();
        foreach (var (id, item) in items)
        {
            var plain = JsonSerializer.SerializeToUtf8Bytes(item, Json);
            try
            {
                using var cmd = _db.CreateCommand();
                cmd.Transaction = tx;
                cmd.CommandText = "INSERT INTO items(id, kind, updated, data) VALUES($id,$k,$u,$d) ON CONFLICT(kind,id) DO UPDATE SET updated=$u, data=$d";
                cmd.Parameters.AddWithValue("$id", id.ToString("D"));
                cmd.Parameters.AddWithValue("$k", kind);
                cmd.Parameters.AddWithValue("$u", DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
                cmd.Parameters.AddWithValue("$d", key.Seal(plain, ItemContext(kind, id.ToString("D"))));
                cmd.ExecuteNonQuery();
            }
            finally { CryptographicOperations.ZeroMemory(plain); }
        }
        tx.Commit();
    }

    public void Delete(string kind, Guid id)
    {
        _ = Key;
        using var cmd = _db.CreateCommand();
        cmd.CommandText = "DELETE FROM items WHERE kind=$k AND id=$id";
        cmd.Parameters.AddWithValue("$k", kind);
        cmd.Parameters.AddWithValue("$id", id.ToString("D"));
        cmd.ExecuteNonQuery();
    }

    public int Count(string kind)
    {
        using var cmd = _db.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM items WHERE kind=$k";
        cmd.Parameters.AddWithValue("$k", kind);
        return Convert.ToInt32(cmd.ExecuteScalar());
    }

    // ---------------- secrets ----------------

    /// <summary>Encrypts a secret. The caller should zero <paramref name="secret"/> afterwards.</summary>
    public EncryptedField Seal(ReadOnlySpan<char> secret, string context)
    {
        if (secret.IsEmpty) return EncryptedField.Empty;
        var bytes = new byte[Encoding.UTF8.GetByteCount(secret)];
        try { Encoding.UTF8.GetBytes(secret, bytes); return new EncryptedField(Key.Seal(bytes, context)); }
        finally { CryptographicOperations.ZeroMemory(bytes); }
    }

    /// <summary>Decrypts a secret into a char array the caller must clear (Array.Clear) as soon as possible.</summary>
    public char[] Reveal(EncryptedField field, string context)
    {
        if (field.IsEmpty) return Array.Empty<char>();
        var bytes = Key.Open(field.Blob, context);
        try { return Encoding.UTF8.GetChars(bytes); }
        finally { CryptographicOperations.ZeroMemory(bytes); }
    }

    public string Fingerprint(ReadOnlySpan<char> secret)
    {
        var bytes = new byte[Encoding.UTF8.GetByteCount(secret)];
        try { Encoding.UTF8.GetBytes(secret, bytes); return Key.Fingerprint(bytes); }
        finally { CryptographicOperations.ZeroMemory(bytes); }
    }

    public static string PasswordContext(Guid credentialId) => $"secret:{credentialId:D}:password";
    public static string NotesContext(Guid credentialId) => $"secret:{credentialId:D}:notes";

    // ---------------- maintenance ----------------

    /// <summary>Verifies the current password, then re-wraps the data key under the new one (atomic).</summary>
    public void ChangeMasterPassword(byte[] currentPassword, byte[] newPassword)
    {
        var header = ReadHeader(_db);
        using (VaultKeyring.Unlock(header, currentPassword)) { }
        var newHeader = VaultKeyring.Rewrap(Key, newPassword);
        using var tx = _db.BeginTransaction();
        WriteHeader(_db, tx, newHeader);
        tx.Commit();
    }

    /// <summary>Consistent copy of the (encrypted) vault using SQLite's online backup API.</summary>
    public void BackupTo(string destination)
    {
        _ = Key;
        var tmp = destination + ".partial";
        TryDelete(tmp);
        using (var dest = OpenConnection(tmp, create: true)) _db.BackupDatabase(dest);
        SqliteConnection.ClearAllPools();
        File.Move(tmp, destination, overwrite: true);
    }

    /// <summary>Opens a backup with its password and decrypts every record to prove integrity. Returns item counts.</summary>
    public static (int Machines, int Credentials, int Categories) Verify(string path, byte[] password)
    {
        using var s = Open(path, password);
        return (s.Load<Machine>(KindMachine).Count, s.Load<Credential>(KindCredential).Count, s.Load<Category>(KindCategory).Count);
    }

    /// <summary>Checks that every item decrypts (detects tampering or corruption).</summary>
    public int VerifyIntegrity() => Load<JsonElement>(KindMachine).Count + Load<JsonElement>(KindCredential).Count + Load<JsonElement>(KindCategory).Count;

    public void Lock()
    {
        _key?.Dispose();
        _key = null;
        _db.Dispose();
        SqliteConnection.ClearAllPools();
    }

    public void Dispose() => Lock();

    // ---------------- helpers ----------------

    VaultKey Key => _key ?? throw new VaultLockedException();

    static string ItemContext(string kind, string id) => $"item:{kind}:{id}";

    static SqliteConnection OpenConnection(string path, bool create)
    {
        var cs = new SqliteConnectionStringBuilder
        {
            DataSource = path,
            Mode = create ? SqliteOpenMode.ReadWriteCreate : SqliteOpenMode.ReadWrite,
            Pooling = false,
        }.ToString();
        var db = new SqliteConnection(cs);
        db.Open();
        Exec(db, "PRAGMA secure_delete=ON; PRAGMA journal_mode=DELETE; PRAGMA foreign_keys=ON;");
        return db;
    }

    static void Exec(SqliteConnection db, string sql)
    {
        using var cmd = db.CreateCommand();
        cmd.CommandText = sql;
        cmd.ExecuteNonQuery();
    }

    static byte[]? GetMeta(SqliteConnection db, string key)
    {
        using var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT value FROM meta WHERE key=$k";
        cmd.Parameters.AddWithValue("$k", key);
        return cmd.ExecuteScalar() as byte[];
    }

    static void SetMeta(SqliteConnection db, SqliteTransaction tx, string key, byte[] value)
    {
        using var cmd = db.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = "INSERT INTO meta(key,value) VALUES($k,$v) ON CONFLICT(key) DO UPDATE SET value=$v";
        cmd.Parameters.AddWithValue("$k", key);
        cmd.Parameters.AddWithValue("$v", value);
        cmd.ExecuteNonQuery();
    }

    sealed record HeaderDto(int V, byte[] Salt, int M, int T, int P, byte[] Wrapped);

    static void WriteHeader(SqliteConnection db, SqliteTransaction tx, VaultHeader h)
        => SetMeta(db, tx, "header", JsonSerializer.SerializeToUtf8Bytes(new HeaderDto(h.FormatVersion, h.Kdf.Salt, h.Kdf.MemoryKiB, h.Kdf.Iterations, h.Kdf.Parallelism, h.WrappedKey)));

    static VaultHeader ReadHeader(SqliteConnection db)
    {
        var raw = GetMeta(db, "header") ?? throw new VaultFormatException("Cabecera de bóveda ausente.");
        HeaderDto d;
        try { d = JsonSerializer.Deserialize<HeaderDto>(raw)!; }
        catch (JsonException) { throw new VaultFormatException("Cabecera de bóveda dañada."); }
        return new VaultHeader(d.V, new KdfParameters(d.Salt, d.M, d.T, d.P), d.Wrapped);
    }

    static void TryDelete(string p) { try { if (File.Exists(p)) File.Delete(p); } catch (IOException) { } }
}
