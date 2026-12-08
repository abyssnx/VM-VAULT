using System.Security;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace VMVault.App.Views;

/// <summary>Small modal dialogs built in code (consistent look, no extra XAML files).</summary>
static class DialogFactory
{
    public static Window Create(string title, UIElement body, out Button ok, string okText = "Aceptar", Func<bool>? validate = null)
    {
        var okButton = new Button { Content = okText, IsDefault = true, MinWidth = 96, Margin = new Thickness(0, 0, 8, 0) };
        okButton.SetResourceReference(FrameworkElement.StyleProperty, "AccentButtonStyle");
        var cancel = new Button { Content = "Cancelar", IsCancel = true, MinWidth = 96 };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 20, 0, 0), Children = { okButton, cancel } };
        var root = new StackPanel { Margin = new Thickness(24), Children = { body, buttons } };
        var w = new Window
        {
            Title = title, Content = root, Width = 420, SizeToContent = SizeToContent.Height, ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, ShowInTaskbar = false,
            Owner = Application.Current.Windows.OfType<Window>().FirstOrDefault(x => x.IsActive) ?? Application.Current.MainWindow,
        };
        w.SetResourceReference(Control.BackgroundProperty, "PageBrush");
        w.SetResourceReference(Control.ForegroundProperty, "TextBrush");
        okButton.Click += (_, _) => { if (validate?.Invoke() != false) w.DialogResult = true; };
        ok = okButton;
        return w;
    }

    public static TextBlock Label(string text) => new() { Text = text, Margin = new Thickness(0, 8, 0, 4), TextWrapping = TextWrapping.Wrap };
}

public static class InputDialog
{
    public static string? Ask(string title, string label, string initial)
    {
        var box = new TextBox { Text = initial };
        var w = DialogFactory.Create(title, new StackPanel { Children = { DialogFactory.Label(label), box } }, out _);
        w.Loaded += (_, _) => { box.Focus(); box.SelectAll(); };
        return w.ShowDialog() == true ? box.Text : null;
    }
}

public static class PasswordPrompt
{
    /// <summary>Returns a SecureString the caller must dispose, or null if cancelled.</summary>
    public static SecureString? Ask(string title, string label)
    {
        var box = new PasswordBox();
        var w = DialogFactory.Create(title, new StackPanel { Children = { DialogFactory.Label(label), box } }, out _);
        w.Loaded += (_, _) => box.Focus();
        var ok = w.ShowDialog() == true;
        var result = ok ? box.SecurePassword.Copy() : null;
        box.Clear();
        return result;
    }
}

public static class ChangePasswordDialog
{
    public static (SecureString Current, SecureString Next)? Ask()
    {
        var cur = new PasswordBox(); var a = new PasswordBox(); var b = new PasswordBox();
        var error = new TextBlock { Margin = new Thickness(0, 8, 0, 0), TextWrapping = TextWrapping.Wrap };
        error.SetResourceReference(TextBlock.ForegroundProperty, "DangerBrush");
        var body = new StackPanel
        {
            Children =
            {
                DialogFactory.Label("Contraseña maestra actual"), cur,
                DialogFactory.Label("Nueva contraseña maestra (mínimo 10 caracteres)"), a,
                DialogFactory.Label("Repite la nueva contraseña"), b, error,
            }
        };
        var w = DialogFactory.Create("Cambiar contraseña maestra", body, out _, "Cambiar", () =>
        {
            var x = Services.VaultService.ToChars(a.SecurePassword);
            var y = Services.VaultService.ToChars(b.SecurePassword);
            bool same = x.AsSpan().SequenceEqual(y);
            Array.Clear(x); Array.Clear(y);
            if (a.SecurePassword.Length < 10) { error.Text = "La nueva contraseña debe tener al menos 10 caracteres."; return false; }
            if (!same) { error.Text = "Las contraseñas nuevas no coinciden."; return false; }
            return true;
        });
        w.Loaded += (_, _) => cur.Focus();
        var result = w.ShowDialog() == true ? (cur.SecurePassword.Copy(), a.SecurePassword.Copy()) : ((SecureString, SecureString)?)null;
        cur.Clear(); a.Clear(); b.Clear();
        return result;
    }
}
