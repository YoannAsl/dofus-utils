using System.Windows;
using System.Windows.Controls;
using AtelierDofus.App.ViewModels;

namespace AtelierDofus.App.Views;

public partial class SmithmagicSearchPage : UserControl
{
    public SmithmagicSearchPage() => InitializeComponent();

    private void OnMissingPrice(object sender, RoutedEventArgs e) => Table.GoToPrice(OfferTable, ((SmithmagicSearchViewModel)DataContext).FirstUnpriced);
}
