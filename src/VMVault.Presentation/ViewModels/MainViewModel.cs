using System.Collections.ObjectModel;
using VMVault.Presentation.Platform;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using VMVault.Presentation.Services;
using VMVault.Core.Model;

namespace VMVault.Presentation.ViewModels;

public enum NavPage { Dashboard, AllMachines, VMware, VirtualBox, HyperV, Wsl, Docker, Manual, Servers, Credentials, Favorites, Categories, Backups, Settings }

public sealed record NavItem(NavPage Page, string Glyph, string Title, int Group, bool SectionStart = false)
{
    /// <summary>Every page can be hidden from the sidebar except Configuración, which is the way back to Personalización.</summary>
    public bool CanHide => Page != NavPage.Settings;
    /// <summary>Set for the per-hypervisor pages, which also follow the module switch (a switched-off module hides its page).</summary>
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

    /// <summary>Default order; Group draws the separators (one between consecutive visible items of different groups).</summary>
    public IReadOnlyList<NavItem> Nav { get; } =
    [
        new(NavPage.Dashboard, "", "Inicio", 0),
        new(NavPage.AllMachines, "", "Todas las máquinas", 1),
        new(NavPage.VMware, "", "VMware", 1),
        new(NavPage.VirtualBox, "", "VirtualBox", 1),
        new(NavPage.HyperV, "", "Hyper-V", 1),
        new(NavPage.Wsl, "", "WSL", 1),
        new(NavPage.Docker, "", "Docker", 1),
        new(NavPage.Manual, "", "Máquinas manuales", 1),
        new(NavPage.Servers, "", "Servidores", 1),
        new(NavPage.Credentials, "", "Credenciales", 2),
        new(NavPage.Favorites, "", "Favoritos", 2),
        new(NavPage.Categories, "", "Categorías", 2),
        new(NavPage.Backups, "", "Copias de seguridad", 3),
        new(NavPage.Settings, "", "Configuración", 3),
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

    /// <summary>The sidebar in the user's order (Configuración → Personalización); new pages keep their default place.</summary>
    public IReadOnlyList<NavItem> OrderedNav => SidebarLayout.Order(Nav, Settings.Current.NavOrder);

    /// <summary>Rebuilds the sidebar from the personalization settings: order, hidden pages and hypervisor modules.</summary>
    void ApplyLayout()
    {
        var current = CurrentNav;
        VisibleNav.Clear();
        foreach (var n in SidebarLayout.Visible(OrderedNav, Settings.Current.HiddenNav, n => n.Hypervisor is not { } k || ShowsHypervisor(k)))
            VisibleNav.Add(n);
        OnPropertyChanged(nameof(UiScale));
        OnPropertyChanged(nameof(CurrentNav)); // rebuilding the list cleared the sidebar selection
        // The page on screen was hidden: move to one that is still in the sidebar (only when the vault is open).
        if (Vault.IsUnlocked && CurrentPage is not null && VisibleNav.All(n => n.Page != current) && current != NavPage.Settings) Navigate(StartPage);
    }

    /// <summary>A hypervisor page shows when its module is on, unless detection found it missing and it has no stored machines.</summary>
    bool ShowsHypervisor(HypervisorKind k) =>
        Inventory.For(k) is not null && Inventory.IsEnabled(k) && (!Inventory.Status.TryGetValue(k, out var st) || st.Installed || Vault.Machines.Any(m => m.Hypervisor == k));

    public NavPage StartPage => SidebarLayout.StartPage(VisibleNav, Settings.Current.StartPage);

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
