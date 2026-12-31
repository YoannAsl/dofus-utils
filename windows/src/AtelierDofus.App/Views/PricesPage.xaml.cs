using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using AtelierDofus.App.ViewModels;
using Microsoft.Win32;

namespace AtelierDofus.App.Views;

public partial class PricesPage : UserControl
{
    private const string BackupFilter = "Sauvegarde JSON|*.json";

    public PricesPage() => InitializeComponent();

    private PricesViewModel Prices => (PricesViewModel)DataContext;

    private void OnManage(object sender, RoutedEventArgs e)
    {
        ManageButton.ContextMenu!.PlacementTarget = ManageButton;
        ManageButton.ContextMenu.Placement = PlacementMode.Bottom;
        ManageButton.ContextMenu.IsOpen = true;
    }

    private void OnDetailChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        var panel = (FrameworkElement)sender;
        if (e.NewValue is not ItemDetailViewModel) return;
        FormFocus.WhenReady(panel, () =>
        {
            DetailScroller.ScrollToTop();
            FormFocus.ShowTopOf(panel);
            if (BackButton.IsVisible) BackButton.Focus();
        });
    }

    private void OnReadImage(object sender, RoutedEventArgs e) => this.ReadPickedImage();

    private void OnImport(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Filter = BackupFilter };
        if (dialog.ShowDialog(Window.GetWindow(this)) == true) Prices.Import(dialog.FileName);
    }

    private void OnExport(object sender, RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog { Filter = BackupFilter, FileName = "atelier-dofus.json" };
        if (dialog.ShowDialog(Window.GetWindow(this)) == true) Prices.Export(dialog.FileName);
    }

    private void OnClear(object sender, RoutedEventArgs e)
    {
        var answer = MessageBox.Show(Window.GetWindow(this)!, "Le suivi des brisages et des ventes est conservé. Une sauvegarde est faite avant.", "Effacer tous les prix saisis ?", MessageBoxButton.OKCancel, MessageBoxImage.Warning, MessageBoxResult.Cancel);
        if (answer == MessageBoxResult.OK) Prices.ClearPrices();
    }
}
