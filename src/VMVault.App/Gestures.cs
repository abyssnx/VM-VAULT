using System.Windows.Input;
using Avalonia;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace VMVault.App;

/// <summary>Attached commands for gestures that Avalonia controls do not expose as commands (double tap, Enter).</summary>
public static class Gestures
{
    public static readonly AttachedProperty<ICommand?> DoubleTapProperty =
        AvaloniaProperty.RegisterAttached<InputElement, ICommand?>("DoubleTap", typeof(Gestures));
    public static readonly AttachedProperty<ICommand?> EnterProperty =
        AvaloniaProperty.RegisterAttached<InputElement, ICommand?>("Enter", typeof(Gestures));

    static Gestures()
    {
        DoubleTapProperty.Changed.AddClassHandler<InputElement>((e, _) =>
        {
            e.DoubleTapped -= OnDoubleTapped;
            e.DoubleTapped += OnDoubleTapped;
        });
        EnterProperty.Changed.AddClassHandler<InputElement>((e, _) =>
        {
            e.RemoveHandler(InputElement.KeyDownEvent, OnKeyDown);
            e.AddHandler(InputElement.KeyDownEvent, OnKeyDown, RoutingStrategies.Tunnel);
        });
    }

    public static void SetDoubleTap(InputElement e, ICommand? value) => e.SetValue(DoubleTapProperty, value);
    public static ICommand? GetDoubleTap(InputElement e) => e.GetValue(DoubleTapProperty);
    public static void SetEnter(InputElement e, ICommand? value) => e.SetValue(EnterProperty, value);
    public static ICommand? GetEnter(InputElement e) => e.GetValue(EnterProperty);

    static void OnDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (sender is InputElement el && GetDoubleTap(el) is { } cmd && cmd.CanExecute(null)) { cmd.Execute(null); e.Handled = true; }
    }

    static void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && e.KeyModifiers == KeyModifiers.None && sender is InputElement el && GetEnter(el) is { } cmd && cmd.CanExecute(null))
        { cmd.Execute(null); e.Handled = true; }
    }
}
