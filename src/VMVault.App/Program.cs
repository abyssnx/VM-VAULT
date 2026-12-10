using System.IO.Pipes;
using Avalonia;

namespace VMVault.App;

static class Program
{
    const string PipeName = "VMVault.SingleInstance";
    static IDisposable? _instanceLock;

    [STAThread]
    public static int Main(string[] args)
    {
        // One instance per user: a second launch asks the running one to show its window and exits.
        _instanceLock = TryAcquireInstanceLock();
        if (_instanceLock is null)
        {
            SignalExistingInstance();
            return 0;
        }
        if (OperatingSystem.IsWindows()) WindowsShell.SetAppUserModelId();
        try { return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args, Avalonia.Controls.ShutdownMode.OnExplicitShutdown); }
        finally { _instanceLock.Dispose(); }
    }

    /// <summary>
    /// Windows: a session-local named mutex. Elsewhere .NET named mutexes are not reliable across
    /// processes, so an exclusive lock on a per-user file (flock) is used; the OS releases it if the process dies.
    /// </summary>
    static IDisposable? TryAcquireInstanceLock()
    {
        if (OperatingSystem.IsWindows())
        {
            var m = new Mutex(true, @"Local\VMVault.SingleInstance", out bool first);
            if (first) return m;
            m.Dispose();
            return null;
        }
        var dir = Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR");
        if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) dir = Path.GetTempPath();
        var path = Path.Combine(dir, $"vmvault-{Environment.UserName}.lock");
        try
        {
            var fs = new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            return fs;
        }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; } // someone else's file at that path: refuse rather than share it
    }

    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>().UsePlatformDetect().WithInterFont();

    static void SignalExistingInstance()
    {
        try { using var c = new NamedPipeClientStream(".", PipeName, PipeDirection.Out, PipeOptions.CurrentUserOnly); c.Connect(1000); c.WriteByte(1); }
        catch (Exception ex) when (ex is IOException or TimeoutException or UnauthorizedAccessException) { }
    }

    /// <summary>Calls <paramref name="show"/> whenever another instance is started.</summary>
    public static void ListenForOtherInstances(Action show)
    {
        var t = new Thread(() =>
        {
            while (true)
            {
                try
                {
                    using var s = new NamedPipeServerStream(PipeName, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.CurrentUserOnly);
                    s.WaitForConnection();
                    show();
                }
                catch (IOException) { Thread.Sleep(500); }
                catch (ObjectDisposedException) { return; }
            }
        }) { IsBackground = true, Name = "single-instance" };
        t.Start();
    }
}
