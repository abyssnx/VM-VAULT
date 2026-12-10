using System.Collections.ObjectModel;
using VMVault.Presentation.Platform;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using VMVault.Presentation.Services;
using VMVault.Core.Model;

namespace VMVault.Presentation.ViewModels;

public enum NavPage { Dashboard, AllMachines, VMware, VirtualBox, HyperV, Wsl, Docker, Manual, Servers, Credentials, Favorites, Categories, Backups, Settings }

public sealed record NavItem(NavPage Page, string Glyph, string Title, bool SectionStart = false)
{
    /// <summary>Pages the user may hide from the sidebar (Inicio, Todas las máquinas and Configuración always stay).</summary>
    public bool CanHide => Page is not (NavPage.Dashboard or NavPage.AllMachines or NavPage.Settings) && Hypervisor is null;
    /// <summary>Set for the per-hypervisor pages, which follow the module switch instead of the sidebar toggle.</summary>
    public HypervisorKind? Hypervisor => Page switch
    {
        NavPage.VMware => HypervisorKind.VMware, NavPage.VirtualBox => HypervisorKind.VirtualBox, NavPage.HyperV => HypervisorKind.HyperV,
        NavPage.Wsl => HypervisorKind.Wsl, NavPage.Docker => HypervisorKind.Docker, _ => null,
    };
}

public sealed partial class MainViewModel : ObservableObject
{
    public VaultService Vault { get; }
    public InventoryService Inventory { get; }
    public ClipboardService Clipboard { get; }
    public SettingsService Settings { get; }
    public BackupService Backups { get; }
    public AppPaths Paths { get; }
    public IDialogService Dialogs { get; }
    public IUiScheduler Scheduler { get; }
    public IAppearanceHost Appearance { get; }
    public IConnectionLauncher Connections { get; }
    public IAutoStart AutoStart { get; }
    public IPlatformInfo Platform { get; }
    public IIdleMonitor Idle { get; }
    public ISessionLockMonitor SessionLock { get; }
    ProxmoxService? _proxmox;
    /// <summary>Read-only Proxmox VE inventory (created on first use; no extra registration needed).</summary>
    public ProxmoxService Proxmox => _proxmox ??= new ProxmoxService(Vault);

    public IReadOnlyList<NavItem> Nav { get; } =
    [
        new(NavPage.Dashboard, "", "Inicio"),
        new(NavPage.AllMachines, "", "Todas las máquinas", true),
        new(NavPage.VMware, "", "VMware"),
        new(NavPage.VirtualBox, "", "VirtualBox"),
        new(NavPage.HyperV, "", "Hyper-V"),
        new(NavPage.Wsl, "", "WSL"),
        new(NavPage.Docker, "", "Docker"),
        new(NavPage.Manual, "", "Máquinas manuales"),
        new(NavPage.Servers, "", "Servidores"),
        new(NavPage.Credentials, "", "Credenciales", true),
        new(NavPage.Favorites, "", "Favoritos"),
        new(NavPage.Categories, "", "Categorías"),
        new(NavPage.Backups, "", "Copias de seguridad", true),
        new(NavPage.Settings, "", "Configuración"),
    ];

    [ObservableProperty] NavPage _currentNav = NavPage.Dashboard;
    [ObservableProperty] object? _currentPage;
    [ObservableProperty] string _globalSearch = "";
    [ObservableProperty] string? _toast;
    [ObservableProperty] bool _busy;
    [ObservableProperty] string? _busyText;

    IDisposable? _toastTimer;
    readonly Stack<object> _back = new();

    public MainViewModel(VaultService vault, InventoryService inventory, ClipboardService clipboard, SettingsService settings, BackupService backups, AppPaths paths,
        IDialogService dialogs, IUiScheduler scheduler, IAppearanceHost appearance, IConnectionLauncher connections, IAutoStart autoStart, IPlatformInfo platform,
        IIdleMonitor idle, ISessionLockMonitor sessionLock)
    {
        Vault = vault; Inventory = inventory; Clipboard = clipboard; Settings = settings; Backups = backups; Paths = paths;
        Dialogs = dialogs; Scheduler = scheduler; Appearance = appearance; Connections = connections; AutoStart = autoStart; Platform = platform;
        Idle = idle; SessionLock = sessionLock;
        clipboard.Notice += Notify;
        vault.Unlocked += OnUnlocked;
        vault.Locked += () => { CurrentPage = null; _back.Clear(); };
        settings.Changed += ApplyLayout;
        ApplyLayout();
        if (vault.IsUnlocked) OnUnlocked(); // created after the first unlock
    }

    public void Notify(string msg)
    {
        Toast = msg;
        _toastTimer?.Dispose();
        _toastTimer = Scheduler.Delay(TimeSpan.FromSeconds(5), () => Toast = null);
    }

    public ObservableCollection<NavItem> VisibleNav { get; } = new();
    public double UiScale => Math.Clamp(Settings.Current.UiScale, 0.8, 1.5);

    /// <summary>Rebuilds the sidebar from the personalization settings; a hidden group's separator moves to its first visible item.</summary>
    void ApplyLayout()
    {
        var hidden = Settings.Current.HiddenNav;
        VisibleNav.Clear();
        bool pendingSeparator = false;
        foreach (var n in Nav)
        {
            pendingSeparator |= n.SectionStart;
            if (n.CanHide && hidden.Contains(n.Page.ToString())) continue;
            if (n.Hypervisor is { } k && !ShowsHypervisor(k)) continue;
            VisibleNav.Add(n with { SectionStart = pendingSeparator });
            pendingSeparator = false;
        }
        OnPropertyChanged(nameof(UiScale));
        OnPropertyChanged(nameof(CurrentNav)); // rebuilding the list cleared the sidebar selection
    }

    /// <summary>A hypervisor page shows when its module is on, unless detection found it missing and it has no stored machines.</summary>
    bool ShowsHypervisor(HypervisorKind k) =>
        Inventory.For(k) is not null && Inventory.IsEnabled(k) && (!Inventory.Status.TryGetValue(k, out var st) || st.Installed || Vault.Machines.Any(m => m.Hypervisor == k));

    public NavPage StartPage =>
        Enum.TryParse<NavPage>(Settings.Current.StartPage, out var p) && VisibleNav.Any(n => n.Page == p) ? p : NavPage.Dashboard;

    async void OnUnlocked()
    {
        Navigate(StartPage);
        try
        {
            if (await Backups.AutoBackupIfDueAsync() is { } file) Notify($"Copia automática creada: {System.IO.Path.GetFileName(file)}");
        }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException) { Notify($"No se pudo crear la copia automática: {ex.Message}"); }
        if (Settings.Current.RefreshInventoryOnUnlock) await RefreshInventory();
        else await Inventory.DetectAsync();
        ApplyLayout(); // hide pages of hypervisors that are not installed
    }

    partial void OnCurrentNavChanged(NavPage value) => Navigate(value);

    public void Navigate(NavPage page)
    {
        if (!Vault.IsUnlocked) return;
        _back.Clear();
        if (CurrentNav != page) { CurrentNav = page; return; } // re-enters through OnCurrentNavChanged
        CurrentPage = page switch
        {
            NavPage.Dashboard => new DashboardViewModel(this),
            NavPage.AllMachines => new MachinesViewModel(this, "Todas las máquinas", m => m.Hypervisor == HypervisorKind.Manual || m.IsRemoteGuest || (m.IsInventoried && Inventory.IsEnabled(m.Hypervisor))),
            NavPage.VMware => new MachinesViewModel(this, "VMware Workstation", m => m.Hypervisor == HypervisorKind.VMware),
            NavPage.VirtualBox => new MachinesViewModel(this, "Oracle VirtualBox", m => m.Hypervisor == HypervisorKind.VirtualBox),
            NavPage.HyperV => new MachinesViewModel(this, "Microsoft Hyper-V", m => m.Hypervisor == HypervisorKind.HyperV),
            NavPage.Wsl => new MachinesViewModel(this, "Distribuciones WSL", m => m.Hypervisor == HypervisorKind.Wsl),
            NavPage.Docker => new MachinesViewModel(this, "Contenedores Docker", m => m.Hypervisor == HypervisorKind.Docker),
            NavPage.Manual => new MachinesViewModel(this, "Máquinas manuales", m => m.Hypervisor == HypervisorKind.Manual, allowAdd: true),
            NavPage.Servers => new MachinesViewModel(this, "Servidores", m => m.IsServer, serverList: true),
            NavPage.Favorites => new MachinesViewModel(this, "Favoritos", m => m.Favorite || Vault.Credentials.Any(c => c.MachineId == m.Id && c.Favorite)),
            NavPage.Credentials => new CredentialsViewModel(this),
            NavPage.Categories => new CategoriesViewModel(this),
            NavPage.Backups => new BackupsViewModel(this),
            NavPage.Settings => new SettingsViewModel(this),
            _ => null,
        };
    }

    public void OpenMachine(Machine m)
    {
        if (CurrentPage != null) _back.Push(CurrentPage);
        CurrentPage = new MachineDetailViewModel(this, m);
    }

    public void ShowCategory(Category c)
    {
        if (CurrentPage != null) _back.Push(CurrentPage);
        var ids = DescendantIds(c.Id);
        CurrentPage = new MachinesViewModel(this, c.Name, m => m.CategoryId is { } id && ids.Contains(id), allowAdd: true, category: c);
    }

    HashSet<Guid> DescendantIds(Guid root)
    {
        var set = new HashSet<Guid> { root };
        bool grew = true;
        while (grew) grew = Vault.Categories.Where(c => c.ParentId is { } p && set.Contains(p)).Aggregate(false, (g, c) => set.Add(c.Id) | g);
        return set;
    }

    [RelayCommand]
    void Back()
    {
        if (_back.Count > 0) { CurrentPage = _back.Pop(); (CurrentPage as IRefreshable)?.Refresh(); }
        else Navigate(CurrentNav);
    }

    [RelayCommand]
    void Search()
    {
        var page = new MachinesViewModel(this, "Resultados de búsqueda", _ => true) { Search = GlobalSearch.Trim() };
        CurrentNav = NavPage.AllMachines;
        CurrentPage = page;
    }

    [RelayCommand]
    void Lock() => Vault.Lock();

    [RelayCommand]
    void ToggleTheme()
    {
        Settings.Current.Theme = Settings.Current.Theme == "Light" ? "Dark" : "Light";
        Settings.Save();
        Appearance.ApplyTheme(Settings.Current.Theme);
    }

    [RelayCommand]
    public async Task RefreshInventory()
    {
        if (Busy) return;
        Busy = true; BusyText = "Actualizando inventario…";
        try
        {
            var summary = await Inventory.RefreshAllAsync();
            Notify(summary);
            ApplyLayout();
            (CurrentPage as IRefreshable)?.Refresh();
        }
        finally { Busy = false; BusyText = null; }
    }

    /// <summary>Runs an action reporting errors as a toast instead of crashing.</summary>
    public async Task Run(string busyText, Func<Task> action, string? done = null)
    {
        Busy = true; BusyText = busyText;
        try { await action(); if (done != null) Notify(done); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { Notify($"Error: {ex.Message}"); }
        finally { Busy = false; BusyText = null; }
    }

    public string CategoryName(Guid? id)
    {
        if (id is null) return "";
        var c = Vault.Categories.FirstOrDefault(x => x.Id == id);
        if (c is null) return "";
        var parent = c.ParentId is { } p ? Vault.Categories.FirstOrDefault(x => x.Id == p) : null;
        return parent is null ? c.Name : $"{parent.Name} › {c.Name}";
    }

    public ObservableCollection<CategoryOption> CategoryOptions() =>
        new(new[] { new CategoryOption(null, "(sin categoría)") }
            .Concat(Vault.Categories.Select(c => new CategoryOption(c.Id, CategoryName(c.Id))).OrderBy(o => o.Name, StringComparer.CurrentCultureIgnoreCase)));
}

public sealed record CategoryOption(Guid? Id, string Name);

public interface IRefreshable { void Refresh(); }
