using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace AtelierDofus.App.Views;

public static class OnLeave
{
    public static readonly DependencyProperty CommandProperty = DependencyProperty.RegisterAttached("Command", typeof(ICommand), typeof(OnLeave), new(null, OnCommandChanged));

    public static ICommand? GetCommand(TextBox box) => (ICommand?)box.GetValue(CommandProperty);

    public static void SetCommand(TextBox box, ICommand? command) => box.SetValue(CommandProperty, command);

    private static void OnCommandChanged(DependencyObject target, DependencyPropertyChangedEventArgs change)
    {
        var box = (TextBox)target;
        box.LostKeyboardFocus -= OnLostFocus;
        box.KeyDown -= OnKeyDown;
        if (change.NewValue is null) return;
        box.LostKeyboardFocus += OnLostFocus;
        box.KeyDown += OnKeyDown;
    }

    private static void OnLostFocus(object sender, KeyboardFocusChangedEventArgs e) => GetCommand((TextBox)sender)?.Execute(null);

    private static void OnKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        GetCommand((TextBox)sender)?.Execute(null);
        ((TextBox)sender).SelectAll();
        e.Handled = true;
    }
}
