using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using AtelierDofus.App.ViewModels;

namespace AtelierDofus.App.Views;

public partial class CraftListPage : UserControl
{
    public CraftListPage() => InitializeComponent();

    private void OnMissingPrice(object sender, RoutedEventArgs e)
    {
        var crafts = (CraftListViewModel)DataContext;
        crafts.ShowMissingPrices();
        Dispatcher.InvokeAsync(() => Table.GoToPrice(ShoppingTable, crafts.FirstUnpriced), DispatcherPriority.Background);
    }
}
