namespace VMVault.Core.Model;

/// <summary>
/// A secret kept encrypted even in memory while the vault is unlocked.
/// Blob layout: nonce(12) | ciphertext | tag(16), AES-256-GCM with the vault data key.
/// Decrypt only on demand (copy / reveal) through IVaultSession.
/// </summary>
public sealed record EncryptedField(byte[] Blob)
{
    public static readonly EncryptedField Empty = new(Array.Empty<byte>());
    public bool IsEmpty => Blob.Length == 0;
}
