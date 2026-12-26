using System.Windows;
using System.Windows.Controls;
using AtelierDofus.App.ViewModels;

namespace AtelierDofus.App.Views;

public partial class StablePanel : UserControl
{
    public StablePanel() => InitializeComponent();

    private void OnPickImages(object sender, RoutedEventArgs e) => this.ReadPickedImages();

    private void OnCorrectNames(object sender, RoutedEventArgs e)
    {
        NamesFold.IsExpanded = true;
        FormFocus.WhenReady(this, () =>
        {
            FocusNames();
            SelectFirstRefusedName();
        });
    }

    private void OnNamesUnfolded(object sender, RoutedEventArgs e) => FormFocus.WhenReady(this, FocusNames);

    private void FocusNames()
    {
        Names.Focus();
        NamesFold.BringIntoView();
    }

    private void SelectFirstRefusedName()
    {
        if (((StableViewModel)DataContext).Reading.Refused is not [var refused, ..]) return;
        var start = Names.Text.IndexOf(refused, StringComparison.OrdinalIgnoreCase);
        if (start < 0) return;
        Names.Select(start, refused.Length);
        Names.ScrollToLine(Names.GetLineIndexFromCharacterIndex(start));
    }
}
