using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using VMVault.Presentation.Services;
using VMVault.Presentation.Platform;
using VMVault.Core.Abstractions;
using VMVault.Core.Model;
using VMVault.Hypervisors;

namespace VMVault.Presentation.ViewModels;

/// <summary>A machine as shown in lists and cards, with quick actions.</summary>
public sealed partial class MachineRowViewModel(MainViewModel main, Machine m) : ObservableObject
{
    public Machine Model => m;
    public string Name => m.Name;
    public HypervisorKind Hypervisor => m.Hypervisor;
    public MachineState State => m.State;
    /// <summary>Chip text: server product (Proxmox VE, ESXi…) or hypervisor.</summary>
    public string KindText => Labels.Kind(m);
    public string StateText => m.IsServer ? "Acceso web" : Labels.State(m.State);
    public bool IsServer => m.IsServer;
    public bool IsRemoteGuest => m.IsRemoteGuest;
    /// <summary>Proxmox guests: "VM 100 · pve1" / "CT 101 · pve1".</summary>
    public string GuestText => m.ExternalId?.Split('/') is [var t, var id] ? $"{(t == "lxc" ? "CT" : "VM")} {id}{(string.IsNullOrEmpty(m.Node) ? "" : $" · {m.Node}")}" : "";
    public string? Ip => m.PrimaryIp;
    public string IpText => m.PrimaryIp ?? "sin IP";
    public string Os => m.OsVersion ?? m.Detected.OsType ?? "";
    public string Category => main.CategoryName(m.CategoryId);
    public string Tags => string.Join(", ", m.Tags);
    public bool Favorite => m.Favorite;
    public int CredentialCount => main.Vault.Credentials.Count(c => c.MachineId == m.Id);
    public string Hardware => m.Detected.Cpus is null && m.Detected.MemoryMb is null ? "" : $"{m.Detected.Cpus} vCPU · {m.Detected.MemoryMb / 1024.0:0.#} GB";
    public bool CanControl => m.IsInventoried && m.State != MachineState.Missing;
    public bool IsRunning => m.State is MachineState.Running or MachineState.Paused;
    // state classes for the coloured dot
    public bool StateRunning => m.State == MachineState.Running;
    public bool StatePaused => m.State is MachineState.Paused or MachineState.Suspended;
    public bool StateMissing => m.State == MachineState.Missing;

    [RelayCommand] void Open() => main.OpenMachine(m);

    [RelayCommand]
    void ToggleFavorite()
    {
        m.Favorite = !m.Favorite;
        main.Vault.Save(m);
        OnPropertyChanged(nameof(Favorite));
    }

    /// <summary>Opens the server's web interface (Proxmox, ESXi…) in the default browser.</summary>
    [RelayCommand]
    void OpenWeb()
    {
        try
        {
            main.Connections.Web(ServerWeb.UrlOf(m) ?? throw new InvalidOperationException("Define la dirección web del servidor en su ficha."));
            m.LastUsedUtc = DateTime.UtcNow;
            main.Vault.Save(m);
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { main.Notify(ex.Message); }
    }

    /// <summary>Opens the guest's noVNC console in the Proxmox web interface (login there with the server's credentials).</summary>
    [RelayCommand]
    void OpenConsole()
    {
        try
        {
            main.Connections.Web(ServerWeb.ConsoleUrl(m, main.Proxmox.ServerOf(m)) ?? throw new InvalidOperationException("No se encuentra el servidor Proxmox de esta máquina."));
            m.LastUsedUtc = DateTime.UtcNow;
            main.Vault.Save(m);
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { main.Notify(ex.Message); }
    }

    [RelayCommand]
    Task CopyIp() => Ip != null ? main.Clipboard.CopyTextAsync(Ip, "IP") : Task.CompletedTask;

    [RelayCommand] Task Start() => Act(MachineAction.Start, "Iniciando…");
    [RelayCommand] Task StartHeadless() => Act(MachineAction.StartHeadless, "Iniciando en segundo plano…");
    [RelayCommand] Task Shutdown() => Act(MachineAction.ShutdownAcpi, "Enviando apagado ordenado…");
    [RelayCommand] Task Suspend() => Act(MachineAction.Suspend, "Suspendiendo…");
    [RelayCommand] Task Console() => Act(MachineAction.OpenConsole, "Abriendo hipervisor…");

    async Task Act(MachineAction a, string text)
    {
        await main.Run(text, () => main.Inventory.ExecuteAsync(m, a));
        Changed();
    }

    public void Changed()
    {
        foreach (var p in new[] { nameof(State), nameof(StateText), nameof(KindText), nameof(StateRunning), nameof(StatePaused), nameof(StateMissing), nameof(Ip), nameof(IpText), nameof(IsRunning), nameof(CanControl), nameof(Name), nameof(Favorite), nameof(Category), nameof(Tags) })
            OnPropertyChanged(p);
    }
}

public sealed partial class MachinesViewModel : ObservableObject, IRefreshable
{
    readonly MainViewModel _main;
    readonly Func<Machine, bool> _scope;
    readonly Category? _category;
    List<MachineRowViewModel> _all = new();

    public string Title { get; }
    public bool AllowAdd { get; }
    /// <summary>The Servidores page: "Añadir servidor" instead of manual machines, labs and inventory refresh.</summary>
    public bool IsServerList { get; }
    public bool ShowsInventory => !IsServerList;
    public string EmptyText => IsServerList
        ? "Añade tus servidores Proxmox, ESXi, vCenter u otras consolas web para abrirlas con un clic y guardar sus credenciales cifradas."
        : "Pulsa «Actualizar inventario» para leer tus hipervisores, añade una máquina manual o cambia el filtro.";
    public ObservableCollection<MachineRowViewModel> Items { get; } = new();
    public IReadOnlyList<string> StateFilters { get; } = ["Todos los estados", "En ejecución", "Apagadas", "Suspendidas", "No encontradas"];

    [ObservableProperty] string _search = "";
    [ObservableProperty] string _stateFilter = "Todos los estados";
    [ObservableProperty] bool _cardView;
    [ObservableProperty] MachineRowViewModel? _selected;

    public MachinesViewModel(MainViewModel main, string title, Func<Machine, bool> scope, bool allowAdd = false, Category? category = null, bool serverList = false)
    {
        _main = main; _scope = scope; _category = category; Title = title; IsServerList = serverList; AllowAdd = !serverList;
        _cardView = main.Settings.Current.MachinesView == "Cards";
        Refresh();
    }

    public int Count => Items.Count;
    public string CountText => IsServerList ? (Count == 1 ? "1 servidor" : $"{Count} servidores") : Count == 1 ? "1 máquina" : $"{Count} máquinas";

    public void Refresh()
    {
        _all = _main.Vault.Machines.Where(_scope).OrderByDescending(m => m.Favorite).ThenBy(m => m.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(m => new MachineRowViewModel(_main, m)).ToList();
        ApplyFilter();
    }

    partial void OnSearchChanged(string value) => ApplyFilter();
    partial void OnStateFilterChanged(string value) => ApplyFilter();
    partial void OnCardViewChanged(bool value) { _main.Settings.Current.MachinesView = value ? "Cards" : "Table"; _main.Settings.Save(); }

    void ApplyFilter()
    {
        var terms = Search.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        Items.Clear();
        foreach (var r in _all.Where(r => MatchesState(r.Model) && terms.All(t => Matches(r.Model, t)))) Items.Add(r);
        OnPropertyChanged(nameof(Count));
        OnPropertyChanged(nameof(CountText));
    }

    bool MatchesState(Machine m) => StateFilter switch
    {
        "En ejecución" => m.State is MachineState.Running or MachineState.Paused,
        "Apagadas" => m.State == MachineState.Off,
        "Suspendidas" => m.State == MachineState.Suspended,
        "No encontradas" => m.State == MachineState.Missing,
        _ => true,
    };

    /// <summary>Global search: name, IP, hostname, domain, OS, tags, category, hypervisor and credential user/title.</summary>
    bool Matches(Machine m, string t)
    {
        bool C(string? s) => s?.Contains(t, StringComparison.CurrentCultureIgnoreCase) == true;
        return C(m.Name) || C(m.Hostname) || C(m.Domain) || C(m.OsVersion) || C(m.Detected.OsType) || m.AllIps.Any(C)
            || m.Tags.Any(C) || C(_main.CategoryName(m.CategoryId)) || C(Labels.Hypervisor(m.Hypervisor)) || (m.ServerType is { } st && C(Labels.Server(st))) || C(m.WebUrl) || C(m.ServicesAndPorts)
            || m.Detected.Adapters.Any(a => C(a.Mac))
            || _main.Vault.Credentials.Any(c => c.MachineId == m.Id && (C(c.Username) || C(c.Title) || C(c.Domain)));
    }

    [RelayCommand]
    async Task AddManual()
    {
        var name = await _main.Dialogs.AskTextAsync("Nueva máquina manual", "Nombre de la máquina:", "");
        if (string.IsNullOrWhiteSpace(name)) return;
        var m = new Machine { Hypervisor = HypervisorKind.Manual, DisplayName = name.Trim(), CategoryId = _category?.Id };
        _main.Vault.Save(m);
        _main.OpenMachine(m);
    }

    [RelayCommand]
    async Task AddServer()
    {
        if (await _main.Dialogs.AddServerAsync() is not { } pick) return;
        var m = ServerWeb.Create(pick, _category?.Id);
        _main.Vault.Save(m);
        _main.OpenMachine(m);
        _main.Notify("Servidor añadido. Guarda su usuario y contraseña en «Credenciales».");
    }

    [RelayCommand]
    async Task CreateLab()
    {
        if (await _main.Dialogs.PickLabTemplateAsync() is not { } pick) return;
        var r = LabTemplates.Instantiate(pick.Template, pick.Name, pick.Domain, _main.Vault.Categories);
        if (r.NewCategory is { } cat) _main.Vault.Save(cat);
        foreach (var m in r.Machines) _main.Vault.Save(m);
        foreach (var c in r.Credentials) _main.Vault.Save(c);
        Refresh();
        _main.Notify($"Laboratorio «{pick.Name.Trim()}»: {r.Machines.Count} fichas y {r.Credentials.Count} cuentas creadas. Faltan las contraseñas.");
    }

    [RelayCommand] Task RefreshInventory() => _main.RefreshInventory();
}

public sealed partial class MachineDetailViewModel : ObservableObject, IRefreshable
{
    readonly MainViewModel _main;
    public Machine M { get; }
    public MachineRowViewModel Row { get; }
    public ObservableCollection<CredentialItemViewModel> Credentials { get; } = new();
    public ObservableCollection<CategoryOption> CategoryOptions { get; }

    // editable manual fields (bound two-way, saved explicitly)
    [ObservableProperty] string _displayName;
    [ObservableProperty] string _osVersion;
    [ObservableProperty] string _hostname;
    [ObservableProperty] string _domain;
    [ObservableProperty] string _manualIps;
    [ObservableProperty] string _servicesAndPorts;
    [ObservableProperty] string _tags;
    [ObservableProperty] string _notes;
    [ObservableProperty] string _sshPort;
    [ObservableProperty] string _rdpPort;
    [ObservableProperty] string _webUrl;
    [ObservableProperty] ServerEndpoints.Info? _serverKind;
    [ObservableProperty] CategoryOption? _category;
    [ObservableProperty] bool _dirty;
    [ObservableProperty] int _tab;

    public MachineDetailViewModel(MainViewModel main, Machine m)
    {
        _main = main; M = m; Row = new MachineRowViewModel(main, m);
        CategoryOptions = main.CategoryOptions();
        _displayName = m.DisplayName ?? ""; _osVersion = m.OsVersion ?? ""; _hostname = m.Hostname ?? ""; _domain = m.Domain ?? "";
        _manualIps = string.Join(", ", m.ManualIps); _servicesAndPorts = m.ServicesAndPorts ?? ""; _tags = string.Join(", ", m.Tags);
        _notes = m.Notes; _sshPort = m.SshPort?.ToString() ?? ""; _rdpPort = m.RdpPort?.ToString() ?? ""; _webUrl = m.WebUrl ?? "";
        _category = CategoryOptions.FirstOrDefault(o => o.Id == m.CategoryId) ?? CategoryOptions[0];
        _serverKind = m.ServerType is { } st ? ServerEndpoints.For(st) : null;
        _dirty = false;
        LoadCredentials();
        LoadGuests();
        if (m.IsInventoried && m.State != MachineState.Missing) _ = RefreshDetails();
    }

    protected override void OnPropertyChanged(System.ComponentModel.PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.PropertyName is not (nameof(Dirty) or nameof(Tab))) Dirty = true;
    }

    public string Title => M.Name;
    public string HypervisorText => Labels.Kind(M);
    public string StateText => M.IsServer ? "" : Labels.State(M.State);
    public string? DetectedName => M.IsInventoried ? M.Detected.Name : null;
    public string DetectedOs => M.Detected.OsType ?? "—";
    public string DetectedIps => M.Detected.IpAddresses.Count == 0 ? (!M.IsInventoried ? "—" : "No disponible (requiere VMware Tools / Guest Additions y máquina encendida)") : string.Join(", ", M.Detected.IpAddresses);
    public string Cpu => M.Detected.Cpus?.ToString() ?? "—";
    public string Memory => M.Detected.MemoryMb is { } mb ? $"{mb} MB" : "—";
    public IEnumerable<DiskInfo> Disks => M.Detected.Disks;
    public IEnumerable<NetworkAdapterInfo> Adapters => M.Detected.Adapters;
    public IEnumerable<string> Snapshots => M.Detected.Snapshots;
    public string? CurrentSnapshot => M.Detected.CurrentSnapshot;
    public bool CanSnapshot => _main.Inventory.For(M.Hypervisor) is ISnapshotSupport && !IsMissing;

    [RelayCommand]
    async Task TakeSnapshot()
    {
        if (_main.Inventory.For(M.Hypervisor) is not ISnapshotSupport s) return;
        var name = await _main.Dialogs.AskTextAsync("Crear snapshot", "Nombre del snapshot:", $"VM Vault {DateTime.Now:yyyy-MM-dd HH.mm}");
        if (string.IsNullOrWhiteSpace(name)) return;
        await SnapshotAction(() => s.TakeSnapshotAsync(M, name), $"Creando snapshot «{name.Trim()}»…", $"Snapshot «{name.Trim()}» creado.");
    }

    [RelayCommand]
    async Task RestoreSnapshot(string name)
    {
        if (_main.Inventory.For(M.Hypervisor) is not ISnapshotSupport s) return;
        if (M.State is MachineState.Running or MachineState.Paused)
        {
            _main.Notify("Apaga o suspende la máquina antes de restaurar un snapshot.");
            return;
        }
        if (!await _main.Dialogs.ConfirmAsync("Restaurar snapshot",
                $"¿Restaurar «{M.Name}» al snapshot «{name}»?\n\nSe perderá el estado actual de la máquina que no esté en un snapshot. Esta acción no se puede deshacer.", warning: true)) return;
        await SnapshotAction(() => s.RestoreSnapshotAsync(M, name), $"Restaurando «{name}»…", $"Máquina restaurada al snapshot «{name}».");
    }

    async Task SnapshotAction(Func<Task> action, string busy, string done)
    {
        _main.Notify(busy);
        try { await action(); _main.Notify(done); }
        catch (HypervisorException ex) { _main.Notify($"No se pudo completar: {ex.Message}"); }
        await RefreshDetails();
    }
    public string ConfigPath => M.ConfigPath ?? "—";
    public string ExternalId => M.ExternalId ?? "—";
    public string Created => M.CreatedUtc.ToLocalTime().ToString("dd/MM/yyyy HH:mm");
    public string LastSeen => Labels.Ago(M.LastSeenUtc);
    public string LastUsed => Labels.Ago(M.LastUsedUtc);
    public string Refreshed => Labels.Ago(M.Detected.RefreshedUtc);
    public bool IsMissing => M.State == MachineState.Missing;
    public bool IsManual => M.IsManual;
    public bool IsServer => M.IsServer;
    public bool IsInventoried => M.IsInventoried;
    public bool IsRemoteGuest => M.IsRemoteGuest;
    public bool HasHardware => M.IsInventoried || M.IsRemoteGuest;

    // ---------------- Proxmox VE (servers with an API token) ----------------
    public bool IsProxmox => M.IsServer && M.ServerType == Core.Model.ServerType.ProxmoxVe;
    public ObservableCollection<MachineRowViewModel> Guests { get; } = new();
    public string TokenText => _main.Proxmox.TokenOf(M) is { } t ? t.Username : "Sin token: añade uno para leer sus máquinas.";
    public bool HasToken => _main.Proxmox.TokenOf(M) is not null;
    public string ProxmoxStatus => M.Detected.RefreshedUtc is null ? "Aún no se ha leído." : $"{M.Detected.OsType} · leído {Labels.Ago(M.Detected.RefreshedUtc)} · {Guests.Count} máquinas";
    public string PinnedCertificate => M.PinnedCertificate is { } fp ? ProxmoxClient.Pretty(fp) : "";
    public bool HasPinnedCertificate => M.PinnedCertificate is not null;
    public string GuestNode => M.Node ?? "—";

    void LoadGuests()
    {
        Guests.Clear();
        if (!IsProxmox) return;
        foreach (var g in _main.Proxmox.GuestsOf(M).OrderBy(g => g.ExternalId?.Split('/') is [_, var id] && int.TryParse(id, out var n) ? n : int.MaxValue))
            Guests.Add(new MachineRowViewModel(_main, g));
    }

    void ProxmoxChanged()
    {
        LoadGuests();
        foreach (var p in new[] { nameof(TokenText), nameof(HasToken), nameof(ProxmoxStatus), nameof(PinnedCertificate), nameof(HasPinnedCertificate) }) OnPropertyChanged(p);
    }

    [RelayCommand]
    async Task AddApiToken()
    {
        var c = new Credential { MachineId = M.Id };
        ServerWeb.PrefillApiToken(M, c);
        await _main.Dialogs.AlertAsync("Token de API de Proxmox",
            "Créalo en Proxmox: Centro de datos → Permisos → Tokens de API → Añadir.\n\n" +
            "• Usuario: escribe aquí el identificador completo, por ejemplo root@pam!vmvault.\n" +
            "• Contraseña: el secreto que Proxmox muestra una sola vez.\n\n" +
            "VM Vault solo lee: basta con el rol PVEAuditor en «/». Con «Separación de privilegios» activada, asigna ese rol al propio token.");
        if (!await _main.Dialogs.EditCredentialAsync(_main, c, isNew: true)) return;
        _main.Vault.Save(c);
        LoadCredentials();
        ProxmoxChanged();
    }

    [RelayCommand]
    async Task SyncProxmox()
    {
        if (!HasToken) { await AddApiToken(); if (!HasToken) return; }
        for (int attempt = 0; attempt < 2; attempt++)
        {
            _main.Busy = true; _main.BusyText = "Leyendo máquinas de Proxmox…";
            ProxmoxCertificateException? untrusted = null;
            try
            {
                var r = await _main.Proxmox.SyncAsync(M);
                _main.Notify($"Proxmox VE {r.Version}: {r.Guests} máquinas ({r.Added} nuevas{(r.Missing > 0 ? $", {r.Missing} no encontradas" : "")}).");
            }
            catch (ProxmoxCertificateException ex) { untrusted = ex; }
            catch (Exception ex) when (ex is HypervisorException or System.Security.Cryptography.CryptographicException or VMVault.Security.VaultLockedException)
            {
                _main.Notify($"No se pudo leer Proxmox: {ex.Message}");
            }
            finally { _main.Busy = false; _main.BusyText = null; }

            if (untrusted is null || attempt == 1) break;
            var msg = "El servidor usa un certificado que el sistema no reconoce (en Proxmox es lo normal: viene autofirmado).\n\n" +
                      $"Huella SHA-256:\n{ProxmoxClient.Pretty(untrusted.Fingerprint)}\n\n" +
                      "Compárala con la de Proxmox (nodo → Sistema → Certificados → pve-ssl.pem → Ver certificado). " +
                      "Si coincide, VM Vault confiará solo en ese certificado y solo para este servidor.";
            if (!await _main.Dialogs.ConfirmAsync("Certificado no reconocido", msg, warning: true, yes: "Confiar en este certificado", no: "Cancelar")) break;
            _main.Proxmox.PinCertificate(M, untrusted.Fingerprint);
        }
        ProxmoxChanged();
    }

    [RelayCommand]
    async Task ForgetCertificate()
    {
        if (!await _main.Dialogs.ConfirmAsync("Olvidar certificado", "VM Vault dejará de confiar en el certificado guardado para este servidor. La próxima lectura volverá a preguntar.")) return;
        _main.Proxmox.ForgetCertificate(M);
        ProxmoxChanged();
    }

    [RelayCommand]
    void Console()
    {
        try
        {
            _main.Connections.Web(ServerWeb.ConsoleUrl(M, _main.Proxmox.ServerOf(M)) ?? throw new InvalidOperationException("No se encuentra el servidor Proxmox de esta máquina."));
            M.LastUsedUtc = DateTime.UtcNow;
            _main.Vault.Save(M);
            _main.Notify("Abriendo la consola en Proxmox. Inicia sesión con las credenciales del servidor si te las pide.");
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { _main.Notify(ex.Message); }
    }
    public IReadOnlyList<ServerEndpoints.Info> ServerTypes => ServerEndpoints.All;
    public string ServerHint => ServerKind?.Hint ?? "";
    /// <summary>Address the Web button opens: the saved URL, or the product's default page on the host.</summary>
    public string EffectiveWebUrl => ServerWeb.UrlOf(M) ?? "—";
    partial void OnServerKindChanged(ServerEndpoints.Info? value) => OnPropertyChanged(nameof(ServerHint));
    public string TargetHost => M.PrimaryIp ?? M.Hostname ?? (M.IsServer ? ServerEndpoints.HostOf(M.WebUrl) : null) ?? "";
    public string Subtitle => string.Join(" · ", new[] { HypervisorText, Row.GuestText, StateText, TargetHost }.Where(s => s.Length > 0));

    void LoadCredentials()
    {
        Credentials.Clear();
        foreach (var c in _main.Vault.Credentials.Where(c => c.MachineId == M.Id).OrderByDescending(c => c.Favorite).ThenBy(c => c.Title))
            Credentials.Add(new CredentialItemViewModel(_main, c, this));
    }

    public void Refresh()
    {
        LoadCredentials();
        ProxmoxChanged();
        Row.Changed();
        foreach (var p in new[] { nameof(Title), nameof(StateText), nameof(DetectedIps), nameof(Cpu), nameof(Memory), nameof(Disks), nameof(Adapters),
                     nameof(Snapshots), nameof(CurrentSnapshot), nameof(CanSnapshot), nameof(ConfigPath), nameof(LastSeen), nameof(Refreshed), nameof(IsMissing), nameof(TargetHost), nameof(Subtitle), nameof(DetectedOs), nameof(EffectiveWebUrl) })
            OnPropertyChanged(p);
        Dirty = false;
    }

    [RelayCommand]
    async Task RefreshDetails()
    {
        bool wasDirty = Dirty;
        try { await _main.Inventory.RefreshAsync(M); }
        catch (Exception ex) when (ex is HypervisorException or System.IO.IOException) { _main.Notify($"No se pudo consultar el hipervisor: {ex.Message}"); }
        Refresh();
        Dirty = wasDirty;
    }

    [RelayCommand]
    void Save()
    {
        M.DisplayName = NullIfEmpty(DisplayName);
        M.OsVersion = NullIfEmpty(OsVersion);
        M.Hostname = NullIfEmpty(Hostname);
        M.Domain = NullIfEmpty(Domain);
        M.ManualIps = Split(ManualIps);
        M.ServicesAndPorts = NullIfEmpty(ServicesAndPorts);
        M.Tags = Split(Tags);
        M.Notes = Notes;
        M.SshPort = int.TryParse(SshPort, out var s) && s is > 0 and < 65536 ? s : null;
        M.RdpPort = int.TryParse(RdpPort, out var r) && r is > 0 and < 65536 ? r : null;
        if (M.IsServer)
        {
            M.ServerType = ServerKind?.Type ?? M.ServerType;
            if (!string.IsNullOrWhiteSpace(WebUrl))
            {
                if (ServerEndpoints.BuildUrl(M.ServerType ?? ServerType.Other, WebUrl, out var error) is not { } url) { _main.Notify(error!); return; }
                WebUrl = url;
            }
        }
        M.WebUrl = NullIfEmpty(WebUrl);
        M.CategoryId = Category?.Id;
        _main.Vault.Save(M);
        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(EffectiveWebUrl));
        Row.Changed();
        Dirty = false;
        _main.Notify("Cambios guardados.");
    }

    static string? NullIfEmpty(string s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
    static List<string> Split(string s) => s.Split([',', ';', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    [RelayCommand]
    async Task AddCredential()
    {
        var c = new Credential { MachineId = M.Id, Domain = string.IsNullOrWhiteSpace(Domain) ? null : Domain };
        if (M.IsServer) ServerWeb.PrefillCredential(M, c);
        if (await _main.Dialogs.EditCredentialAsync(_main, c, isNew: true)) { _main.Vault.Save(c); LoadCredentials(); }
    }

    [RelayCommand]
    async Task Delete()
    {
        var creds = _main.Vault.Credentials.Count(c => c.MachineId == M.Id);
        var msg = M.IsServer
            ? $"¿Eliminar el servidor «{M.Name}» de VM Vault?\n\nSe borrarán también sus {creds} credenciales (incluido el token de API) y sus notas. El servidor no se modifica. Las fichas de sus máquinas leídas por API se conservan."
            : $"¿Eliminar «{M.Name}» de VM Vault?\n\nSe borrarán también sus {creds} credenciales y sus notas. La máquina virtual NO se modifica ni se elimina del hipervisor.";
        if (!await _main.Dialogs.ConfirmAsync(M.IsServer ? "Eliminar servidor" : "Eliminar máquina", msg, warning: true)) return;
        _main.Vault.Delete(M);
        _main.Notify(M.IsServer ? "Servidor eliminado de VM Vault." : "Máquina eliminada de VM Vault.");
        _main.BackCommand.Execute(null);
    }

    public bool CanSsh => _main.Connections.CanSsh;
    public bool CanRdp => _main.Connections.CanRdp;

    [RelayCommand]
    void Ssh()
    {
        var cred = Credentials.Select(c => c.Model).FirstOrDefault(c => c.AccountType is AccountType.Ssh or AccountType.Root) ?? Credentials.FirstOrDefault()?.Model;
        Try(() => _main.Connections.Ssh(Host(), M.SshPort ?? 22, cred?.Username), "Abriendo SSH. La contraseña no se envía automáticamente: cópiala desde la credencial.");
    }

    [RelayCommand]
    void Rdp() => Try(() => _main.Connections.Rdp(Host(), M.RdpPort ?? 3389), "Abriendo el cliente de escritorio remoto. Copia la contraseña desde la credencial.");

    [RelayCommand]
    void Web() => Try(() => _main.Connections.Web(ServerWeb.UrlOf(M) ?? $"https://{Host()}"), null);

    [RelayCommand]
    void OpenFolder() { if (M.ConfigPath != null) Try(() => _main.Connections.OpenFolder(M.ConfigPath), null); }

    [RelayCommand]
    Task Copy(string? text) => !string.IsNullOrWhiteSpace(text) && text != "—" ? _main.Clipboard.CopyTextAsync(text, "Valor") : Task.CompletedTask;

    string Host() => string.IsNullOrWhiteSpace(TargetHost) ? throw new InvalidOperationException("Define una IP u hostname para esta máquina.") : TargetHost;

    void Try(Action a, string? ok)
    {
        try { a(); M.LastUsedUtc = DateTime.UtcNow; _main.Vault.Save(M); if (ok != null) _main.Notify(ok); }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { _main.Notify(ex.Message); }
    }
}
