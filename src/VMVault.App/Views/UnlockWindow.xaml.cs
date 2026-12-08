using System.Windows;
using System.Windows.Input;
using VMVault.App.Services;
using VMVault.Security;

namespace VMVault.App.Views;

public partial class UnlockWindow : Window
{
    readonly VaultService _vault;
    readonly bool _create;
    public event Action? Unlocked;

    public UnlockWindow(VaultService vault)
    {
        InitializeComponent();
        _vault = vault;
        _create = !vault.Exists;
        Subtitle.Text = _create ? "Crea la contraseña maestra de tu bóveda" : "Bóveda bloqueada";
        Go.Content = _create ? "Crear bóveda" : "Desbloquear";
        CreatePanel.Visibility = _create ? Visibility.Visible : Visibility.Collapsed;
        Loaded += async (_, _) => { Password.Focus(); await WaitThrottle(); Password.Focus(); };
    }

    void OnKeyDown(object sender, KeyEventArgs e) { if (e.Key == Key.Enter) OnGo(sender, e); }

    void OnPasswordChanged(object sender, RoutedEventArgs e)
    {
        if (!_create) return;
        var chars = VaultService.ToChars(Password.SecurePassword);
        try
        {
            var (level, bits) = PasswordStrength.Evaluate(chars);
            Strength.Value = (int)level;
            StrengthText.Text = $"Robustez: {Labels.Strength(level)} (~{bits:0} bits)";
        }
        finally { Array.Clear(chars); }
    }

    async void OnGo(object sender, RoutedEventArgs e)
    {
        Error.Visibility = Visibility.Collapsed;
        if (Password.SecurePassword.Length == 0) { ShowError("Introduce la contraseña maestra."); return; }
        if (_create)
        {
            if (Password.SecurePassword.Length < 10) { ShowError("Usa al menos 10 caracteres."); return; }
            var a = VaultService.ToChars(Password.SecurePassword);
            var b = VaultService.ToChars(Confirm.SecurePassword);
            bool same = a.AsSpan().SequenceEqual(b);
            Array.Clear(a); Array.Clear(b);
            if (!same) { ShowError("Las contraseñas no coinciden."); return; }
        }

        var throttle = _vault.Throttle;
        if (throttle.Remaining > TimeSpan.Zero) { await WaitThrottle(); return; }

        SetBusy(true);
        bool failed = false;
        try
        {
            if (_create) await _vault.CreateAsync(Password.SecurePassword);
            else await _vault.UnlockAsync(Password.SecurePassword);
            throttle.RegisterSuccess();
            Password.Clear(); Confirm.Clear();
            Unlocked?.Invoke();
            Close();
        }
        catch (WrongPasswordException) { throttle.RegisterFailure(); failed = true; ShowError("Contraseña maestra incorrecta."); Password.Clear(); }
        catch (VaultException ex) { ShowError(ex.Message); }
        catch (System.IO.IOException ex) { ShowError($"No se puede acceder al archivo de la bóveda: {ex.Message}"); }
        finally { SetBusy(false); }
        if (failed) { await WaitThrottle(); Password.Focus(); }
    }

    /// <summary>Keeps the form disabled with a visible countdown while the throttle is active.</summary>
    async Task WaitThrottle()
    {
        var throttle = _vault.Throttle;
        if (throttle.Remaining <= TimeSpan.Zero) return;
        SetBusy(true);
        Busy.Visibility = Visibility.Hidden;
        try
        {
            while (throttle.Remaining > TimeSpan.Zero && IsLoaded)
            {
                ShowError($"Contraseña maestra incorrecta ({throttle.Failures} intentos). Espera {Math.Ceiling(throttle.Remaining.TotalSeconds):0} s.");
                await Task.Delay(250);
            }
        }
        finally { SetBusy(false); }
        Error.Text = $"Contraseña maestra incorrecta ({throttle.Failures} intentos). Puedes volver a intentarlo.";
    }

    void SetBusy(bool busy)
    {
        Go.IsEnabled = Password.IsEnabled = Confirm.IsEnabled = !busy;
        Busy.Visibility = busy ? Visibility.Visible : Visibility.Hidden;
    }

    void ShowError(string msg) { Error.Text = msg; Error.Visibility = Visibility.Visible; }
}
