using Avalonia.Controls;
using Avalonia.Interactivity;
using VMVault.Core.Model;
using VMVault.Presentation;
using VMVault.Presentation.ViewModels;
using VMVault.Security;

namespace VMVault.App.Views;

public partial class CredentialDialog : Window
{
    readonly MainViewModel _main = null!;
    readonly Credential _c = null!;
    readonly bool _isNew;

    public CredentialDialog() => InitializeComponent();

    CredentialDialog(MainViewModel main, Credential c, bool isNew)
    {
        InitializeComponent();
        _main = main; _c = c; _isNew = isNew;
        WindowFit.Attach(this);
        Header.Text = isNew ? "Nueva credencial" : "Editar credencial";

        var types = Enum.GetValues<AccountType>().Select(t => new KeyValuePair<AccountType, string>(t, Labels.Account(t))).ToList();
        TypeBox.ItemsSource = types;
        TypeBox.SelectedItem = types.First(t => t.Key == c.AccountType);
        var machines = new[] { new KeyValuePair<Guid?, string>(null, "(sin máquina)") }
            .Concat(main.Vault.Machines.OrderBy(m => m.Name).Select(m => new KeyValuePair<Guid?, string>(m.Id, m.Name))).ToList();
        MachineBox.ItemsSource = machines;
        MachineBox.SelectedItem = machines.FirstOrDefault(m => m.Key == c.MachineId);

        TitleBox.Text = c.Title; UserBox.Text = c.Username; DomainBox.Text = c.Domain ?? "";
        ServiceBox.Text = c.Service ?? ""; PortBox.Text = c.Port?.ToString() ?? ""; UrlBox.Text = c.Url ?? "";
        ExpiresBox.SelectedDate = c.ExpiresUtc?.ToLocalTime();
        FavoriteBox.IsChecked = c.Favorite;
        if (!c.PrivateNotes.IsEmpty)
        {
            var notes = main.Vault.RevealNotes(c);
            NotesBox.Text = new string(notes);
            Array.Clear(notes);
        }
        PasswordHint.Text = isNew || c.Password.IsEmpty ? "" : "Déjala vacía para conservar la contraseña actual. Al cambiarla, la anterior pasa al historial cifrado.";
        HistoryList.ItemsSource = c.History;
        HistoryPanel.IsVisible = c.History.Count > 0;

        GenerateButton.Click += OnGenerate;
        PasswordBox.TextChanged += OnPasswordChanged;
        SaveButton.Click += OnSave;
        CancelButton.Click += (_, _) => Close(false);
        Opened += (_, _) => (isNew ? TitleBox : UserBox).Focus();
        Closed += (_, _) => { PasswordBox.Text = ""; NotesBox.Text = ""; };
    }

    public static async Task<bool> EditAsync(MainViewModel main, Credential c, bool isNew) =>
        await DialogService.ShowModal<bool>(new CredentialDialog(main, c, isNew));

    void OnGenerate(object? sender, RoutedEventArgs e)
    {
        try
        {
            var pw = PasswordGenerator.Generate(new PasswordGeneratorOptions((int)LenSlider.Value, UpperBox.IsChecked == true, LowerBox.IsChecked == true,
                DigitBox.IsChecked == true, SymbolBox.IsChecked == true, AmbiguousBox.IsChecked == true));
            PasswordBox.Text = new string(pw); // text boxes only accept string input
            Array.Clear(pw);
        }
        catch (ArgumentException ex) { ShowError(ex.Message); }
    }

    void OnPasswordChanged(object? sender, TextChangedEventArgs e)
    {
        var text = PasswordBox.Text ?? "";
        if (text.Length == 0) { PasswordHint.Text = _isNew ? "" : "Se conservará la contraseña actual."; return; }
        var chars = text.ToCharArray();
        try
        {
            var (level, bits) = PasswordStrength.Evaluate(chars);
            PasswordHint.Text = $"Robustez: {Labels.Strength(level)} (~{bits:0} bits) · {chars.Length} caracteres";
        }
        finally { Array.Clear(chars); }
    }

    void OnCopyHistory(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.Tag is PasswordHistoryEntry h)
            _ = _main.Clipboard.CopySecretAsync(_main.Vault.RevealPassword(_c, h), "Contraseña anterior");
    }

    void ShowError(string msg) { Error.Text = msg; Error.IsVisible = true; }

    void OnSave(object? sender, RoutedEventArgs e)
    {
        Error.IsVisible = false;
        if (string.IsNullOrWhiteSpace(UserBox.Text) && string.IsNullOrWhiteSpace(TitleBox.Text)) { ShowError("Indica al menos un nombre o un usuario."); return; }
        int? port = null;
        if (!string.IsNullOrWhiteSpace(PortBox.Text))
        {
            if (!int.TryParse(PortBox.Text, out var p) || p is < 1 or > 65535) { ShowError("El puerto debe estar entre 1 y 65535."); return; }
            port = p;
        }
        _c.Title = (TitleBox.Text ?? "").Trim();
        _c.Username = (UserBox.Text ?? "").Trim();
        _c.Domain = string.IsNullOrWhiteSpace(DomainBox.Text) ? null : DomainBox.Text.Trim();
        _c.AccountType = TypeBox.SelectedItem is KeyValuePair<AccountType, string> t ? t.Key : AccountType.Custom;
        _c.Service = string.IsNullOrWhiteSpace(ServiceBox.Text) ? null : ServiceBox.Text.Trim();
        _c.Port = port;
        _c.Url = string.IsNullOrWhiteSpace(UrlBox.Text) ? null : UrlBox.Text.Trim();
        _c.MachineId = MachineBox.SelectedItem is KeyValuePair<Guid?, string> m ? m.Key : null;
        _c.ExpiresUtc = ExpiresBox.SelectedDate?.ToUniversalTime();
        _c.Favorite = FavoriteBox.IsChecked == true;
        if (!string.IsNullOrEmpty(PasswordBox.Text)) _main.Vault.SetPassword(_c, PasswordBox.Text.ToCharArray());
        _main.Vault.SetNotes(_c, (NotesBox.Text ?? "").ToCharArray());
        Tag = true;
        Close(true);
    }
}
