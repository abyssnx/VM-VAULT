using System.Windows;
using System.Windows.Input;
using VMVault.App.ViewModels;
using VMVault.Core.Model;

namespace VMVault.App.Views;

/// <summary>Ctrl+K palette: find a machine or credential and copy/open it without leaving the keyboard.</summary>
public partial class QuickPalette : Window
{
    public sealed record Item(string Glyph, string Title, string Subtitle, string Hint, Machine? Machine, Credential? Credential);

    const int MaxResults = 30;
    readonly MainViewModel _main;

    public QuickPalette(MainViewModel main, Window owner)
    {
        InitializeComponent();
        _main = main;
        Owner = owner;
        Loaded += (_, _) => { Query.Focus(); Update(); };
    }

    public static void Open(MainViewModel main, Window owner)
    {
        if (!main.Vault.IsUnlocked) return;
        new QuickPalette(main, owner).Show();
    }

    void OnQuery(object sender, System.Windows.Controls.TextChangedEventArgs e) => Update();

    void Update()
    {
        Results.ItemsSource = Search(Query.Text.Trim()).Take(MaxResults).ToList();
        Results.SelectedIndex = Results.Items.Count > 0 ? 0 : -1;
        Empty.Visibility = Results.Items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    IEnumerable<Item> Search(string q)
    {
        var vault = _main.Vault;
        var byId = vault.Machines.ToDictionary(m => m.Id);
        bool Has(string? s) => q.Length == 0 || (s?.Contains(q, StringComparison.CurrentCultureIgnoreCase) ?? false);

        // Credentials first: copying a password is the main reason to open the palette.
        foreach (var c in vault.Credentials.OrderByDescending(c => c.Favorite).ThenBy(c => c.Title, StringComparer.CurrentCultureIgnoreCase))
        {
            var m = c.MachineId is { } id && byId.TryGetValue(id, out var mm) ? mm : null;
            if (Has(c.Title) || Has(c.Username) || Has(c.Domain) || Has(c.Service) || Has(m?.Name) || Has(m?.PrimaryIp))
                yield return new(NavGlyph(NavPage.Credentials), $"{c.Title}", $"{c.QualifiedUser} · {m?.Name ?? "sin máquina"}", "Credencial", m, c);
        }
        foreach (var m in vault.Machines.OrderByDescending(m => m.Favorite).ThenBy(m => m.Name, StringComparer.CurrentCultureIgnoreCase))
        {
            if (Has(m.Name) || Has(m.Hostname) || m.AllIps.Any(Has) || m.Tags.Any(Has) || Has(m.Detected.OsType))
                yield return new(NavGlyph(NavPage.AllMachines), m.Name, $"{Labels.Hypervisor(m.Hypervisor)} · {m.PrimaryIp ?? "sin IP"}", "Máquina", m, null);
        }
    }

    string NavGlyph(NavPage p) => _main.Nav.First(n => n.Page == p).Glyph;

    void OnKey(object sender, KeyEventArgs e)
    {
        bool ctrl = Keyboard.Modifiers == ModifierKeys.Control;
        switch (e.Key)
        {
            case Key.Escape: Close(); break;
            case Key.Down: Move(1); break;
            case Key.Up: Move(-1); break;
            case Key.Enter: Activate(Results.SelectedItem as Item); break;
            case Key.U when ctrl: CopyUser(Results.SelectedItem as Item); break;
            case Key.O when ctrl: OpenMachine(Results.SelectedItem as Item); break;
            default: return;
        }
        e.Handled = true;
    }

    void Move(int d)
    {
        if (Results.Items.Count == 0) return;
        Results.SelectedIndex = Math.Clamp(Results.SelectedIndex + d, 0, Results.Items.Count - 1);
        Results.ScrollIntoView(Results.SelectedItem);
    }

    void OnDoubleClick(object sender, MouseButtonEventArgs e) => Activate(Results.SelectedItem as Item);

    void Activate(Item? it)
    {
        if (it is null) return;
        if (it.Credential is { } c)
        {
            if (c.Password.IsEmpty) { _main.Notify("Esta credencial no tiene contraseña."); return; }
            _main.Clipboard.CopySecret(_main.Vault.RevealPassword(c), "Contraseña");
            Close();
        }
        else OpenMachine(it);
    }

    void CopyUser(Item? it)
    {
        if (it?.Credential is not { } c) return;
        _main.Clipboard.CopyText(c.QualifiedUser, "Usuario");
        Close();
    }

    void OpenMachine(Item? it)
    {
        if (it?.Machine is not { } m) return;
        Close();
        Owner?.Activate();
        _main.OpenMachine(m);
    }

    bool _closing;
    protected override void OnClosing(System.ComponentModel.CancelEventArgs e) { _closing = true; base.OnClosing(e); }
    // Closing itself deactivates the window: calling Close again then would throw.
    void OnDeactivated(object? sender, EventArgs e) { if (IsLoaded && !_closing) Close(); }
}
