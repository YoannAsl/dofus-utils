using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using AtelierDofus.App.ViewModels;
using AtelierDofus.Core.Text;

namespace AtelierDofus.App.Views;

public static class OnLeave
{
    public static readonly DependencyProperty CommandProperty = DependencyProperty.RegisterAttached("Command", typeof(ICommand), typeof(OnLeave), new(null, OnCommandChanged));

    public static readonly DependencyProperty SpacesAmountProperty = DependencyProperty.RegisterAttached("SpacesAmount", typeof(bool), typeof(OnLeave), new(false, OnSpacesAmountChanged));

    public static bool GetSpacesAmount(TextBox box) => (bool)box.GetValue(SpacesAmountProperty);

    public static void SetSpacesAmount(TextBox box, bool value) => box.SetValue(SpacesAmountProperty, value);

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

    private static void OnSpacesAmountChanged(DependencyObject target, DependencyPropertyChangedEventArgs change)
    {
        var box = (TextBox)target;
        box.LostKeyboardFocus -= SpaceAmount;
        if (change.NewValue is true) box.LostKeyboardFocus += SpaceAmount;
    }

    private static void SpaceAmount(object sender, KeyboardFocusChangedEventArgs e)
    {
        var box = (TextBox)sender;
        if (FormNumbers.Amount(box.Text) is { } amount && French.Number(amount) is var spaced && spaced != box.Text) box.SetCurrentValue(TextBox.TextProperty, spaced);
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
