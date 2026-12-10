using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using VMVault.App.Views;
using VMVault.Core.Model;
using VMVault.Presentation.Platform;
using VMVault.Presentation.Services;
using VMVault.Presentation.ViewModels;

namespace VMVault.App;

/// <summary>Modal dialogs for the view models. Small dialogs are built in code with one consistent look.</summary>
public sealed class DialogService : IDialogService
{
    /// <summary>Shows <paramref name="w"/> modally over the active window (or on its own when VM Vault has no visible window).</summary>
    public static async Task<T?> ShowModal<T>(Window w)
    {
        var owner = OpenWindows.Owner;
        if (owner is not null && owner != w) return await w.ShowDialog<T?>(owner);
        var done = new TaskCompletionSource<T?>();
        w.Closed += (_, _) => done.TrySetResult(w.Tag is T t ? t : default);
        w.Show();
        return await done.Task;
    }

    static Window Create(string title, Control body, string okText, Func<bool>? validate, out Button ok, bool showCancel = true, double width = 420, string cancelText = "Cancelar")
    {
        var okButton = new Button { Content = okText, IsDefault = true, MinWidth = 96, Margin = new Thickness(0, 0, showCancel ? 8 : 0, 0) };
        okButton.Classes.Add("accent");
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 20, 0, 0) };
        buttons.Children.Add(okButton);
        var w = new Window
        {
            Title = title, Width = width, SizeToContent = SizeToContent.Height, CanResize = false, ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = new StackPanel { Margin = new Thickness(24), Children = { body, buttons } },
        };
        if (showCancel)
        {
            var cancel = new Button { Content = cancelText, IsCancel = true, MinWidth = 96 };
            cancel.Click += (_, _) => w.Close(false);
            buttons.Children.Add(cancel);
        }
        okButton.Click += (_, _) => { if (validate?.Invoke() != false) { w.Tag = true; w.Close(true); } };
        w.KeyDown += (_, e) => { if (e.Key == Key.Escape) w.Close(false); };
        ok = okButton;
        return w;
    }

    static TextBlock Label(string text) => new() { Text = text, Margin = new Thickness(0, 8, 0, 4), TextWrapping = TextWrapping.Wrap };

    public async Task<bool> ConfirmAsync(string title, string message, bool warning = false, string yes = "Sí", string no = "No")
    {
        var body = new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap };
        var w = Create(title, body, yes, null, out var ok, width: 480, cancelText: no);
        if (warning) { ok.Classes.Remove("accent"); ok.Classes.Add("danger"); ok.IsDefault = false; } // risky actions are never the default
        return await ShowModal<bool>(w);
    }

    public async Task AlertAsync(string title, string message, bool error = false)
    {
        var body = new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap };
        if (error) body.Classes.Add("danger");
        await ShowModal<bool>(Create(title, body, "Aceptar", null, out _, showCancel: false, width: 480));
    }

    public async Task<string?> AskTextAsync(string title, string label, string initial)
    {
        var box = new TextBox { Text = initial };
        var w = Create(title, new StackPanel { Children = { Label(label), box } }, "Aceptar", null, out _);
        w.Opened += (_, _) => { box.Focus(); box.SelectAll(); };
        return await ShowModal<bool>(w) ? box.Text : null;
    }

    public async Task<char[]?> AskPasswordAsync(string title, string label)
    {
        var box = PasswordField();
        var w = Create(title, new StackPanel { Children = { Label(label), box } }, "Aceptar", null, out _);
        w.Opened += (_, _) => box.Focus();
        var ok = await ShowModal<bool>(w);
        var result = ok ? (box.Text ?? "").ToCharArray() : null;
        box.Text = "";
        return result;
    }

    public async Task<(char[] Current, char[] Next)?> AskNewMasterPasswordAsync()
    {
        TextBox cur = PasswordField(), a = PasswordField(), b = PasswordField();
        var error = new TextBlock { Margin = new Thickness(0, 8, 0, 0), TextWrapping = TextWrapping.Wrap };
        error.Classes.Add("danger");
        var body = new StackPanel
        {
            Children =
            {
                Label("Contraseña maestra actual"), cur,
                Label("Nueva contraseña maestra (mínimo 10 caracteres)"), a,
                Label("Repite la nueva contraseña"), b, error,
            }
        };
        var w = Create("Cambiar contraseña maestra", body, "Cambiar", () =>
        {
            if ((a.Text ?? "").Length < 10) { error.Text = "La nueva contraseña debe tener al menos 10 caracteres."; return false; }
            if (a.Text != b.Text) { error.Text = "Las contraseñas nuevas no coinciden."; return false; }
            return true;
        }, out _);
        w.Opened += (_, _) => cur.Focus();
        var ok = await ShowModal<bool>(w);
        (char[], char[])? result = ok ? ((cur.Text ?? "").ToCharArray(), (a.Text ?? "").ToCharArray()) : null;
        cur.Text = a.Text = b.Text = "";
        return result;
    }

    public static TextBox PasswordField() => new() { PasswordChar = '•', Classes = { "revealPasswordButton" } };

    static IStorageProvider Storage => (OpenWindows.Owner ?? OpenWindows.All.FirstOrDefault())?.StorageProvider
        ?? throw new InvalidOperationException("No hay ninguna ventana abierta.");

    public async Task<string?> SaveFileAsync(string title, string suggestedName, string filterName, string extension)
    {
        var file = await Storage.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = title, SuggestedFileName = suggestedName, DefaultExtension = extension, ShowOverwritePrompt = true,
            FileTypeChoices = [new FilePickerFileType($"{filterName} (*.{extension})") { Patterns = [$"*.{extension}"] }],
        });
        return file?.TryGetLocalPath();
    }

    public async Task<string?> OpenFileAsync(string title, string filterName, IReadOnlyList<string> extensions, string? startFolder = null)
    {
        var options = new FilePickerOpenOptions
        {
            Title = title, AllowMultiple = false,
            FileTypeFilter =
            [
                new FilePickerFileType($"{filterName} ({string.Join(";", extensions.Select(e => "*." + e))})") { Patterns = extensions.Select(e => "*." + e).ToList() },
                new FilePickerFileType("Todos los archivos") { Patterns = ["*"] },
            ],
        };
        if (startFolder is not null) options.SuggestedStartLocation = await Storage.TryGetFolderFromPathAsync(new Uri(Path.GetFullPath(startFolder)));
        var files = await Storage.OpenFilePickerAsync(options);
        return files.Count > 0 ? files[0].TryGetLocalPath() : null;
    }

    public async Task<string?> PickFolderAsync(string title)
    {
        var folders = await Storage.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = title, AllowMultiple = false });
        return folders.Count > 0 ? folders[0].TryGetLocalPath() : null;
    }

    public Task<bool> EditCredentialAsync(MainViewModel main, Credential credential, bool isNew) => CredentialDialog.EditAsync(main, credential, isNew);
    public Task<LabChoice?> PickLabTemplateAsync() => LabTemplateWindow.AskAsync();

    public async Task<ServerChoice?> AddServerAsync()
    {
        var types = new ComboBox
        {
            ItemsSource = ServerEndpoints.All, SelectedIndex = 0, HorizontalAlignment = HorizontalAlignment.Stretch,
            ItemTemplate = new Avalonia.Controls.Templates.FuncDataTemplate<ServerEndpoints.Info>((i, _) => new TextBlock { Text = i?.Title }),
        };
        AutomationProperties.SetName(types, "Tipo de servidor");
        var name = new TextBox { PlaceholderText = "p. ej. pve01" };
        AutomationProperties.SetName(name, "Nombre");
        var address = new TextBox { PlaceholderText = "192.168.1.10, pve.lab.local o https://…" };
        AutomationProperties.SetName(address, "Dirección");
        address.Classes.Add("mono");
        var hint = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) };
        hint.Classes.Add("muted"); hint.Classes.Add("small");
        var preview = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0) };
        preview.Classes.Add("small");
        var error = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) };
        error.Classes.Add("danger");

        ServerType SelectedType() => (types.SelectedItem as ServerEndpoints.Info)?.Type ?? ServerType.Other;
        void Update()
        {
            hint.Text = ServerEndpoints.For(SelectedType()).Hint;
            var url = string.IsNullOrWhiteSpace(address.Text) ? null : ServerEndpoints.BuildUrl(SelectedType(), address.Text, out _);
            preview.Text = url is null ? "" : $"Se abrirá: {url}";
            error.Text = "";
        }
        types.SelectionChanged += (_, _) => Update();
        address.TextChanged += (_, _) => Update();
        Update();

        string? result = null;
        var body = new StackPanel
        {
            Children =
            {
                Label("Tipo"), types, hint,
                Label("Nombre"), name,
                Label("IP, nombre del equipo o URL de la interfaz web"), address, preview, error,
                new TextBlock { Text = "El usuario y la contraseña se guardan después como credencial cifrada; no los incluyas en la dirección.",
                    TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 12, 0, 0), Classes = { "muted", "small" } },
            }
        };
        var w = Create("Añadir servidor", body, "Añadir", () =>
        {
            result = ServerEndpoints.BuildUrl(SelectedType(), address.Text, out var msg);
            if (result is null) { error.Text = msg; return false; }
            if (string.IsNullOrWhiteSpace(name.Text)) name.Text = ServerEndpoints.HostOf(result);
            return true;
        }, out _, width: 480);
        w.Opened += (_, _) => types.Focus();
        return await ShowModal<bool>(w) && result is not null ? new ServerChoice(name.Text!.Trim(), SelectedType(), result) : null;
    }
    public Task ShowPersonalizationAsync(MainViewModel main) => PersonalizeWindow.ShowForAsync(main);
    public void OpenQuickPalette(MainViewModel main) => QuickPalette.Open(main);
}
