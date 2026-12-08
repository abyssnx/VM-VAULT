using System.Windows;
using VMVault.App.Services;
using VMVault.App.ViewModels;
using VMVault.Core.Model;
using VMVault.Security;

namespace VMVault.App.Views;

public partial class CredentialDialog : Window
{
    readonly MainViewModel _main;
    readonly Credential _c;
    readonly bool _isNew;

    CredentialDialog(MainViewModel main, Credential c, bool isNew)
    {
        InitializeComponent();
        _main = main; _c = c; _isNew = isNew;
        Owner = Application.Current.MainWindow;
        Header.Text = isNew ? "Nueva credencial" : "Editar credencial";

        TypeBox.ItemsSource = Enum.GetValues<AccountType>().Select(t => new KeyValuePair<AccountType, string>(t, Labels.Account(t))).ToList();
        TypeBox.SelectedValue = c.AccountType;
        MachineBox.ItemsSource = new[] { new KeyValuePair<Guid?, string>(null, "(sin máquina)") }
            .Concat(main.Vault.Machines.OrderBy(m => m.Name).Select(m => new KeyValuePair<Guid?, string>(m.Id, m.Name))).ToList();
        MachineBox.SelectedValue = c.MachineId;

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
        HistoryPanel.Visibility = c.History.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        Loaded += (_, _) => (isNew ? TitleBox : (UIElement)UserBox).Focus();
        Closed += (_, _) => { PasswordBox.Clear(); NotesBox.Clear(); };
    }

    public static bool Edit(MainViewModel main, Credential c, bool isNew) => new CredentialDialog(main, c, isNew).ShowDialog() == true;

    void OnGenerate(object sender, RoutedEventArgs e)
    {
        try
        {
            var pw = PasswordGenerator.Generate(new PasswordGeneratorOptions((int)LenSlider.Value, UpperBox.IsChecked == true, LowerBox.IsChecked == true,
                DigitBox.IsChecked == true, SymbolBox.IsChecked == true, AmbiguousBox.IsChecked == true));
            PasswordBox.Password = new string(pw); // PasswordBox only accepts string input
            Array.Clear(pw);
        }
        catch (ArgumentException ex) { MessageBox.Show(ex.Message, "Generador", MessageBoxButton.OK, MessageBoxImage.Information); }
    }

    void OnPasswordChanged(object sender, RoutedEventArgs e)
    {
        if (PasswordBox.SecurePassword.Length == 0) { PasswordHint.Text = _isNew ? "" : "Se conservará la contraseña actual."; return; }
        var chars = VaultService.ToChars(PasswordBox.SecurePassword);
        try
        {
            var (level, bits) = PasswordStrength.Evaluate(chars);
            PasswordHint.Text = $"Robustez: {Labels.Strength(level)} (~{bits:0} bits) · {chars.Length} caracteres";
        }
        finally { Array.Clear(chars); }
    }

    void OnCopyHistory(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is PasswordHistoryEntry h)
            _main.Clipboard.CopySecret(_main.Vault.RevealPassword(_c, h), "Contraseña anterior");
    }

    void OnSave(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(UserBox.Text) && string.IsNullOrWhiteSpace(TitleBox.Text))
        {
            MessageBox.Show("Indica al menos un nombre o un usuario.", "Credencial", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        int? port = null;
        if (!string.IsNullOrWhiteSpace(PortBox.Text))
        {
            if (!int.TryParse(PortBox.Text, out var p) || p is < 1 or > 65535) { MessageBox.Show("El puerto debe estar entre 1 y 65535.", "Credencial"); return; }
            port = p;
        }
        _c.Title = TitleBox.Text.Trim();
        _c.Username = UserBox.Text.Trim();
        _c.Domain = string.IsNullOrWhiteSpace(DomainBox.Text) ? null : DomainBox.Text.Trim();
        _c.AccountType = (AccountType)TypeBox.SelectedValue;
        _c.Service = string.IsNullOrWhiteSpace(ServiceBox.Text) ? null : ServiceBox.Text.Trim();
        _c.Port = port;
        _c.Url = string.IsNullOrWhiteSpace(UrlBox.Text) ? null : UrlBox.Text.Trim();
        _c.MachineId = MachineBox.SelectedValue as Guid?;
        _c.ExpiresUtc = ExpiresBox.SelectedDate?.ToUniversalTime();
        _c.Favorite = FavoriteBox.IsChecked == true;
        if (PasswordBox.SecurePassword.Length > 0) _main.Vault.SetPassword(_c, VaultService.ToChars(PasswordBox.SecurePassword));
        _main.Vault.SetNotes(_c, NotesBox.Text.ToCharArray());
        DialogResult = true;
    }
}
