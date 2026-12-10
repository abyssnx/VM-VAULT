using Avalonia.Markup.Xaml;
using Avalonia.Controls.Templates;

namespace VMVault.App.Views;

/// <summary>Page views: one DataTemplate per page view model (registered in App.Initialize).</summary>
public partial class Pages : DataTemplates
{
    public Pages() => AvaloniaXamlLoader.Load(this);
}
