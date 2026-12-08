namespace VMVault.Core.Model;

public sealed class Credential
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid? MachineId { get; set; }
    public string Title { get; set; } = "";
    public string Username { get; set; } = "";
    public string? Domain { get; set; }
    public AccountType AccountType { get; set; } = AccountType.LocalUser;
    public string? Service { get; set; }
    public int? Port { get; set; }
    public string? Url { get; set; }
    public EncryptedField Password { get; set; } = EncryptedField.Empty;
    public EncryptedField PrivateNotes { get; set; } = EncryptedField.Empty;
    public bool Favorite { get; set; }
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
    public DateTime ModifiedUtc { get; set; } = DateTime.UtcNow;
    public DateTime? ExpiresUtc { get; set; }
    /// <summary>Previous passwords, still encrypted. Newest first.</summary>
    public List<PasswordHistoryEntry> History { get; set; } = new();
    /// <summary>SHA-256 of the password keyed with a vault-specific key (HMAC), used only to detect reuse locally.</summary>
    public string? PasswordFingerprint { get; set; }
    public int? PasswordStrength { get; set; }

    public string QualifiedUser => string.IsNullOrWhiteSpace(Domain) ? Username : $"{Domain}\\{Username}";
}

public sealed record PasswordHistoryEntry(EncryptedField Password, DateTime ChangedUtc);
