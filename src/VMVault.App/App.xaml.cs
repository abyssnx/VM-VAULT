using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Extensions.DependencyInjection;
using VMVault.App.Services;
using VMVault.App.ViewModels;
using VMVault.App.Views;
using VMVault.Core.Abstractions;
using VMVault.Hypervisors;

namespace VMVault.App;

public partial class App : Application
{
    public const string AppUserModelId = "Ares.VMVault";
    const string PipeName = "VMVault.SingleInstance";

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SetCurrentProcessExplicitAppUserModelID(string appID);

    Mutex? _mutex;
    public static IServiceProvider Services { get; private set; } = null!;
    TrayIcon? _tray;
    MainWindow? _main;

    protected override void OnStartup(StartupEventArgs e)
    {
        _mutex = new Mutex(true, @"Local\VMVault.SingleInstance", out bool first);
        if (!first)
        {
            SignalExistingInstance();
            Shutdown();
            return;
        }
        SetCurrentProcessExplicitAppUserModelID(AppUserModelId);
        DispatcherUnhandledException += OnUnhandled;
        base.OnStartup(e);

        Services = ConfigureServices();
        var settings = Services.GetRequiredService<SettingsService>();
        ApplyTheme(settings.Current.Theme);

        var vault = Services.GetRequiredService<VaultService>();
        Services.GetRequiredService<AutoLockService>();
        var clipboard = Services.GetRequiredService<ClipboardService>();
        vault.Locked += () =>
        {
            clipboard.ClearIfOurs();
            // Editors and dialogs may hold decrypted values: close them before showing the lock screen.
            foreach (var w in Windows.OfType<Window>().ToList())
                if (w is not VMVault.App.MainWindow and not UnlockWindow) w.Close();
            ShowUnlock();
        };

        _tray = new TrayIcon(ShowMain, () => vault.Lock(), ExitApp);
        ListenForOtherInstances();

        bool minimized = e.Args.Contains("--minimized") || settings.Current.StartMinimized;
        ShowUnlock(startHidden: minimized && settings.Current.MinimizeToTray);
    }

    static IServiceProvider ConfigureServices()
    {
        var s = new ServiceCollection();
        s.AddSingleton<AppPaths>();
        s.AddSingleton<SettingsService>();
        s.AddSingleton<VaultService>();
        s.AddSingleton<ClipboardService>();
        s.AddSingleton<AutoLockService>();
        s.AddSingleton<BackupService>();
        s.AddSingleton<IProcessRunner, ProcessRunner>();
        s.AddSingleton<Func<HypervisorOptions>>(sp => () => sp.GetRequiredService<SettingsService>().Current.ToHypervisorOptions());
        s.AddSingleton<IHypervisorProvider, VirtualBoxProvider>();
        s.AddSingleton<IHypervisorProvider, VmwareProvider>();
        s.AddSingleton<IHypervisorProvider, HyperVProvider>();
        s.AddSingleton<IHypervisorProvider, WslProvider>();
        s.AddSingleton<IHypervisorProvider, DockerProvider>();
        s.AddSingleton<InventoryService>();
        s.AddSingleton<MainViewModel>();
        return s.BuildServiceProvider();
    }

    public static void ApplyTheme(string theme)
    {
        var app = Current;
        bool light = theme == "Light";
        app.ThemeMode = light ? ThemeMode.Light : ThemeMode.Dark;
        var dicts = app.Resources.MergedDictionaries;
        var palette = dicts.FirstOrDefault(d => d.Source?.OriginalString is "Themes/Dark.xaml" or "Themes/Light.xaml");
        var next = new ResourceDictionary { Source = new Uri(light ? "Themes/Light.xaml" : "Themes/Dark.xaml", UriKind.Relative) };
        if (palette != null) dicts[dicts.IndexOf(palette)] = next; else dicts.Add(next);
        ApplyAppearance();
    }

    static ResourceDictionary? _accentDict, _densityDict;

    /// <summary>Applies accent and density from the settings (theme-dependent, so also re-run after a theme change).</summary>
    public static void ApplyAppearance()
    {
        var s = Services.GetRequiredService<SettingsService>().Current;
        var dicts = Current.Resources.MergedDictionaries;
        if (_accentDict != null) dicts.Remove(_accentDict);
        if (_densityDict != null) dicts.Remove(_densityDict);
        dicts.Add(_accentDict = Appearance.BuildAccent(s.Accent, s.Theme == "Light"));
        dicts.Add(_densityDict = Appearance.BuildDensity(s.Density));
    }

    void ShowUnlock(bool startHidden = false)
    {
        _main?.HideForLock();
        var vault = Services.GetRequiredService<VaultService>();
        var win = new UnlockWindow(vault);
        win.Unlocked += ShowMain;
        if (startHidden) { _tray!.Notify("VM Vault está en el área de notificación."); _pendingUnlock = win; return; }
        win.Show();
        win.Activate();
    }

    UnlockWindow? _pendingUnlock;

    void ShowMain()
    {
        var vault = Services.GetRequiredService<VaultService>();
        if (!vault.IsUnlocked)
        {
            var open = Windows.OfType<UnlockWindow>().FirstOrDefault() ?? _pendingUnlock;
            _pendingUnlock = null;
            if (open is null) { ShowUnlock(); return; }
            open.Show(); open.WindowState = WindowState.Normal; open.Activate();
            return;
        }
        if (_main is null)
        {
            _main = new MainWindow(Services.GetRequiredService<MainViewModel>(), Services.GetRequiredService<SettingsService>());
            _main.Closed += (_, _) => _main = null;
        }
        _main.ShowFromTray();
        if (!Services.GetRequiredService<SettingsService>().Current.PersonalizationDone)
            Dispatcher.BeginInvoke(() => PersonalizeWindow.ShowFor(Services.GetRequiredService<MainViewModel>()), DispatcherPriority.ApplicationIdle);
    }

    public void ExitApp()
    {
        Services.GetService<ClipboardService>()?.ClearIfOurs();
        Services.GetService<VaultService>()?.Lock();
        _tray?.Dispose();
        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _tray?.Dispose();
        _mutex?.Dispose();
        base.OnExit(e);
    }

    void SignalExistingInstance()
    {
        try { using var c = new NamedPipeClientStream(".", PipeName, PipeDirection.Out); c.Connect(1000); c.WriteByte(1); }
        catch (Exception ex) when (ex is IOException or TimeoutException) { }
    }

    void ListenForOtherInstances()
    {
        var t = new Thread(() =>
        {
            while (true)
            {
                try
                {
                    using var s = new NamedPipeServerStream(PipeName, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.CurrentUserOnly);
                    s.WaitForConnection();
                    Dispatcher.Invoke(ShowMain);
                }
                catch (IOException) { Thread.Sleep(500); }
                catch (TaskCanceledException) { return; }
            }
        }) { IsBackground = true, Name = "single-instance" };
        t.Start();
    }

    /// <summary>Last-resort handler: shows only the exception type and message (never record contents).</summary>
    void OnUnhandled(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        MessageBox.Show($"Se ha producido un error inesperado:\n{e.Exception.GetType().Name}: {e.Exception.Message}", "VM Vault", MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true;
    }
}
