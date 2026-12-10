using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using VMVault.Presentation.Platform;
using VMVault.Core.Model;
using VMVault.Security;

namespace VMVault.Presentation.ViewModels;

public sealed partial class CredentialItemViewModel : ObservableObject
{
    readonly MainViewModel _main;
    readonly IRefreshable? _owner;
    IDisposable? _hideTimer;

    public Credential Model { get; }
    public CredentialItemViewModel(MainViewModel main, Credential c, IRefreshable? owner) { _main = main; Model = c; _owner = owner; }

    public string Title => string.IsNullOrWhiteSpace(Model.Title) ? Model.Username : Model.Title;
    public string User => Model.QualifiedUser;
    public string Type => Labels.Account(Model.AccountType);
    public string? Service => string.Join(" · ", new[] { Model.Service, Model.Port?.ToString(), Model.Url }.Where(s => !string.IsNullOrWhiteSpace(s)));
    public string MachineName => Model.MachineId is { } id ? _main.Vault.Machines.FirstOrDefault(m => m.Id == id)?.Name ?? "(máquina eliminada)" : "Sin máquina";
    public string Modified => Labels.Ago(Model.ModifiedUtc);
    public bool Favorite => Model.Favorite;
    public bool HasPassword => !Model.Password.IsEmpty;
    public bool HasNotes => !Model.PrivateNotes.IsEmpty;
    public bool IsWeak => Model.PasswordStrength is <= (int)StrengthLevel.Weak;
    public int ReuseCount => _main.Vault.ReuseCount(Model);
    public bool IsExpired => Model.ExpiresUtc is { } e && e < DateTime.UtcNow;
    public IReadOnlyList<HealthIssue> Issues => _issues ??= VaultHealth.IssuesOf(Model, _main.Vault.Credentials, DateTime.UtcNow).ToList();
    IReadOnlyList<HealthIssue>? _issues;
    public string? Warning => string.Join(" · ", Issues.Select(i => i == HealthIssue.Reused ? $"Reutilizada en {ReuseCount} credencial(es)" : Labels.Health(i)));

    /// <summary>Visible only for a few seconds; cleared afterwards.</summary>
    [ObservableProperty] string? _revealed;

    [RelayCommand] Task CopyUser() => _main.Clipboard.CopyTextAsync(Model.QualifiedUser, "Usuario");
    [RelayCommand] Task CopyUsername() => _main.Clipboard.CopyTextAsync(Model.Username, "Usuario");
    [RelayCommand] Task CopyPassword() => HasPassword ? _main.Clipboard.CopySecretAsync(_main.Vault.RevealPassword(Model), "Contraseña") : Task.CompletedTask;

    [RelayCommand]
    void ToggleReveal()
    {
        if (Revealed != null) { Hide(); return; }
        if (!HasPassword) return;
        var chars = _main.Vault.RevealPassword(Model);
        // UI text rendering needs a managed string; it is dropped after RevealSeconds (see SECURITY.md)
        Revealed = new string(chars);
        Array.Clear(chars);
        _hideTimer?.Dispose();
        _hideTimer = _main.Scheduler.Delay(TimeSpan.FromSeconds(Math.Max(3, _main.Settings.Current.RevealSeconds)), Hide);
    }

    void Hide() { _hideTimer?.Dispose(); _hideTimer = null; Revealed = null; }

    [RelayCommand]
    async Task Edit()
    {
        if (!await _main.Dialogs.EditCredentialAsync(_main, Model, isNew: false)) return;
        _main.Vault.Save(Model);
        Changed();
        _owner?.Refresh();
    }

    [RelayCommand]
    void ToggleFavorite() { Model.Favorite = !Model.Favorite; _main.Vault.Save(Model); OnPropertyChanged(nameof(Favorite)); }

    [RelayCommand]
    async Task Delete()
    {
        if (!await _main.Dialogs.ConfirmAsync("Eliminar credencial", $"¿Eliminar la credencial «{Title}»? Esta acción no se puede deshacer (salvo restaurando una copia).", warning: true)) return;
        _main.Vault.Delete(Model);
        _owner?.Refresh();
    }

    [RelayCommand]
    void OpenMachine()
    {
        var m = _main.Vault.Machines.FirstOrDefault(x => x.Id == Model.MachineId);
        if (m != null) _main.OpenMachine(m);
    }

    public void Changed() { foreach (var p in new[] { nameof(Title), nameof(User), nameof(Type), nameof(Service), nameof(Modified), nameof(Warning), nameof(HasPassword), nameof(Favorite) }) OnPropertyChanged(p); }
}

public sealed partial class CredentialsViewModel : ObservableObject, IRefreshable
{
    readonly MainViewModel _main;
    List<CredentialItemViewModel> _all = new();
    public ObservableCollection<CredentialItemViewModel> Items { get; } = new();
    public IReadOnlyList<string> Filters { get; } = ["Todas", "Favoritas", .. Enum.GetValues<HealthIssue>().Select(Labels.HealthFilter)];

    [ObservableProperty] string _search = "";
    [ObservableProperty] string _filter = "Todas";

    public CredentialsViewModel(MainViewModel main) { _main = main; Refresh(); }

    public void Refresh()
    {
        _all = _main.Vault.Credentials.OrderByDescending(c => c.Favorite).ThenBy(c => c.Title, StringComparer.CurrentCultureIgnoreCase)
            .Select(c => new CredentialItemViewModel(_main, c, this)).ToList();
        Apply();
    }

    partial void OnSearchChanged(string value) => Apply();
    partial void OnFilterChanged(string value) => Apply();

    void Apply()
    {
        var t = Search.Trim();
        Items.Clear();
        foreach (var c in _all.Where(c => Filter switch
                 {
                     "Todas" => true, "Favoritas" => c.Favorite,
                     _ => c.Issues.Any(i => Labels.HealthFilter(i) == Filter),
                 })
                 .Where(c => t.Length == 0 || new[] { c.Title, c.User, c.MachineName, c.Type, c.Service, c.Model.Url }.Any(s => s?.Contains(t, StringComparison.CurrentCultureIgnoreCase) == true)))
            Items.Add(c);
    }

    [RelayCommand]
    async Task Add()
    {
        var c = new Credential();
        if (!await _main.Dialogs.EditCredentialAsync(_main, c, isNew: true)) return;
        _main.Vault.Save(c);
        Refresh();
    }
}
