using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using AtelierDofus.App.ViewModels;

namespace AtelierDofus.App.Views;

public partial class ItemPicker : UserControl
{
    public static readonly DependencyProperty PlaceholderProperty = DependencyProperty.Register(nameof(Placeholder), typeof(string), typeof(ItemPicker));

    public ItemPicker() => InitializeComponent();

    public string? Placeholder
    {
        get => (string?)GetValue(PlaceholderProperty);
        set => SetValue(PlaceholderProperty, value);
    }

    public void FocusSearch() => SearchBox.Focus();

    private void OnKeyDown(object sender, KeyEventArgs e)
    {
        if (DataContext is not ItemPickerViewModel { IsOpen: true } picker) return;
        switch (e.Key)
        {
            case Key.Enter: picker.PickHighlightedOrFirstCommand.Execute(null); break;
            case Key.Escape: picker.CloseCommand.Execute(null); break;
            case Key.Down: MoveHighlight(picker, 1); break;
            case Key.Up: MoveHighlight(picker, -1); break;
            default: return;
        }
        e.Handled = true;
    }

    private void MoveHighlight(ItemPickerViewModel picker, int step)
    {
        picker.MoveHighlight(step);
        if (picker.Highlighted is not { } item) return;
        Rows.UpdateLayout();
        (Rows.ItemContainerGenerator.ContainerFromIndex(picker.HighlightedIndex) as FrameworkElement)?.BringIntoView();
        UIElementAutomationPeer.CreatePeerForElement(SearchBox).RaiseNotificationEvent(AutomationNotificationKind.Other, AutomationNotificationProcessing.MostRecent, item.Name, nameof(ItemPicker));
    }

    private void OnFocusLost(object sender, KeyboardFocusChangedEventArgs e) => (DataContext as ItemPickerViewModel)?.Leave();

    private void OnFocused(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (DataContext is not ItemPickerViewModel picker) return;
        picker.Browse();
        if (picker.IsOpen) SearchBox.SelectAll();
    }
}
