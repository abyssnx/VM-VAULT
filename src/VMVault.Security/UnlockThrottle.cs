namespace VMVault.Security;

/// <summary>
/// Progressive delay after failed master-password attempts (UI-level brake; Argon2id is the real cost for offline attacks).
/// After <see cref="FreeAttempts"/> failures the wait doubles per failure, capped at <see cref="MaxDelay"/>.
/// </summary>
public sealed class UnlockThrottle(Func<DateTime>? clock = null)
{
    public const int FreeAttempts = 3;
    public static readonly TimeSpan MaxDelay = TimeSpan.FromSeconds(30);

    readonly Func<DateTime> _now = clock ?? (() => DateTime.UtcNow);
    DateTime _blockedUntil = DateTime.MinValue;

    public int Failures { get; private set; }

    public TimeSpan Remaining
    {
        get { var r = _blockedUntil - _now(); return r > TimeSpan.Zero ? r : TimeSpan.Zero; }
    }

    public void RegisterFailure()
    {
        Failures++;
        if (Failures < FreeAttempts) return;
        var secs = Math.Min(Math.Pow(2, Failures - FreeAttempts), MaxDelay.TotalSeconds);
        _blockedUntil = _now() + TimeSpan.FromSeconds(secs);
    }

    public void RegisterSuccess() { Failures = 0; _blockedUntil = DateTime.MinValue; }
}
