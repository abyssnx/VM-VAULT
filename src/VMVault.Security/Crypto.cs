using System.Security.Cryptography;
using Konscious.Security.Cryptography;

namespace VMVault.Security;

/// <summary>Argon2id parameters stored (unencrypted) in the vault header.</summary>
public sealed record KdfParameters(byte[] Salt, int MemoryKiB, int Iterations, int Parallelism)
{
    // OWASP 2023+ guidance allows m=19 MiB,t=2; we use a stronger default suited to a desktop vault (~0.5-1 s).
    public static KdfParameters CreateDefault() => new(RandomNumberGenerator.GetBytes(32), 64 * 1024, 3, 4);

    public void Validate()
    {
        if (Salt.Length < 16) throw new VaultFormatException("Salt Argon2id demasiado corto.");
        if (MemoryKiB < 8 * 1024 || MemoryKiB > 4 * 1024 * 1024) throw new VaultFormatException("Parámetro de memoria Argon2id fuera de rango.");
        if (Iterations < 1 || Iterations > 100) throw new VaultFormatException("Iteraciones Argon2id fuera de rango.");
        if (Parallelism < 1 || Parallelism > 64) throw new VaultFormatException("Paralelismo Argon2id fuera de rango.");
    }
}

public static class Argon2idKdf
{
    public const int KeySize = 32;

    /// <summary>Derives a 256-bit key. Caller owns (and must zero) both password and result.</summary>
    public static byte[] DeriveKey(byte[] password, KdfParameters p)
    {
        p.Validate();
        using var argon = new Argon2id(password)
        {
            Salt = p.Salt,
            MemorySize = p.MemoryKiB,
            Iterations = p.Iterations,
            DegreeOfParallelism = p.Parallelism,
        };
        return argon.GetBytes(KeySize);
    }
}

/// <summary>AES-256-GCM with random 96-bit nonce. Blob = nonce | ciphertext | tag.</summary>
public static class AesGcmBox
{
    public const int NonceSize = 12, TagSize = 16;

    public static byte[] Seal(ReadOnlySpan<byte> key, ReadOnlySpan<byte> plaintext, ReadOnlySpan<byte> aad)
    {
        var blob = new byte[NonceSize + plaintext.Length + TagSize];
        var nonce = blob.AsSpan(0, NonceSize);
        RandomNumberGenerator.Fill(nonce);
        using var gcm = new AesGcm(key, TagSize);
        gcm.Encrypt(nonce, plaintext, blob.AsSpan(NonceSize, plaintext.Length), blob.AsSpan(NonceSize + plaintext.Length), aad);
        return blob;
    }

    /// <summary>Throws <see cref="VaultIntegrityException"/> if the blob was altered or the key is wrong.</summary>
    public static byte[] Open(ReadOnlySpan<byte> key, ReadOnlySpan<byte> blob, ReadOnlySpan<byte> aad)
    {
        if (blob.Length < NonceSize + TagSize) throw new VaultIntegrityException("Bloque cifrado truncado.");
        int len = blob.Length - NonceSize - TagSize;
        var plain = new byte[len];
        try
        {
            using var gcm = new AesGcm(key, TagSize);
            gcm.Decrypt(blob[..NonceSize], blob.Slice(NonceSize, len), blob[(NonceSize + len)..], plain, aad);
            return plain;
        }
        catch (AuthenticationTagMismatchException)
        {
            CryptographicOperations.ZeroMemory(plain);
            throw new VaultIntegrityException("La verificación de integridad ha fallado.");
        }
    }
}

public class VaultException(string message) : Exception(message);
public sealed class WrongPasswordException() : VaultException("Contraseña maestra incorrecta.");
public sealed class VaultIntegrityException(string message) : VaultException(message);
public sealed class VaultFormatException(string message) : VaultException(message);
public sealed class VaultLockedException() : VaultException("La bóveda está bloqueada.");
