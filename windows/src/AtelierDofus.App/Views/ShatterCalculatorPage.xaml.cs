using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using AtelierDofus.App.ViewModels;

namespace AtelierDofus.App.Views;

public partial class ShatterCalculatorPage : UserControl
{
    public ShatterCalculatorPage()
    {
        InitializeComponent();
        Loaded += (_, _) =>
        {
            Calculator.SearchRequested += Search.FocusSearch;
            Calculator.MissingPriceRequested += GoToAwaitedPrice;
            GoToAwaitedPrice();
        };
        Unloaded += (_, _) =>
        {
            Calculator.SearchRequested -= Search.FocusSearch;
            Calculator.MissingPriceRequested -= GoToAwaitedPrice;
        };
        DataContextChanged += (_, _) => calculator = DataContext as ShatterCalculatorViewModel ?? calculator;
    }

    private ShatterCalculatorViewModel? calculator;

    private ShatterCalculatorViewModel Calculator => calculator!;

    private void OnExoAdded(object sender, RoutedEventArgs e) => Dispatcher.InvokeAsync(() => LineTable.ScrollIntoView(Calculator.Lines[^1]), DispatcherPriority.Background);

    private void GoToAwaitedPrice() => Dispatcher.InvokeAsync(() => GoToPrice(Calculator.TakeMissingPrice()), DispatcherPriority.Background);

    private void OnMissingPrice(object sender, RoutedEventArgs e) => GoToPrice(Calculator.FirstUnpriced);

    private void GoToPrice(ShatterLineViewModel? line)
    {
        if (line is null) return;
        LineTable.ScrollIntoView(line);
        LineTable.UpdateLayout();
        if (LineTable.ItemContainerGenerator.ContainerFromItem(line) is not DataGridRow row || VisualSearch.FirstIn<PriceBox>(row) is not { } box) return;
        box.BringIntoView();
        box.Focus();
    }

    private void OnReadImage(object sender, RoutedEventArgs e) => this.ReadPickedImage();
}
