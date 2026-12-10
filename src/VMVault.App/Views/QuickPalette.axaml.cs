using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using VMVault.Core.Model;
using VMVault.Presentation;
using VMVault.Presentation.ViewModels;

namespace VMVault.App.Views;

/// <summary>Ctrl+K palette: find a machine or credential and copy/open it without leaving the keyboard.</summary>
public partial class QuickPalette : Window
{
    public sealed record Item(string Glyph, string Title, string Subtitle, string Hint, Machine? Machine, Credential? Credential);

    const int MaxResults = 30;
    readonly MainViewModel _main = null!;
    bool _closing;

    public QuickPalette() => InitializeComponent();

    QuickPalette(MainViewModel main)
    {
        InitializeComponent();
        _main = main;
        Query.TextChanged += (_, _) => Update();
        Results.DoubleTapped += (_, _) => Activate(Results.SelectedItem as Item);
        AddHandler(KeyDownEvent, OnKey, RoutingStrategies.Tunnel);
        Opened += (_, _) => { Query.Focus(); Update(); };
        Closing += (_, _) => _closing = true;
        // Clicking elsewhere closes the palette. Closing itself deactivates the window: closing again would throw.
        Deactivated += (_, _) => { if (!_closing) Close(); };
    }

    public static void Open(MainViewModel main)
    {
        if (!main.Vault.IsUnlocked || OpenWindows.All.OfType<QuickPalette>().Any()) return;
        var p = new QuickPalette(main);
        if (OpenWindows.Owner is { } owner) p.Show(owner); else p.Show();
    }

    void Update()
    {
        var items = Search((Query.Text ?? "").Trim()).Take(MaxResults).ToList();
        Results.ItemsSource = items;
        Results.SelectedIndex = items.Count > 0 ? 0 : -1;
        Empty.IsVisible = items.Count == 0;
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
                yield return new(NavGlyph(m.IsServer ? NavPage.Servers : NavPage.AllMachines), m.Name, $"{Labels.Kind(m)} · {m.PrimaryIp ?? m.Hostname ?? "sin IP"}", m.IsServer ? "Servidor" : "Máquina", m, null);
        }
    }

    string NavGlyph(NavPage p) => _main.Nav.First(n => n.Page == p).Glyph;

    void OnKey(object? sender, KeyEventArgs e)
    {
        bool ctrl = e.KeyModifiers == KeyModifiers.Control;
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
        if (Results.ItemCount == 0) return;
        Results.SelectedIndex = Math.Clamp(Results.SelectedIndex + d, 0, Results.ItemCount - 1);
        if (Results.SelectedItem is { } it) Results.ScrollIntoView(it);
    }

    async void Activate(Item? it)
    {
        if (it is null) return;
        if (it.Credential is { } c)
        {
            if (c.Password.IsEmpty) { _main.Notify("Esta credencial no tiene contraseña."); return; }
            await _main.Clipboard.CopySecretAsync(_main.Vault.RevealPassword(c), "Contraseña");
            Close();
        }
        else OpenMachine(it);
    }

    async void CopyUser(Item? it)
    {
        if (it?.Credential is not { } c) return;
        await _main.Clipboard.CopyTextAsync(c.QualifiedUser, "Usuario");
        Close();
    }

    void OpenMachine(Item? it)
    {
        if (it?.Machine is not { } m) return;
        var owner = Owner as Window;
        Close();
        owner?.Activate();
        _main.OpenMachine(m);
    }
}
