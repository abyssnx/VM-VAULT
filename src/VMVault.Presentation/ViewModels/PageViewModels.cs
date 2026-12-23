using System.Reflection;
using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using VMVault.Presentation.Services;
using VMVault.Presentation.Platform;
using VMVault.Core.Model;
using VMVault.Infrastructure;
using VMVault.Security;

namespace VMVault.Presentation.ViewModels;

public sealed partial class DashboardViewModel : ObservableObject, IRefreshable
{
    readonly MainViewModel _main;
    public DashboardViewModel(MainViewModel main) { _main = main; Refresh(); }

    public int Total { get; private set; }
    /// <summary>Remote servers (Proxmox, ESXi…), counted apart from virtual machines.</summary>
    public int Servers { get; private set; }
    public int Running { get; private set; }
    public int Stopped { get; private set; }
    public int Missing { get; private set; }
    public int CredentialCount { get; private set; }
    public int Favorites { get; private set; }
    public int Weak { get; private set; }
    public int Reused { get; private set; }
    public sealed record HealthRow(string Text, string? Filter, bool Bad)
    {
        /// <summary>Informational issue (old or soon-expiring passwords): neither good nor a warning.</summary>
        public bool Info => !Bad && Filter is not null;
        public bool Good => !Bad && Filter is null;
        public override string ToString() => Text; // accessible name
    }
    public int HealthScore { get; private set; }
    public ObservableCollection<HealthRow> Health { get; } = new();
    public string VaultPath => _main.Vault.FilePath;
    public string LastBackup => Labels.Ago(_main.Settings.Current.LastBackupUtc);
    public string AutoLock => _main.Settings.Current.AutoLockMinutes > 0 ? $"{_main.Settings.Current.AutoLockMinutes} min de inactividad" : "desactivado";
    public ObservableCollection<MachineRowViewModel> Recent { get; } = new();
    public ObservableCollection<string> Hypervisors { get; } = new();

    public void Refresh()
    {
        var ms = _main.Vault.Machines.Where(m => !m.IsServer).ToList();
        Servers = _main.Vault.Machines.Count(m => m.IsServer);
        Total = ms.Count;
        Running = ms.Count(m => m.State is MachineState.Running or MachineState.Paused);
        Stopped = ms.Count(m => m.State is MachineState.Off or MachineState.Suspended);
        Missing = ms.Count(m => m.State == MachineState.Missing);
        CredentialCount = _main.Vault.Credentials.Count;
        Favorites = _main.Vault.Machines.Count(m => m.Favorite);
        Weak = _main.Vault.Credentials.Count(c => c.PasswordStrength is <= (int)StrengthLevel.Weak);
        Reused = _main.Vault.Credentials.Count(c => _main.Vault.ReuseCount(c) > 0);
        Recent.Clear();
        foreach (var m in _main.Vault.Machines.OrderByDescending(m => m.LastUsedUtc ?? DateTime.MinValue).ThenByDescending(m => m.State == MachineState.Running).Take(6))
            Recent.Add(new MachineRowViewModel(_main, m));
        Hypervisors.Clear();
        foreach (var p in _main.Inventory.Enabled)
            Hypervisors.Add(_main.Inventory.Status.TryGetValue(p.Kind, out var s)
                ? s.Installed ? $"{p.DisplayName} {s.Version} — detectado" : $"{p.DisplayName} — {s.Message}"
                : $"{p.DisplayName} — pendiente de detección");
        BuildHealth();
        OnPropertyChanged(string.Empty);
    }

    void BuildHealth()
    {
        var r = VaultHealth.Analyze(_main.Vault.Credentials, DateTime.UtcNow);
        HealthScore = r.Score;
        Health.Clear();
        foreach (var (issue, n) in r.Counts.Where(kv => kv.Value > 0))
            Health.Add(new($"{n} · {Labels.HealthFilter(issue)}", Labels.HealthFilter(issue), issue is not (HealthIssue.Old or HealthIssue.ExpiringSoon)));
        var s = _main.Settings.Current;
        if (s.LastBackupUtc is not { } b || DateTime.UtcNow - b > TimeSpan.FromDays(30))
            Health.Add(new(s.LastBackupUtc is null ? "Nunca se ha hecho una copia de seguridad" : "Última copia de seguridad hace más de 30 días", null, true));
        if (s.AutoLockMinutes <= 0) Health.Add(new("Bloqueo automático desactivado", null, true));
        if (Health.Count == 0) Health.Add(new("Sin problemas detectados", null, false));
    }

    [RelayCommand]
    void OpenHealth(HealthRow row)
    {
        if (row.Filter is null) { _main.CurrentNav = row.Text.Contains("copia") ? NavPage.Backups : NavPage.Settings; return; }
        _main.CurrentNav = NavPage.Credentials;
        if (_main.CurrentPage is CredentialsViewModel c) c.Filter = row.Filter;
    }

    [RelayCommand] void Go(NavPage page) => _main.CurrentNav = page;
}

public sealed partial class CategoriesViewModel : ObservableObject, IRefreshable
{
    readonly MainViewModel _main;
    public ObservableCollection<CategoryRow> Items { get; } = new();
    public CategoriesViewModel(MainViewModel main) { _main = main; Refresh(); }

    public sealed record CategoryRow(Category Model, string Name, int Depth, int Machines)
    {
        /// <summary>Left indentation in device-independent pixels.</summary>
        public double Indent => Depth * 24;
    }

    public void Refresh()
    {
        Items.Clear();
        void Add(Guid? parent, int depth)
        {
            foreach (var c in _main.Vault.Categories.Where(c => c.ParentId == parent).OrderBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase))
            {
                Items.Add(new CategoryRow(c, c.Name, depth, _main.Vault.Machines.Count(m => m.CategoryId == c.Id)));
                if (depth < 4) Add(c.Id, depth + 1);
            }
        }
        Add(null, 0);
    }

    [RelayCommand]
    async Task New(CategoryRow? parent)
    {
        var name = await _main.Dialogs.AskTextAsync(parent is null ? "Nueva categoría" : $"Nueva subcategoría de {parent.Name}", "Nombre:", "");
        if (string.IsNullOrWhiteSpace(name)) return;
        _main.Vault.Save(new Category { Name = name.Trim(), ParentId = parent?.Model.Id });
        Refresh();
    }

    [RelayCommand]
    async Task Rename(CategoryRow row)
    {
        var name = await _main.Dialogs.AskTextAsync("Renombrar categoría", "Nombre:", row.Name);
        if (string.IsNullOrWhiteSpace(name)) return;
        row.Model.Name = name.Trim();
        _main.Vault.Save(row.Model);
        Refresh();
    }

    [RelayCommand]
    async Task Delete(CategoryRow row)
    {
        if (!await _main.Dialogs.ConfirmAsync("Eliminar categoría", $"¿Eliminar la categoría «{row.Name}»? Las máquinas no se borran; pasan a la categoría superior.")) return;
        _main.Vault.Delete(row.Model);
        Refresh();
    }

    [RelayCommand] void Open(CategoryRow row) => _main.ShowCategory(row.Model);
}

public sealed partial class BackupsViewModel : ObservableObject, IRefreshable
{
    readonly MainViewModel _main;
    public ObservableCollection<FileInfo> Files { get; } = new();
    public string Folder => _main.Backups.Folder;
    public string LastBackup => Labels.Ago(_main.Settings.Current.LastBackupUtc);

    public BackupsViewModel(MainViewModel main) { _main = main; Refresh(); }

    public void Refresh()
    {
        Files.Clear();
        foreach (var f in _main.Backups.List()) Files.Add(f);
        OnPropertyChanged(nameof(Folder)); OnPropertyChanged(nameof(LastBackup));
    }

    [RelayCommand]
    Task BackupNow() => _main.Run("Creando copia cifrada…", async () =>
    {
        var f = await _main.Backups.BackupNowAsync();
        _main.Notify($"Copia creada: {Path.GetFileName(f)}");
        Refresh();
    });

    [RelayCommand]
    async Task Export()
    {
        var file = await _main.Dialogs.SaveFileAsync("Exportar copia cifrada", $"vmvault-export-{DateTime.Now:yyyyMMdd}.vmvbak", "Copia de VM Vault", "vmvbak");
        if (file is null) return;
        await _main.Run("Exportando…", () => _main.Backups.BackupNowAsync(file),
            "Exportación cifrada creada. Se abre con la contraseña maestra actual.");
    }

    [RelayCommand]
    async Task Verify(FileInfo? file)
    {
        var path = file?.FullName ?? await PickBackup();
        if (path is null) return;
        var pw = await _main.Dialogs.AskPasswordAsync("Verificar copia", "Contraseña maestra con la que se creó la copia:");
        if (pw is null) return;
        try
        {
            await _main.Run("Verificando…", async () =>
            {
                var (m, c, k) = await _main.Vault.VerifyBackupAsync(path, pw);
                _main.Notify($"Copia íntegra: {m} máquinas, {c} credenciales, {k} categorías.");
            });
        }
        finally { Array.Clear(pw); }
    }

    [RelayCommand]
    async Task Restore(FileInfo? file)
    {
        var path = file?.FullName ?? await PickBackup();
        if (path is null) return;
        if (!await _main.Dialogs.ConfirmAsync("Restaurar copia",
                "Restaurar sustituirá la bóveda actual por la copia seleccionada.\n\nAntes se guardará una copia de seguridad de la bóveda actual en la carpeta de copias. La aplicación se bloqueará y tendrás que desbloquear con la contraseña de la copia.\n\n¿Continuar?", warning: true)) return;
        var pw = await _main.Dialogs.AskPasswordAsync("Restaurar copia", "Contraseña maestra de la copia:");
        if (pw is null) return;
        string safety;
        try { safety = await _main.Vault.RestoreAsync(path, pw, _main.Backups.Folder); }
        catch (Exception ex) when (ex is VaultException or IOException or UnauthorizedAccessException)
        {
            await _main.Dialogs.AlertAsync("Restaurar copia", $"No se restauró nada. {ex.Message}", error: true);
            return;
        }
        finally { Array.Clear(pw); }
        await _main.Dialogs.AlertAsync("VM Vault", $"Copia restaurada. La bóveda anterior se guardó en:\n{safety}");
    }

    [RelayCommand]
    async Task ChooseFolder()
    {
        var folder = await _main.Dialogs.PickFolderAsync("Carpeta para copias automáticas");
        if (folder is null) return;
        _main.Settings.Current.BackupFolder = folder;
        _main.Settings.Save();
        Refresh();
    }

    [RelayCommand]
    async Task ImportCsv()
    {
        if (!await _main.Dialogs.ConfirmAsync("Importar CSV",
                "Los archivos CSV guardan contraseñas en texto plano.\n\nImporta solo archivos de origen autorizado y, tras la importación, elimina el CSV de forma segura (y de la papelera).\n\nColumnas reconocidas: máquina, ip, título, usuario, contraseña, dominio, url, notas.",
                warning: true, yes: "Continuar", no: "Cancelar")) return;
        var csv = await _main.Dialogs.OpenFileAsync("Importar CSV", "CSV", ["csv"]);
        if (csv is null) return;
        await _main.Run("Importando…", async () =>
        {
            await _main.Backups.BackupNowAsync(); // recoverable point before bulk changes
            List<CsvCredentialRow> rows;
            using (var r = new StreamReader(csv, detectEncodingFromByteOrderMarks: true)) rows = CsvImport.Parse(r);
            int created = 0;
            foreach (var row in rows)
            {
                var m = _main.Vault.Machines.FirstOrDefault(x => string.Equals(x.Name, row.Machine, StringComparison.CurrentCultureIgnoreCase)
                                                             || (row.Ip != null && x.AllIps.Contains(row.Ip)));
                if (m is null)
                {
                    m = new Machine { Hypervisor = HypervisorKind.Manual, DisplayName = row.Machine };
                    if (row.Ip != null) m.ManualIps.Add(row.Ip);
                    _main.Vault.Save(m);
                }
                var c = new Credential { MachineId = m.Id, Title = row.Title, Username = row.Username, Domain = row.Domain, Url = row.Url };
                _main.Vault.SetPassword(c, row.Password);
                if (row.Notes != null) _main.Vault.SetNotes(c, row.Notes.ToCharArray());
                c.History.Clear();
                _main.Vault.Save(c);
                created++;
            }
            _main.Notify($"Importadas {created} credenciales. Recuerda eliminar el archivo CSV.");
        });
        Refresh();
    }

    Task<string?> PickBackup() =>
        _main.Dialogs.OpenFileAsync("Seleccionar copia", "Copia de VM Vault", ["vmvbak", "vmvault"], Directory.Exists(Folder) ? Folder : null);
}

public sealed partial class SettingsViewModel : ObservableObject
{
    readonly MainViewModel _main;
    AppSettings S => _main.Settings.Current;

    public SettingsViewModel(MainViewModel main)
    {
        _main = main;
        foreach (var f in S.VmwareSearchFolders) Folders.Add(f);
        Tools = main.Connections.Describe();
        Hypervisors = string.Join("\n", _main.Inventory.Enabled.Select(p =>
            _main.Inventory.Status.TryGetValue(p.Kind, out var st) && st.Installed ? $"{p.DisplayName} {st.Version}: {st.ToolPath}" : $"{p.DisplayName}: no detectado"));
    }

    public ObservableCollection<string> Folders { get; } = new();
    public string Tools { get; }
    public string Hypervisors { get; }
    public string DataDir => _main.Paths.DataDir + (_main.Paths.Portable ? " (modo portable)" : "");
    public string Version => typeof(SettingsViewModel).Assembly.GetName().Version?.ToString(3) ?? "";
    public string Author => typeof(SettingsViewModel).Assembly.GetCustomAttribute<AssemblyCompanyAttribute>()?.Company ?? "";
    public string PlatformName => _main.Platform.Name;
    public string IntegrationTitle => $"Integración con {PlatformName}";
    public string StartWithSystemText => $"Iniciar con {PlatformName}";
    public bool CanAutoStart => _main.AutoStart.IsSupported;
    public string SessionLockText => $"Bloquear al bloquear la sesión de {PlatformName}" + (_main.SessionLock.IsSupported ? "" : " (no disponible en este sistema)");
    public bool CanSessionLock => _main.SessionLock.IsSupported;
    public string IdleScope => $"Inactividad medida sobre {_main.Idle.Scope}.";

    public PersonalizationViewModel Personalization => _personalization ??= new(_main);
    PersonalizationViewModel? _personalization;

    [RelayCommand] Task OpenAssistant() => _main.Dialogs.ShowPersonalizationAsync(_main);
    public int AutoLockMinutes { get => S.AutoLockMinutes; set { S.AutoLockMinutes = Clamp(value, 0, 1440); Save(); } }
    public bool LockOnSessionLock { get => S.LockOnSessionLock; set { S.LockOnSessionLock = value; Save(); } }
    public bool LockOnMinimize { get => S.LockOnMinimize; set { S.LockOnMinimize = value; Save(); } }
    public int ClipboardClearSeconds { get => S.ClipboardClearSeconds; set { S.ClipboardClearSeconds = Clamp(value, 5, 600); Save(); } }
    public int RevealSeconds { get => S.RevealSeconds; set { S.RevealSeconds = Clamp(value, 3, 120); Save(); } }
    public bool MinimizeToTray { get => S.MinimizeToTray; set { S.MinimizeToTray = value; Save(); } }
    public bool StartMinimized { get => S.StartMinimized; set { S.StartMinimized = value; Save(); } }
    public bool RefreshInventoryOnUnlock { get => S.RefreshInventoryOnUnlock; set { S.RefreshInventoryOnUnlock = value; Save(); } }
    public bool AutoBackupEnabled { get => S.AutoBackupEnabled; set { S.AutoBackupEnabled = value; Save(); } }
    public int AutoBackupDays { get => S.AutoBackupDays; set { S.AutoBackupDays = Clamp(value, 1, 365); Save(); } }
    public int BackupsToKeep { get => S.BackupsToKeep; set { S.BackupsToKeep = Clamp(value, 1, 500); Save(); } }
    public string VBoxManagePath { get => S.VBoxManagePath ?? ""; set { S.VBoxManagePath = string.IsNullOrWhiteSpace(value) ? null : value.Trim(); Save(); } }
    public string VmrunPath { get => S.VmrunPath ?? ""; set { S.VmrunPath = string.IsNullOrWhiteSpace(value) ? null : value.Trim(); Save(); } }

    public bool StartWithWindows
    {
        get => S.StartWithWindows;
        set
        {
            try { _main.AutoStart.Apply(value); S.StartWithWindows = value; Save(); }
            catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException) { _main.Notify($"No se pudo cambiar el arranque automático: {ex.Message}"); }
            OnPropertyChanged();
        }
    }

    void Save() => _main.Settings.Save();

    /// <summary>Clamps to the allowed range; if adjusted, tells the user and refreshes the bound field.</summary>
    int Clamp(int value, int min, int max, [System.Runtime.CompilerServices.CallerMemberName] string? prop = null)
    {
        var v = Math.Clamp(value, min, max);
        if (v != value)
        {
            _main.Notify($"Valor fuera de rango: se ha ajustado a {v} (permitido {min}–{max}).");
            // Deferred: the field must re-read the value after the setter has stored it.
            _main.Scheduler.Post(() => OnPropertyChanged(prop));
        }
        return v;
    }

    [RelayCommand]
    async Task AddFolder()
    {
        var folder = await _main.Dialogs.PickFolderAsync("Carpeta con máquinas VMware");
        if (folder is null || Folders.Contains(folder, StringComparer.OrdinalIgnoreCase)) return;
        Folders.Add(folder);
        S.VmwareSearchFolders = Folders.ToList();
        Save();
    }

    [RelayCommand]
    void RemoveFolder(string f) { Folders.Remove(f); S.VmwareSearchFolders = Folders.ToList(); Save(); }

    [RelayCommand]
    async Task ChangeMasterPassword()
    {
        var r = await _main.Dialogs.AskNewMasterPasswordAsync();
        if (r is null) return;
        var (cur, next) = r.Value;
        try
        {
            await _main.Backups.BackupNowAsync(); // recoverable copy under the old password
            await _main.Vault.ChangeMasterPasswordAsync(cur, next);
            _main.Notify("Contraseña maestra cambiada. Las copias anteriores siguen usando la contraseña anterior.");
        }
        catch (WrongPasswordException) { await _main.Dialogs.AlertAsync("Cambiar contraseña maestra", "La contraseña actual no es correcta.", error: true); }
        finally { Array.Clear(cur); Array.Clear(next); }
    }
}
