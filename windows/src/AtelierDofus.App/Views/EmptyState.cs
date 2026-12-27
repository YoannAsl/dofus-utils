using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace AtelierDofus.App.Views;

public sealed class EmptyState : Control
{
    public static readonly DependencyProperty MessageProperty = DependencyProperty.Register(nameof(Message), typeof(string), typeof(EmptyState));

    public static readonly DependencyProperty ActionProperty = DependencyProperty.Register(nameof(Action), typeof(string), typeof(EmptyState));

    public static readonly DependencyProperty CommandProperty = DependencyProperty.Register(nameof(Command), typeof(ICommand), typeof(EmptyState));

    public string? Message
    {
        get => (string?)GetValue(MessageProperty);
        set => SetValue(MessageProperty, value);
    }

    public string? Action
    {
        get => (string?)GetValue(ActionProperty);
        set => SetValue(ActionProperty, value);
    }

    public ICommand? Command
    {
        get => (ICommand?)GetValue(CommandProperty);
        set => SetValue(CommandProperty, value);
    }
}
