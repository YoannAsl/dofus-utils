using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using AtelierDofus.App.ViewModels;

namespace AtelierDofus.App.Views;

public partial class TrackingPage : UserControl
{
    public TrackingPage() => InitializeComponent();

    private void OnWaitingSaleHandled(object sender, RoutedEventArgs e) => FocusNextIn(WaitingSales);

    private void OnUnsoldHandled(object sender, RoutedEventArgs e) => FocusNextIn(Unsold);

    private void FocusNextIn(ItemsControl list) => FormFocus.WhenReady(this, () =>
    {
        if (!list.MoveFocus(new(FocusNavigationDirection.First)) || !list.IsKeyboardFocusWithin) FocusTab();
    });

    private void OnFormClosed(object sender, RoutedEventArgs e) => FormFocus.WhenReady(this, FocusTab);

    private void FocusTab() => (ShowsLedgers.IsChecked == true ? ShowsLedgers : ShowsHistory).Focus();

    private void OnDelete(object sender, RoutedEventArgs e)
    {
        if (((Button)sender).CommandParameter is not HistoryRow row) return;
        var title = row.Kind switch
        {
            EntryKind.Craft => "Supprimer ce craft ?",
            EntryKind.Smithmagic => "Supprimer cette forgemagie ?",
            EntryKind.Shatter => "Supprimer ce brisage ?",
            _ => "Supprimer cette vente ?",
        };
        var answer = MessageBox.Show(Window.GetWindow(this)!, $"{row.Name}, le {row.DateText}.", title, MessageBoxButton.OKCancel, MessageBoxImage.Warning, MessageBoxResult.Cancel);
        if (answer == MessageBoxResult.OK) ((TrackingViewModel)DataContext).Delete(row);
    }
}
