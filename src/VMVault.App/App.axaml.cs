using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Platform;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using VMVault.App.Views;
using VMVault.Core.Abstractions;
using VMVault.Hypervisors;
using VMVault.Presentation.Platform;
using VMVault.Presentation.Services;
using VMVault.Presentation.ViewModels;

namespace VMVault.App;

public partial class App : Application
{
    public static IServiceProvider Services { get; private set; } = null!;
    /// <summary>True when a notification-area icon was created (close/minimise may hide the window).</summary>
    public static bool HasTray { get; private set; }
    public static bool Exiting { get; private set; }

    IClassicDesktopStyleApplicationLifetime _desktop = null!;
    TrayIcon? _tray;
    MainWindow? _main;
    UnlockWindow? _pendingUnlock;

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
        DataTemplates.AddRange(new Pages()); // page views, one DataTemplate per page view model
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime desktop) return;
        _desktop = desktop;
        Dispatcher.UIThread.UnhandledException += OnUnhandled;

        Services = ConfigureServices();
        var settings = Services.GetRequiredService<SettingsService>();
        Services.GetRequiredService<IAppearanceHost>().ApplyTheme(settings.Current.Theme);

        var vault = Services.GetRequiredService<VaultService>();
        Services.GetRequiredService<AutoLockService>();
        var clipboard = Services.GetRequiredService<ClipboardService>();
        vault.Locked += () =>
        {
            _ = clipboard.ClearIfOursAsync();
            // Editors and dialogs may hold decrypted values: close them before showing the lock screen.
            foreach (var w in desktop.Windows.ToList())
                if (w is not MainWindow and not UnlockWindow) w.Close();
            ShowUnlock();
        };

        CreateTray(vault);
        Program.ListenForOtherInstances(() => Dispatcher.UIThread.Post(ShowMain));

        bool minimized = (desktop.Args ?? []).Contains("--minimized") || settings.Current.StartMinimized;
        ShowUnlock(startHidden: minimized && settings.Current.MinimizeToTray && HasTray);
        base.OnFrameworkInitializationCompleted();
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
        s.AddSingleton<IUiScheduler, AvaloniaScheduler>();
        s.AddSingleton<IDialogService, DialogService>();
        s.AddSingleton<IAppearanceHost, AppearanceHost>();
        s.AddSingleton<IPlatformInfo, PlatformInfo>();
        s.AddSingleton<IProcessRunner, ProcessRunner>();
        s.AddSingleton<Func<HypervisorOptions>>(sp => () => sp.GetRequiredService<SettingsService>().Current.ToHypervisorOptions());

        if (OperatingSystem.IsWindows())
            AddWindowsPlatform(s);
        else
            AddUnixPlatform(s);

        s.AddSingleton<InventoryService>();
        s.AddSingleton<MainViewModel>();
        return s.BuildServiceProvider();
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    static void AddWindowsPlatform(ServiceCollection s)
    {
        s.AddSingleton<IClipboardBackend>(_ => new WindowsClipboard(ClipboardOwner));
        s.AddSingleton<IIdleMonitor, WindowsIdleMonitor>();
        s.AddSingleton<ISessionLockMonitor, WindowsSessionLockMonitor>();
        s.AddSingleton<IAutoStart, WindowsAutoStart>();
        s.AddSingleton<IConnectionLauncher, WindowsConnectionLauncher>();
        s.AddSingleton<IHypervisorProvider, VirtualBoxProvider>();
        s.AddSingleton<IHypervisorProvider, VmwareProvider>();
        s.AddSingleton<IHypervisorProvider, HyperVProvider>();
        s.AddSingleton<IHypervisorProvider, WslProvider>();
        s.AddSingleton<IHypervisorProvider, DockerProvider>();
    }

    static void AddUnixPlatform(ServiceCollection s)
    {
        s.AddSingleton<IClipboardBackend, AvaloniaClipboard>();
        s.AddSingleton<IIdleMonitor, AppInputIdleMonitor>();
        s.AddSingleton<ISessionLockMonitor, NoSessionLockMonitor>();
        s.AddSingleton<IAutoStart, NoAutoStart>();
        s.AddSingleton<IConnectionLauncher, UnixConnectionLauncher>();
        s.AddSingleton<IHypervisorProvider, VirtualBoxProvider>();
        s.AddSingleton<IHypervisorProvider, VmwareProvider>();
        s.AddSingleton<IHypervisorProvider, DockerProvider>();
    }

    /// <summary>Win32 clipboard access needs a window handle of this process.</summary>
    static IntPtr ClipboardOwner() =>
        (OpenWindows.Owner ?? OpenWindows.All.FirstOrDefault())?.TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;

    void CreateTray(VaultService vault)
    {
        try
        {
            var menu = new NativeMenu();
            void Add(string header, Action a) { var i = new NativeMenuItem(header); i.Click += (_, _) => a(); menu.Items.Add(i); }
            Add("Abrir VM Vault", ShowMain);
            Add("Bloquear bóveda", vault.Lock);
            menu.Items.Add(new NativeMenuItemSeparator());
            Add("Salir", ExitApp);
            _tray = new TrayIcon
            {
                ToolTipText = "VM Vault",
                Icon = new WindowIcon(AssetLoader.Open(new Uri("avares://VMVault/Assets/vmvault-32.png"))),
                Menu = menu,
                IsVisible = true,
            };
            _tray.Clicked += (_, _) => ShowMain();
            TrayIcon.SetIcons(this, [_tray]);
            HasTray = true;
        }
        catch (Exception ex) when (ex is PlatformNotSupportedException or InvalidOperationException)
        {
            HasTray = false; // no notification area (some Linux desktops): the window is never hidden to the tray
        }
    }

    void ShowUnlock(bool startHidden = false)
    {
        _main?.HideForLock();
        var vault = Services.GetRequiredService<VaultService>();
        var win = new UnlockWindow(vault);
        win.Unlocked += ShowMain;
        if (startHidden) { _pendingUnlock = win; return; }
        win.Show();
        win.Activate();
    }

    void ShowMain()
    {
        var vault = Services.GetRequiredService<VaultService>();
        if (!vault.IsUnlocked)
        {
            var open = _desktop.Windows.OfType<UnlockWindow>().FirstOrDefault() ?? _pendingUnlock;
            _pendingUnlock = null;
            if (open is null) { ShowUnlock(); return; }
            open.Show(); open.WindowState = WindowState.Normal; open.Activate();
            return;
        }
        if (_main is null)
        {
            _main = new MainWindow(Services.GetRequiredService<MainViewModel>(), Services.GetRequiredService<SettingsService>());
            _main.Closed += (_, _) => _main = null;
            _desktop.MainWindow = _main;
        }
        _main.ShowFromTray();
        if (!Services.GetRequiredService<SettingsService>().Current.PersonalizationDone)
            Dispatcher.UIThread.Post(() => _ = PersonalizeWindow.ShowForAsync(Services.GetRequiredService<MainViewModel>()), DispatcherPriority.ApplicationIdle);
    }

    public async void ExitApp()
    {
        if (Exiting) return;
        Exiting = true;
        try { await Services.GetRequiredService<ClipboardService>().ClearIfOursAsync().WaitAsync(TimeSpan.FromSeconds(2)); }
        catch (TimeoutException) { }
        Services.GetService<VaultService>()?.Lock();
        if (_tray is not null) _tray.IsVisible = false;
        _desktop.Shutdown();
    }

    /// <summary>Last-resort handler: shows only the exception type and message (never record contents).</summary>
    void OnUnhandled(object? sender, DispatcherUnhandledExceptionEventArgs e)
    {
        e.Handled = true;
        _ = Services.GetRequiredService<IDialogService>().AlertAsync("VM Vault", $"Se ha producido un error inesperado:\n{e.Exception.GetType().Name}: {e.Exception.Message}", error: true);
    }
}
