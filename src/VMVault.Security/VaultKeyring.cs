using System.Security.Cryptography;
using System.Text;

namespace VMVault.Security;

/// <summary>Non-secret vault header: KDF params + data key wrapped by the master-password-derived key.</summary>
public sealed record VaultHeader(int FormatVersion, KdfParameters Kdf, byte[] WrappedKey)
{
    public const int CurrentVersion = 1;

    /// <summary>Binds the wrapped key to its KDF parameters so they cannot be swapped silently.</summary>
    internal byte[] Aad()
    {
        var s = $"VMVault/dek/v{FormatVersion}/m{Kdf.MemoryKiB}/t{Kdf.Iterations}/p{Kdf.Parallelism}/";
        return [.. Encoding.ASCII.GetBytes(s), .. Kdf.Salt];
    }
}

/// <summary>
/// Random 256-bit data key, kept in a pinned array and zeroed on Dispose (lock).
/// Note: .NET cannot guarantee no copies exist (e.g. AES key schedule inside CNG); see SECURITY.md.
/// </summary>
public sealed class VaultKey : IDisposable
{
    readonly byte[] _dek;
    readonly byte[] _fpKey;
    bool _disposed;

    internal VaultKey(ReadOnlySpan<byte> dek)
    {
        _dek = GC.AllocateArray<byte>(32, pinned: true);
        dek.CopyTo(_dek);
        _fpKey = GC.AllocateArray<byte>(32, pinned: true);
        HKDF.Expand(HashAlgorithmName.SHA256, _dek, _fpKey, Encoding.ASCII.GetBytes("VMVault/fingerprint/v1"));
    }

    public byte[] Seal(ReadOnlySpan<byte> plaintext, string context) { Check(); return AesGcmBox.Seal(_dek, plaintext, Encoding.UTF8.GetBytes(context)); }
    public byte[] Open(ReadOnlySpan<byte> blob, string context) { Check(); return AesGcmBox.Open(_dek, blob, Encoding.UTF8.GetBytes(context)); }

    /// <summary>Keyed fingerprint (HMAC-SHA256) to detect reused passwords without storing hashes an attacker could brute-force offline.</summary>
    public string Fingerprint(ReadOnlySpan<byte> secret) { Check(); return Convert.ToHexString(HMACSHA256.HashData(_fpKey, secret)); }

    internal byte[] ExportForWrap() { Check(); return _dek; }

    void Check() { if (_disposed) throw new VaultLockedException(); }

    public void Dispose()
    {
        if (_disposed) return;
        CryptographicOperations.ZeroMemory(_dek);
        CryptographicOperations.ZeroMemory(_fpKey);
        _disposed = true;
    }
}

public static class VaultKeyring
{
    public static (VaultHeader Header, VaultKey Key) Create(byte[] password, KdfParameters? kdf = null)
    {
        var dek = GC.AllocateArray<byte>(32, pinned: true);
        try
        {
            RandomNumberGenerator.Fill(dek);
            var key = new VaultKey(dek);
            return (Wrap(dek, password, kdf ?? KdfParameters.CreateDefault()), key);
        }
        finally { CryptographicOperations.ZeroMemory(dek); }
    }

    public static VaultKey Unlock(VaultHeader header, byte[] password)
    {
        if (header.FormatVersion > VaultHeader.CurrentVersion)
            throw new VaultFormatException($"Formato de bóveda v{header.FormatVersion} no soportado por esta versión.");
        var kek = Argon2idKdf.DeriveKey(password, header.Kdf);
        byte[]? dek = null;
        try
        {
            dek = AesGcmBox.Open(kek, header.WrappedKey, header.Aad());
            return new VaultKey(dek);
        }
        catch (VaultIntegrityException) { throw new WrongPasswordException(); }
        finally
        {
            CryptographicOperations.ZeroMemory(kek);
            if (dek != null) CryptographicOperations.ZeroMemory(dek);
        }
    }

    /// <summary>Re-wraps the same data key under a new password with fresh salt. Data items are not re-encrypted.</summary>
    public static VaultHeader Rewrap(VaultKey key, byte[] newPassword, KdfParameters? kdf = null)
        => Wrap(key.ExportForWrap(), newPassword, kdf ?? KdfParameters.CreateDefault());

    static VaultHeader Wrap(byte[] dek, byte[] password, KdfParameters kdf)
    {
        var header = new VaultHeader(VaultHeader.CurrentVersion, kdf, Array.Empty<byte>());
        var kek = Argon2idKdf.DeriveKey(password, kdf);
        try { return header with { WrappedKey = AesGcmBox.Seal(kek, dek, header.Aad()) }; }
        finally { CryptographicOperations.ZeroMemory(kek); }
    }
}
