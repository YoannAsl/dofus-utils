using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using AtelierDofus.App.ViewModels;

namespace AtelierDofus.App.Views;

public partial class TreasureHuntPage : UserControl
{
    private TreasureHuntViewModel? followed;
    private int lineCorrected;

    public TreasureHuntPage()
    {
        InitializeComponent();
        Loaded += (_, _) => Follow(DataContext as TreasureHuntViewModel);
        Unloaded += (_, _) => Follow(null);
        DataContextChanged += (_, _) => Follow(IsLoaded ? DataContext as TreasureHuntViewModel : null);
    }

    private void Follow(TreasureHuntViewModel? hunt)
    {
        followed?.PropertyChanged -= OnChanged;
        followed = hunt;
        followed?.PropertyChanged += OnChanged;
    }

    private void OnChanged(object? sender, PropertyChangedEventArgs change)
    {
        if (change.PropertyName != nameof(TreasureHuntViewModel.IsCorrecting) || followed is not { IsCorrecting: false } || !IsKeyboardFocusWithin) return;
        Dispatcher.InvokeAsync(LeaveCorrectionAsync, DispatcherPriority.Input);
    }

    private void OnCorrect(object sender, RoutedEventArgs e)
    {
        lineCorrected = ((HuntLineViewModel)((FrameworkElement)sender).DataContext).Index;
        Dispatcher.InvokeAsync(FocusField, DispatcherPriority.Input);
    }

    private void FocusField()
    {
        CorrectionField.Focus();
        CorrectionField.SelectAll();
    }

    private async Task LeaveCorrectionAsync()
    {
        if (followed is not { } hunt) return;
        await Task.WhenAny(hunt.Work, Task.Delay(500));
        await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Loaded);
        if (hunt.IsCorrecting || !IsVisible) return;
        if (lineCorrected < Clues.Items.Count && ButtonIn(Clues.ItemContainerGenerator.ContainerFromIndex(lineCorrected)) is { IsVisible: true } button) button.Focus();
        else if (CopyButton.IsVisible) CopyButton.Focus();
    }

    private static Button? ButtonIn(DependencyObject? parent)
    {
        for (var at = 0; parent is not null && at < VisualTreeHelper.GetChildrenCount(parent); at++)
        {
            var child = VisualTreeHelper.GetChild(parent, at);
            if ((child as Button ?? ButtonIn(child)) is { } button) return button;
        }
        return null;
    }
}
