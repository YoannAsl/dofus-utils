using System.Windows;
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
        if (DataContext is not ItemPickerViewModel { IsOpen: true } picker || e.Key is not (Key.Enter or Key.Escape)) return;
        if (e.Key == Key.Enter) picker.PickFirstCommand.Execute(null);
        else picker.CloseCommand.Execute(null);
        e.Handled = true;
    }

    private void OnFocusLost(object sender, KeyboardFocusChangedEventArgs e) => (DataContext as ItemPickerViewModel)?.Leave();

    private void OnFocused(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (DataContext is not ItemPickerViewModel picker) return;
        picker.Browse();
        if (picker.IsOpen) SearchBox.SelectAll();
    }
}
