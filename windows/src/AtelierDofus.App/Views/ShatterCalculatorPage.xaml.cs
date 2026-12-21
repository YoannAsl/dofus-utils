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
        Loaded += (_, _) => Calculator.SearchRequested += Search.FocusSearch;
        Unloaded += (_, _) => Calculator.SearchRequested -= Search.FocusSearch;
        DataContextChanged += (_, _) => calculator = DataContext as ShatterCalculatorViewModel ?? calculator;
    }

    private ShatterCalculatorViewModel? calculator;

    private ShatterCalculatorViewModel Calculator => calculator!;

    private void OnExoAdded(object sender, RoutedEventArgs e) => Dispatcher.InvokeAsync(() => LineTable.ScrollIntoView(Calculator.Lines[^1]), DispatcherPriority.Background);

    private void OnReadImage(object sender, RoutedEventArgs e) => this.ReadPickedImage();
}
