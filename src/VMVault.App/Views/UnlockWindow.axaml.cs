using Avalonia.Controls;
using Avalonia.Interactivity;
using VMVault.Presentation;
using VMVault.Presentation.Services;
using VMVault.Security;

namespace VMVault.App.Views;

/// <summary>
/// Creates or unlocks the vault. The password box text is a managed string (Avalonia has no SecureString box): it is
/// copied to a char array for the vault and the box is cleared straight away (see SECURITY.md).
/// </summary>
public partial class UnlockWindow : Window
{
    readonly VaultService _vault = null!;
    readonly bool _create;
    public event Action? Unlocked;

    public UnlockWindow() => InitializeComponent();

    public UnlockWindow(VaultService vault)
    {
        InitializeComponent();
        _vault = vault;
        WindowFit.Attach(this);
        _create = !vault.Exists;
        Subtitle.Text = _create ? "Crea la contraseña maestra de tu bóveda" : "Bóveda bloqueada";
        Go.Content = _create ? "Crear bóveda" : "Desbloquear";
        CreatePanel.IsVisible = _create;
        Go.Click += OnGo;
        Password.TextChanged += OnPasswordChanged;
        Opened += async (_, _) => { Password.Focus(); await WaitThrottle(); Password.Focus(); };
        Closed += (_, _) => { Password.Text = ""; Confirm.Text = ""; };
    }

    void OnPasswordChanged(object? sender, TextChangedEventArgs e)
    {
        if (!_create) return;
        var chars = (Password.Text ?? "").ToCharArray();
        try
        {
            var (level, bits) = PasswordStrength.Evaluate(chars);
            Strength.Value = (int)level;
            StrengthText.Text = $"Robustez: {Labels.Strength(level)} (~{bits:0} bits)";
        }
        finally { Array.Clear(chars); }
    }

    async void OnGo(object? sender, RoutedEventArgs e)
    {
        Error.IsVisible = false;
        var text = Password.Text ?? "";
        if (text.Length == 0) { ShowError("Introduce la contraseña maestra."); return; }
        if (_create)
        {
            if (text.Length < 10) { ShowError("Usa al menos 10 caracteres."); return; }
            if (text != (Confirm.Text ?? "")) { ShowError("Las contraseñas no coinciden."); return; }
        }

        var throttle = _vault.Throttle;
        if (throttle.Remaining > TimeSpan.Zero) { await WaitThrottle(); return; }

        SetBusy(true);
        bool failed = false;
        var password = text.ToCharArray();
        try
        {
            if (_create) await _vault.CreateAsync(password);
            else await _vault.UnlockAsync(password);
            throttle.RegisterSuccess();
            Password.Text = ""; Confirm.Text = "";
            Unlocked?.Invoke();
            Close();
        }
        catch (WrongPasswordException) { throttle.RegisterFailure(); failed = true; ShowError("Contraseña maestra incorrecta."); Password.Text = ""; }
        catch (VaultException ex) { ShowError(ex.Message); }
        catch (IOException ex) { ShowError($"No se puede acceder al archivo de la bóveda: {ex.Message}"); }
        finally { Array.Clear(password); SetBusy(false); }
        if (failed) { await WaitThrottle(); Password.Focus(); }
    }

    /// <summary>Keeps the form disabled with a visible countdown while the throttle is active.</summary>
    async Task WaitThrottle()
    {
        var throttle = _vault.Throttle;
        if (throttle.Remaining <= TimeSpan.Zero) return;
        SetBusy(true);
        Busy.Opacity = 0;
        try
        {
            while (throttle.Remaining > TimeSpan.Zero && IsVisible)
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
        Busy.Opacity = busy ? 1 : 0;
    }

    void ShowError(string msg) { Error.Text = msg; Error.IsVisible = true; }
}
