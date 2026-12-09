using System.Windows;
using VMVault.Core.Model;

namespace VMVault.App.Views;

/// <summary>Picks a lab template and its name; the caller creates the records.</summary>
public partial class LabTemplateWindow : Window
{
    LabTemplateWindow()
    {
        InitializeComponent();
        Owner = Application.Current.MainWindow;
        List.ItemsSource = LabTemplates.All;
    }

    LabTemplates.Template? Selected => List.SelectedItem as LabTemplates.Template;

    void OnSelected(object sender, RoutedEventArgs e)
    {
        CreateButton.IsEnabled = Selected is not null;
        DomainPanel.Visibility = Selected?.AsksDomain == true ? Visibility.Visible : Visibility.Collapsed;
    }

    void OnCreate(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(LabName.Text)) { LabName.Focus(); return; }
        DialogResult = true;
    }

    public static (LabTemplates.Template Template, string Name, string? Domain)? Ask()
    {
        var w = new LabTemplateWindow();
        return w.ShowDialog() == true && w.Selected is { } t ? (t, w.LabName.Text, t.AsksDomain ? w.Domain.Text : null) : null;
    }
}
