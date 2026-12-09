using System.Windows;
using VMVault.App.ViewModels;

namespace VMVault.App.Views;

/// <summary>First-run assistant (also reachable from Configuración): presets plus the personalization options.</summary>
public partial class PersonalizeWindow : Window
{
    readonly MainViewModel _main;

    PersonalizeWindow(MainViewModel main)
    {
        InitializeComponent();
        _main = main;
        DataContext = new PersonalizationViewModel(main);
        Owner = Application.Current.MainWindow;
        Closed += (_, _) =>
        {
            // Closed by a vault lock: ask again after the next unlock.
            if (!_main.Vault.IsUnlocked) return;
            _main.Settings.Current.PersonalizationDone = true;
            _main.Settings.Save();
            if (_main.CurrentPage is not ViewModels.SettingsViewModel) _main.Navigate(_main.StartPage);
        };
    }

    public static void ShowFor(MainViewModel main)
    {
        if (Application.Current.Windows.OfType<PersonalizeWindow>().Any()) return; // tray restore while already open
        new PersonalizeWindow(main).ShowDialog();
    }

    void OnClose(object sender, RoutedEventArgs e) => Close();
}
