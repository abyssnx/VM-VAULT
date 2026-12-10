using Avalonia.Controls;
using VMVault.Presentation.ViewModels;

namespace VMVault.App.Views;

/// <summary>First-run assistant (also reachable from Configuración): presets plus the personalization options.</summary>
public partial class PersonalizeWindow : Window
{
    public PersonalizeWindow() => InitializeComponent();

    PersonalizeWindow(MainViewModel main)
    {
        InitializeComponent();
        DataContext = new PersonalizationViewModel(main);
        WindowFit.Attach(this);
        KeepButton.Click += (_, _) => Close();
        StartButton.Click += (_, _) => Close();
        Closed += (_, _) =>
        {
            // Closed by a vault lock: ask again after the next unlock.
            if (!main.Vault.IsUnlocked) return;
            main.Settings.Current.PersonalizationDone = true;
            main.Settings.Save();
            if (main.CurrentPage is not SettingsViewModel) main.Navigate(main.StartPage);
        };
    }

    public static async Task ShowForAsync(MainViewModel main)
    {
        if (OpenWindows.All.OfType<PersonalizeWindow>().Any()) return; // tray restore while already open
        await DialogService.ShowModal<object>(new PersonalizeWindow(main));
    }
}
