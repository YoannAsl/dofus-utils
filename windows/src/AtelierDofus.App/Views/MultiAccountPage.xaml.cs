using System.Windows;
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
            if (!IsVisible || DataContext is not MultiAccountViewModel page) return;
            page.Refresh();
            _ = page.Finder.LoadReadingsAsync();
        };
    }

    private void OnMoved(object sender, RoutedEventArgs e)
    {
        if (e.OriginalSource is not Button { DataContext: AccountRowViewModel row } pressed) return;
        var other = pressed.Name == "Up" ? "Down" : "Up";
        Dispatcher.InvokeAsync(() =>
        {
            if (Characters.ItemContainerGenerator.ContainerFromItem(row) is not ContentPresenter { ContentTemplate: { } template } place) return;
            var button = new[] { pressed.Name, other }.Select(name => template.FindName(name, place)).OfType<Button>().FirstOrDefault(button => button.IsEnabled);
            button?.Focus();
        }, DispatcherPriority.Loaded);
    }
}
