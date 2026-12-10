using Avalonia.Controls;
using VMVault.Core.Model;
using VMVault.Presentation.Platform;

namespace VMVault.App.Views;

/// <summary>Picks a lab template and its name; the caller creates the records.</summary>
public partial class LabTemplateWindow : Window
{
    public LabTemplateWindow()
    {
        InitializeComponent();
        WindowFit.Attach(this);
        List.ItemsSource = LabTemplates.All;
        List.SelectionChanged += (_, _) =>
        {
            CreateButton.IsEnabled = Selected is not null;
            DomainPanel.IsVisible = Selected?.AsksDomain == true;
        };
        CancelButton.Click += (_, _) => Close();
        CreateButton.Click += (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(LabName.Text)) { LabName.Focus(); return; }
            if (Selected is { } t) Tag = new LabChoice(t, LabName.Text, t.AsksDomain ? Domain.Text : null);
            Close(Tag);
        };
    }

    LabTemplates.Template? Selected => List.SelectedItem as LabTemplates.Template;

    public static Task<LabChoice?> AskAsync() => DialogService.ShowModal<LabChoice>(new LabTemplateWindow());
}
