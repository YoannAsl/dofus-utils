using System.Windows;
using System.Windows.Controls;

namespace AtelierDofus.App.Views;

public partial class MountNameLink : UserControl
{
    public static readonly DependencyProperty IsQueuedProperty = DependencyProperty.Register(nameof(IsQueued), typeof(bool), typeof(MountNameLink));

    public MountNameLink() => InitializeComponent();

    public bool IsQueued
    {
        get => (bool)GetValue(IsQueuedProperty);
        set => SetValue(IsQueuedProperty, value);
    }
}
