using System.Windows.Controls;
using System.Windows.Threading;
using AtelierDofus.App.ViewModels;

namespace AtelierDofus.App.Views;

public partial class MultiAccountPage : UserControl
{
    private readonly DispatcherTimer refresh = new() { Interval = TimeSpan.FromSeconds(1) };

    public MultiAccountPage()
    {
        InitializeComponent();
        refresh.Tick += (_, _) => (DataContext as MultiAccountViewModel)?.Refresh();
        IsVisibleChanged += (_, _) =>
        {
            refresh.IsEnabled = IsVisible;
            if (IsVisible) (DataContext as MultiAccountViewModel)?.Refresh();
        };
    }
}
