using VMVault.Core.Model;

namespace VMVault.Tests;

public class HealthTests
{
    static readonly DateTime Now = new(2026, 12, 9, 12, 0, 0, DateTimeKind.Utc);
    static Credential C(int strength = 4, string? fp = null, DateTime? expires = null, bool empty = false, DateTime? created = null) => new()
    {
        Password = empty ? EncryptedField.Empty : new EncryptedField([1, 2, 3]),
        PasswordStrength = strength, PasswordFingerprint = fp, ExpiresUtc = expires, CreatedUtc = created ?? Now.AddDays(-10),
    };

    [Fact]
    public void ClassifiesEachProblem()
    {
        var weak = C(strength: 1); var r1 = C(fp: "x"); var r2 = C(fp: "x");
        var expired = C(expires: Now.AddDays(-1)); var soon = C(expires: Now.AddDays(5)); var empty = C(empty: true);
        var old = C(created: Now.AddDays(-400)); var fine = C(fp: "y");
        var all = new[] { weak, r1, r2, expired, soon, empty, old, fine };

        Assert.Equal([HealthIssue.Weak], VaultHealth.IssuesOf(weak, all, Now));
        Assert.Equal([HealthIssue.Reused], VaultHealth.IssuesOf(r1, all, Now));
        Assert.Equal([HealthIssue.Expired], VaultHealth.IssuesOf(expired, all, Now));
        Assert.Equal([HealthIssue.ExpiringSoon], VaultHealth.IssuesOf(soon, all, Now));
        Assert.Equal([HealthIssue.NoPassword], VaultHealth.IssuesOf(empty, all, Now));
        Assert.Equal([HealthIssue.Old], VaultHealth.IssuesOf(old, all, Now));
        Assert.Empty(VaultHealth.IssuesOf(fine, all, Now));

        var r = VaultHealth.Analyze(all, Now);
        Assert.Equal(2, r.Counts[HealthIssue.Reused]);
        Assert.Equal(3, r.Healthy); // soon, old and fine: reminders are not failures
        Assert.Equal(38, r.Score);
    }

    [Fact]
    public void RecentPasswordChangeIsNotOld()
    {
        var c = C(created: Now.AddDays(-800));
        c.History.Add(new PasswordHistoryEntry(new EncryptedField([9]), Now.AddDays(-20)));
        Assert.Empty(VaultHealth.IssuesOf(c, [c], Now));
        Assert.Equal(100, VaultHealth.Analyze([], Now).Score);
    }
}
