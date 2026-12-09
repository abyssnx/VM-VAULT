using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using VMVault.App.Views;
using VMVault.Core.Model;
using VMVault.Security;

namespace VMVault.App.ViewModels;

public sealed partial class CredentialItemViewModel : ObservableObject
{
    readonly MainViewModel _main;
    readonly IRefreshable? _owner;
    DispatcherTimer? _hideTimer;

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

    [RelayCommand] void CopyUser() => _main.Clipboard.CopyText(Model.QualifiedUser, "Usuario");
    [RelayCommand] void CopyUsername() => _main.Clipboard.CopyText(Model.Username, "Usuario");
    [RelayCommand] void CopyPassword() { if (HasPassword) _main.Clipboard.CopySecret(_main.Vault.RevealPassword(Model), "Contraseña"); }

    [RelayCommand]
    void ToggleReveal()
    {
        if (Revealed != null) { Hide(); return; }
        if (!HasPassword) return;
        var chars = _main.Vault.RevealPassword(Model);
        // shortcut: WPF text rendering needs a managed string; it is dropped after RevealSeconds (see SECURITY.md)
        Revealed = new string(chars);
        Array.Clear(chars);
        _hideTimer?.Stop();
        _hideTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(Math.Max(3, _main.Settings.Current.RevealSeconds)) };
        _hideTimer.Tick += (_, _) => Hide();
        _hideTimer.Start();
    }

    void Hide() { _hideTimer?.Stop(); Revealed = null; }

    [RelayCommand]
    void Edit()
    {
        if (!CredentialDialog.Edit(_main, Model, isNew: false)) return;
        _main.Vault.Save(Model);
        Changed();
        _owner?.Refresh();
    }

    [RelayCommand]
    void ToggleFavorite() { Model.Favorite = !Model.Favorite; _main.Vault.Save(Model); OnPropertyChanged(nameof(Favorite)); }

    [RelayCommand]
    void Delete()
    {
        if (MessageBox.Show($"¿Eliminar la credencial «{Title}»? Esta acción no se puede deshacer (salvo restaurando una copia).", "Eliminar credencial",
                MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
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
    void Add()
    {
        var c = new Credential();
        if (!CredentialDialog.Edit(_main, c, isNew: true)) return;
        _main.Vault.Save(c);
        Refresh();
    }
}
