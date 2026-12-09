namespace VMVault.Core.Model;

/// <summary>Credential problems the health report counts. Each maps to a filter of the Credenciales page.</summary>
public enum HealthIssue { Weak, Reused, Expired, ExpiringSoon, NoPassword, Old }

/// <summary>
/// Local, offline health report over the stored credentials. Uses only metadata that is already kept
/// (strength level, keyed fingerprint, dates): no password is decrypted to build it.
/// </summary>
public static class VaultHealth
{
    public static readonly TimeSpan ExpiringWindow = TimeSpan.FromDays(14);
    public static readonly TimeSpan OldAfter = TimeSpan.FromDays(365);
    /// <summary>StrengthLevel.Weak in VMVault.Security (Core does not reference it).</summary>
    public const int WeakLevel = 1;

    public static IEnumerable<HealthIssue> IssuesOf(Credential c, IReadOnlyCollection<Credential> all, DateTime nowUtc)
    {
        if (c.Password.IsEmpty) { yield return HealthIssue.NoPassword; yield break; }
        if (c.PasswordStrength is <= WeakLevel) yield return HealthIssue.Weak;
        if (c.PasswordFingerprint is { } fp && all.Any(x => x != c && x.PasswordFingerprint == fp)) yield return HealthIssue.Reused;
        if (c.ExpiresUtc is { } e)
        {
            if (e < nowUtc) yield return HealthIssue.Expired;
            else if (e - nowUtc <= ExpiringWindow) yield return HealthIssue.ExpiringSoon;
        }
        var changed = c.History.Count > 0 ? c.History.Max(h => h.ChangedUtc) : c.CreatedUtc;
        if (nowUtc - changed > OldAfter) yield return HealthIssue.Old;
    }

    public sealed record Report(int Total, int Healthy, IReadOnlyDictionary<HealthIssue, int> Counts)
    {
        /// <summary>Share of credentials without problems, 0–100 (100 for an empty vault).</summary>
        public int Score => Total == 0 ? 100 : (int)Math.Round(100.0 * Healthy / Total);
    }

    public static Report Analyze(IReadOnlyCollection<Credential> all, DateTime nowUtc)
    {
        var counts = Enum.GetValues<HealthIssue>().ToDictionary(i => i, _ => 0);
        int healthy = 0;
        foreach (var c in all)
        {
            var issues = IssuesOf(c, all, nowUtc).ToList();
            foreach (var i in issues) counts[i]++;
            // «Antigua» and «Caduca pronto» are reminders, not failures
            if (!issues.Any(i => i is not (HealthIssue.Old or HealthIssue.ExpiringSoon))) healthy++;
        }
        return new(all.Count, healthy, counts);
    }
}
