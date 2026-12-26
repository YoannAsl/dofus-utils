using System.Windows;
using System.Windows.Controls;

namespace AtelierDofus.App.Views;

public partial class MountNameLink : UserControl
{
    public static readonly DependencyProperty IsQueuedProperty = DependencyProperty.Register(nameof(IsQueued), typeof(bool), typeof(MountNameLink));

    public static readonly DependencyProperty IsQuietProperty = DependencyProperty.Register(nameof(IsQuiet), typeof(bool), typeof(MountNameLink));

    public MountNameLink() => InitializeComponent();

    public bool IsQueued
    {
        get => (bool)GetValue(IsQueuedProperty);
        set => SetValue(IsQueuedProperty, value);
    }

    public bool IsQuiet
    {
        get => (bool)GetValue(IsQuietProperty);
        set => SetValue(IsQuietProperty, value);
    }
}
