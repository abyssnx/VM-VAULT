using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using VMVault.App.Services;
using VMVault.App.Views;
using VMVault.Core.Model;
using VMVault.Infrastructure;
using VMVault.Security;

namespace VMVault.App.ViewModels;

public sealed partial class DashboardViewModel : ObservableObject, IRefreshable
{
    readonly MainViewModel _main;
    public DashboardViewModel(MainViewModel main) { _main = main; Refresh(); }

    public int Total { get; private set; }
    public int Running { get; private set; }
    public int Stopped { get; private set; }
    public int Missing { get; private set; }
    public int CredentialCount { get; private set; }
    public int Favorites { get; private set; }
    public int Weak { get; private set; }
    public int Reused { get; private set; }
    public sealed record HealthRow(string Text, string? Filter, bool Bad) { public override string ToString() => Text; } // accessible name
    public int HealthScore { get; private set; }
    public ObservableCollection<HealthRow> Health { get; } = new();
    public string VaultPath => _main.Vault.FilePath;
    public string LastBackup => Labels.Ago(_main.Settings.Current.LastBackupUtc);
    public string AutoLock => _main.Settings.Current.AutoLockMinutes > 0 ? $"{_main.Settings.Current.AutoLockMinutes} min de inactividad" : "desactivado";
    public ObservableCollection<MachineRowViewModel> Recent { get; } = new();
    public ObservableCollection<string> Hypervisors { get; } = new();

    public void Refresh()
    {
        var ms = _main.Vault.Machines;
        Total = ms.Count;
        Running = ms.Count(m => m.State is MachineState.Running or MachineState.Paused);
        Stopped = ms.Count(m => m.State is MachineState.Off or MachineState.Suspended);
        Missing = ms.Count(m => m.State == MachineState.Missing);
        CredentialCount = _main.Vault.Credentials.Count;
        Favorites = ms.Count(m => m.Favorite);
        Weak = _main.Vault.Credentials.Count(c => c.PasswordStrength is <= (int)StrengthLevel.Weak);
        Reused = _main.Vault.Credentials.Count(c => _main.Vault.ReuseCount(c) > 0);
        Recent.Clear();
        foreach (var m in ms.OrderByDescending(m => m.LastUsedUtc ?? DateTime.MinValue).ThenByDescending(m => m.State == MachineState.Running).Take(6))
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
        public Thickness Indent => new(Depth * 24, 0, 0, 0);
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
    void New(CategoryRow? parent)
    {
        var name = InputDialog.Ask(parent is null ? "Nueva categoría" : $"Nueva subcategoría de {parent.Name}", "Nombre:", "");
        if (string.IsNullOrWhiteSpace(name)) return;
        _main.Vault.Save(new Category { Name = name.Trim(), ParentId = parent?.Model.Id });
        Refresh();
    }

    [RelayCommand]
    void Rename(CategoryRow row)
    {
        var name = InputDialog.Ask("Renombrar categoría", "Nombre:", row.Name);
        if (string.IsNullOrWhiteSpace(name)) return;
        row.Model.Name = name.Trim();
        _main.Vault.Save(row.Model);
        Refresh();
    }

    [RelayCommand]
    void Delete(CategoryRow row)
    {
        if (MessageBox.Show($"¿Eliminar la categoría «{row.Name}»? Las máquinas no se borran; pasan a la categoría superior.", "Eliminar categoría",
                MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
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
    Task Export()
    {
        var dlg = new SaveFileDialog { Filter = "Copia de VM Vault (*.vmvbak)|*.vmvbak", FileName = $"vmvault-export-{DateTime.Now:yyyyMMdd}.vmvbak" };
        if (dlg.ShowDialog() != true) return Task.CompletedTask;
        return _main.Run("Exportando…", () => _main.Backups.BackupNowAsync(dlg.FileName),
            "Exportación cifrada creada. Se abre con la contraseña maestra actual.");
    }

    [RelayCommand]
    async Task Verify(FileInfo? file)
    {
        var path = file?.FullName ?? PickBackup();
        if (path is null) return;
        using var pw = PasswordPrompt.Ask("Verificar copia", "Contraseña maestra con la que se creó la copia:");
        if (pw is null) return;
        await _main.Run("Verificando…", async () =>
        {
            var (m, c, k) = await _main.Vault.VerifyBackupAsync(path, pw);
            _main.Notify($"Copia íntegra: {m} máquinas, {c} credenciales, {k} categorías.");
        });
    }

    [RelayCommand]
    async Task Restore(FileInfo? file)
    {
        var path = file?.FullName ?? PickBackup();
        if (path is null) return;
        if (MessageBox.Show("Restaurar sustituirá la bóveda actual por la copia seleccionada.\n\nAntes se guardará una copia de seguridad de la bóveda actual en la carpeta de copias. La aplicación se bloqueará y tendrás que desbloquear con la contraseña de la copia.\n\n¿Continuar?",
                "Restaurar copia", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        using var pw = PasswordPrompt.Ask("Restaurar copia", "Contraseña maestra de la copia:");
        if (pw is null) return;
        try
        {
            var safety = await _main.Vault.RestoreAsync(path, pw, _main.Backups.Folder);
            MessageBox.Show($"Copia restaurada. La bóveda anterior se guardó en:\n{safety}", "VM Vault", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex) when (ex is VaultException or IOException or UnauthorizedAccessException)
        {
            MessageBox.Show($"No se restauró nada. {ex.Message}", "Restaurar copia", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    [RelayCommand]
    void ChooseFolder()
    {
        var dlg = new OpenFolderDialog { Title = "Carpeta para copias automáticas" };
        if (dlg.ShowDialog() != true) return;
        _main.Settings.Current.BackupFolder = dlg.FolderName;
        _main.Settings.Save();
        Refresh();
    }

    [RelayCommand]
    async Task ImportCsv()
    {
        if (MessageBox.Show("Los archivos CSV guardan contraseñas en texto plano.\n\nImporta solo archivos de origen autorizado y, tras la importación, elimina el CSV de forma segura (y de la papelera).\n\nColumnas reconocidas: máquina, ip, título, usuario, contraseña, dominio, url, notas.",
                "Importar CSV", MessageBoxButton.OKCancel, MessageBoxImage.Warning) != MessageBoxResult.OK) return;
        var dlg = new OpenFileDialog { Filter = "CSV (*.csv)|*.csv|Todos (*.*)|*.*" };
        if (dlg.ShowDialog() != true) return;
        await _main.Run("Importando…", async () =>
        {
            await _main.Backups.BackupNowAsync(); // recoverable point before bulk changes
            List<CsvCredentialRow> rows;
            using (var r = new StreamReader(dlg.FileName, detectEncodingFromByteOrderMarks: true)) rows = CsvImport.Parse(r);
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

    string? PickBackup()
    {
        var dlg = new OpenFileDialog { Filter = "Copia de VM Vault (*.vmvbak;*.vmvault)|*.vmvbak;*.vmvault", InitialDirectory = Directory.Exists(Folder) ? Folder : null };
        return dlg.ShowDialog() == true ? dlg.FileName : null;
    }
}

public sealed partial class SettingsViewModel : ObservableObject
{
    readonly MainViewModel _main;
    AppSettings S => _main.Settings.Current;

    public SettingsViewModel(MainViewModel main)
    {
        _main = main;
        foreach (var f in S.VmwareSearchFolders) Folders.Add(f);
        Tools = ConnectionLauncher.Describe();
        Hypervisors = string.Join("\n", _main.Inventory.Enabled.Select(p =>
            _main.Inventory.Status.TryGetValue(p.Kind, out var st) && st.Installed ? $"{p.DisplayName} {st.Version}: {st.ToolPath}" : $"{p.DisplayName}: no detectado"));
    }

    public ObservableCollection<string> Folders { get; } = new();
    public string Tools { get; }
    public string Hypervisors { get; }
    public string DataDir => _main.Paths.DataDir + (_main.Paths.Portable ? " (modo portable)" : "");
    public string Version => typeof(App).Assembly.GetName().Version?.ToString(3) ?? "";

    public PersonalizationViewModel Personalization => _personalization ??= new(_main);
    PersonalizationViewModel? _personalization;

    [RelayCommand] void OpenAssistant() => Views.PersonalizeWindow.ShowFor(_main);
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
            try { StartupRegistration.Apply(value); S.StartWithWindows = value; Save(); }
            catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException) { _main.Notify($"No se pudo cambiar el arranque automático: {ex.Message}"); }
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
            System.Windows.Application.Current.Dispatcher.BeginInvoke(() => OnPropertyChanged(prop));
        }
        return v;
    }

    [RelayCommand]
    void AddFolder()
    {
        var dlg = new OpenFolderDialog { Title = "Carpeta con máquinas VMware" };
        if (dlg.ShowDialog() != true || Folders.Contains(dlg.FolderName, StringComparer.OrdinalIgnoreCase)) return;
        Folders.Add(dlg.FolderName);
        S.VmwareSearchFolders = Folders.ToList();
        Save();
    }

    [RelayCommand]
    void RemoveFolder(string f) { Folders.Remove(f); S.VmwareSearchFolders = Folders.ToList(); Save(); }

    [RelayCommand]
    async Task ChangeMasterPassword()
    {
        var r = ChangePasswordDialog.Ask();
        if (r is null) return;
        using var cur = r.Value.Current;
        using var next = r.Value.Next;
        try
        {
            await _main.Backups.BackupNowAsync(); // recoverable copy under the old password
            await _main.Vault.ChangeMasterPasswordAsync(cur, next);
            _main.Notify("Contraseña maestra cambiada. Las copias anteriores siguen usando la contraseña anterior.");
        }
        catch (WrongPasswordException) { MessageBox.Show("La contraseña actual no es correcta.", "Cambiar contraseña maestra", MessageBoxButton.OK, MessageBoxImage.Error); }
    }
}
