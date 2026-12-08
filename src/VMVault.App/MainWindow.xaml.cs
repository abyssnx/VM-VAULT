using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using VMVault.App.Services;
using VMVault.App.ViewModels;

namespace VMVault.App;

public partial class MainWindow : Window
{
    readonly SettingsService _settings;
    readonly MainViewModel _vm;
    bool _lockingHide;

    public MainWindow(MainViewModel vm, SettingsService settings)
    {
        InitializeComponent();
        DataContext = _vm = vm;
        _settings = settings;
        Application.Current.MainWindow = this;
        InputBindings.Add(new KeyBinding(new RelayCommandShim(() => { SearchBox.Focus(); SearchBox.SelectAll(); }), Key.F, ModifierKeys.Control));
        InputBindings.Add(new KeyBinding(new RelayCommandShim(() => Views.QuickPalette.Open(_vm, this)), Key.K, ModifierKeys.Control));
        StateChanged += OnStateChanged;
    }

    public void ShowFromTray()
    {
        Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
    }

    /// <summary>Hides the window while locked so no vault data stays on screen.</summary>
    public void HideForLock()
    {
        _lockingHide = true;
        Hide();
        _lockingHide = false;
    }

    void OnStateChanged(object? sender, EventArgs e)
    {
        if (WindowState != WindowState.Minimized || _lockingHide) return;
        if (_settings.Current.LockOnMinimize) _vm.Vault.Lock();
        else if (_settings.Current.MinimizeToTray) Hide();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (_settings.Current.MinimizeToTray)
        {
            // close button minimises to the tray; exit from the tray menu
            e.Cancel = true;
            Hide();
            return;
        }
        base.OnClosing(e);
        ((App)Application.Current).ExitApp();
    }

    sealed class RelayCommandShim(Action a) : ICommand
    {
        public event EventHandler? CanExecuteChanged { add { } remove { } }
        public bool CanExecute(object? p) => true;
        public void Execute(object? p) => a();
    }
}
