using Avalonia.Controls;
using Avalonia.Input;
using VMVault.Presentation.Services;
using VMVault.Presentation.ViewModels;

namespace VMVault.App;

public partial class MainWindow : Window
{
    readonly SettingsService _settings;
    readonly MainViewModel _vm;
    bool _lockingHide;

    /// <summary>Designer and XAML loader only.</summary>
    public MainWindow() { InitializeComponent(); _settings = null!; _vm = null!; }

    public MainWindow(MainViewModel vm, SettingsService settings)
    {
        InitializeComponent();
        DataContext = _vm = vm;
        WindowFit.Attach(this, maximizeIfTooBig: true);
        _settings = settings;
        KeyBindings.Add(new KeyBinding { Gesture = new KeyGesture(Key.F, KeyModifiers.Control), Command = new Shim(() => { SearchBox.Focus(); SearchBox.SelectAll(); }) });
        KeyBindings.Add(new KeyBinding { Gesture = new KeyGesture(Key.K, KeyModifiers.Control), Command = new Shim(() => vm.Dialogs.OpenQuickPalette(vm)) });
        PropertyChanged += (_, e) => { if (e.Property == WindowStateProperty) OnStateChanged(); };
        Closing += OnClosing;
        // rebuilding the sidebar items drops the ListBox selection; re-apply it once the items are realised
        void SyncNav() => Avalonia.Threading.Dispatcher.UIThread.Post(() => Nav.SelectedValue = vm.CurrentNav, Avalonia.Threading.DispatcherPriority.Background);
        Opened += (_, _) => SyncNav();
        vm.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(MainViewModel.CurrentNav)) SyncNav(); };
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

    void OnStateChanged()
    {
        if (WindowState != WindowState.Minimized || _lockingHide) return;
        if (_settings.Current.LockOnMinimize) _vm.Vault.Lock();
        else if (_settings.Current.MinimizeToTray && App.HasTray) Hide();
    }

    void OnClosing(object? sender, WindowClosingEventArgs e)
    {
        if (_settings.Current.MinimizeToTray && App.HasTray && !App.Exiting)
        {
            // close button minimises to the notification area; exit from its menu
            e.Cancel = true;
            Hide();
            return;
        }
        if (!App.Exiting) ((App)Avalonia.Application.Current!).ExitApp();
    }

    sealed class Shim(Action a) : System.Windows.Input.ICommand
    {
        public event EventHandler? CanExecuteChanged { add { } remove { } }
        public bool CanExecute(object? p) => true;
        public void Execute(object? p) => a();
    }
}
