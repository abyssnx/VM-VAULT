using VMVault.Presentation.Platform;
using VMVault.Presentation.Services;

namespace VMVault.Tests;

/// <summary>UI-agnostic services, tested with in-memory fakes (no real clipboard, no UI thread).</summary>
public class PresentationTests : IDisposable
{
    readonly string _dir = Path.Combine(Path.GetTempPath(), "vmvault-tests-" + Guid.NewGuid().ToString("N"));
    public void Dispose() { try { Directory.Delete(_dir, true); } catch (IOException) { } }

    sealed class FakeClipboard : IClipboardBackend
    {
        public string? Text;
        public bool LastSensitive;
        int _seq;
        public Task<object?> SetTextAsync(string text, bool sensitive) { Text = text; LastSensitive = sensitive; return Task.FromResult<object?>(++_seq); }
        public Task<bool> StillOursAsync(object token) => Task.FromResult((int)token == _seq);
        public Task ClearAsync() { Text = null; _seq++; return Task.CompletedTask; }
        public void UserCopies(string text) { Text = text; _seq++; }
    }

    sealed class ManualScheduler : IUiScheduler
    {
        public readonly List<(TimeSpan Delay, Action Action, Cancel Handle)> Pending = [];
        public sealed class Cancel : IDisposable { public bool Disposed; public void Dispose() => Disposed = true; }
        public IDisposable Delay(TimeSpan delay, Action action) { var c = new Cancel(); Pending.Add((delay, action, c)); return c; }
        public IDisposable Every(TimeSpan interval, Action action) => new Cancel();
        public void Post(Action action) => action();
        public void RunDue() { foreach (var p in Pending.ToList()) if (!p.Handle.Disposed) p.Action(); Pending.Clear(); }
    }

    (ClipboardService Svc, FakeClipboard Clip, ManualScheduler Sched) Make()
    {
        var settings = new SettingsService(new AppPaths(_dir));
        var clip = new FakeClipboard();
        var sched = new ManualScheduler();
        return (new ClipboardService(settings, clip, sched), clip, sched);
    }

    static async Task Settle() { for (int i = 0; i < 5; i++) await Task.Yield(); }

    [Fact]
    public async Task CopySecret_ClearsSourceArray_AndSchedulesClear()
    {
        var (svc, clip, sched) = Make();
        var secret = "S3cr3t!-pass".ToCharArray();
        await svc.CopySecretAsync(secret, "Contraseña");
        Assert.All(secret, c => Assert.Equal('\0', c));
        Assert.Equal("S3cr3t!-pass", clip.Text);
        Assert.True(clip.LastSensitive);
        Assert.Single(sched.Pending);

        sched.RunDue();
        await Settle();
        Assert.Null(clip.Text);
    }

    [Fact]
    public async Task ScheduledClear_KeepsLaterUserCopy()
    {
        var (svc, clip, sched) = Make();
        await svc.CopySecretAsync("abc123XYZ!".ToCharArray(), "Contraseña");
        clip.UserCopies("texto del usuario");
        sched.RunDue();
        await Settle();
        Assert.Equal("texto del usuario", clip.Text);
    }

    [Fact]
    public async Task ClearOnLock_ClearsOurCopy_AndIsIdempotent()
    {
        var (svc, clip, _) = Make();
        await svc.CopySecretAsync("abc123XYZ!".ToCharArray(), "Contraseña");
        await svc.ClearIfOursAsync();
        Assert.Null(clip.Text);
        clip.UserCopies("otra cosa");
        await svc.ClearIfOursAsync();
        Assert.Equal("otra cosa", clip.Text);
    }

    [Fact]
    public async Task CopyText_IsNotSensitive_AndNotCleared()
    {
        var (svc, clip, sched) = Make();
        string? notice = null;
        svc.Notice += n => notice = n;
        await svc.CopyTextAsync("admin", "Usuario");
        Assert.False(clip.LastSensitive);
        Assert.Empty(sched.Pending);
        Assert.Equal("Usuario en el portapapeles.", notice);
    }

    [Theory]
    [InlineData("-oProxyCommand=calc")]
    [InlineData("host;rm -rf /")]
    [InlineData("a b")]
    [InlineData("")]
    [InlineData("$(whoami)")]
    public void ValidateHost_RejectsOptionsAndShellText(string host) =>
        Assert.Throws<InvalidOperationException>(() => ConnectionGuards.ValidateHost(host));

    [Theory]
    [InlineData("10.0.0.5")]
    [InlineData("dc01.lab.local")]
    [InlineData("fe80::1")]
    public void ValidateHost_AcceptsHostsAndIps(string host) => ConnectionGuards.ValidateHost(host);

    [Fact]
    public void SshTarget_RejectsOptionLikeOrControlUser()
    {
        Assert.Equal("root@10.0.0.5", ConnectionGuards.SshTarget("10.0.0.5", "root"));
        Assert.Equal("10.0.0.5", ConnectionGuards.SshTarget("10.0.0.5", null));
        Assert.Throws<InvalidOperationException>(() => ConnectionGuards.SshTarget("10.0.0.5", "-oProxyCommand=x"));
        Assert.Throws<InvalidOperationException>(() => ConnectionGuards.SshTarget("10.0.0.5", "root\nx"));
    }

    [Theory]
    [InlineData("x; new-tab cmd")]
    [InlineData("x;calc")]
    [InlineData("a b")]
    [InlineData("\"root\"")]
    [InlineData("root`whoami`")]
    public void SshTarget_RejectsWindowsTerminalSeparatorsAndQuotes(string user) =>
        Assert.Throws<InvalidOperationException>(() => ConnectionGuards.SshTarget("10.0.0.5", user));

    [Theory]
    [InlineData("LAB\\administrador", "LAB\\administrador@dc01")]
    [InlineData("svc_backup$", "svc_backup$@dc01")]
    [InlineData("ana.garcia@lab.local", "ana.garcia@lab.local@dc01")]
    public void SshTarget_AcceptsDomainAndServiceAccounts(string user, string expected) =>
        Assert.Equal(expected, ConnectionGuards.SshTarget("dc01", user));

    [Theory]
    [InlineData("file:///etc/passwd")]
    [InlineData("javascript:alert(1)")]
    [InlineData("ms-settings:")]
    [InlineData("no es url")]
    public void WebUri_OnlyHttpAndHttps(string url) =>
        Assert.Throws<InvalidOperationException>(() => ConnectionGuards.WebUri(url));

    [Fact]
    public void WebUri_AcceptsHttps() => Assert.Equal("https://10.0.0.5:8443/", ConnectionGuards.WebUri("https://10.0.0.5:8443").AbsoluteUri);

    [Fact]
    public void FolderOf_PathWithSpaces()
    {
        var sub = Path.Combine(_dir, "Mis máquinas", "Kali Lab");
        Directory.CreateDirectory(sub);
        var vmx = Path.Combine(sub, "Kali Lab.vmx");
        File.WriteAllText(vmx, "");
        Assert.Equal(sub, ConnectionGuards.FolderOf(vmx));
        Assert.Throws<InvalidOperationException>(() => ConnectionGuards.FolderOf(Path.Combine(_dir, "no existe")));
    }
}

public class AppPathsTests
{
    [Fact]
    public void DataDir_IsPrivateOnUnix()
    {
        if (OperatingSystem.IsWindows()) return; // Windows: the profile ACL applies
        var dir = Path.Combine(Path.GetTempPath(), "vmvault-tests-" + Guid.NewGuid().ToString("N"), "Data");
        try
        {
            var paths = new AppPaths(dir);
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute, File.GetUnixFileMode(paths.DataDir));
        }
        finally { Directory.Delete(Path.GetDirectoryName(dir)!, true); }
    }
}
