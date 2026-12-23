using System.Windows;
using System.Windows.Controls;
using AtelierDofus.App.ViewModels;

namespace AtelierDofus.App.Views;

public partial class ShatterForm : UserControl
{
    private bool focusesNextRune;
    private ItemPicker? lastRune;

    public ShatterForm()
    {
        InitializeComponent();
        FormFocus.Follow<ShatterFormViewModel, FormField>(this, (form, request) => form.FocusRequested += request, (form, request) => form.FocusRequested -= request, Focus);
    }

    private void Focus(FormField field)
    {
        if (field == FormField.Item) ItemField.FocusSearch();
        else if (field == FormField.Quantity) QuantityField.Focus();
        else FocusLastRune();
    }

    private void FocusLastRune()
    {
        focusesNextRune = lastRune is not { IsLoaded: true } || lastRune.DataContext != ((ShatterFormViewModel)DataContext).Runes[^1].Picker;
        if (!focusesNextRune) lastRune!.FocusSearch();
    }

    private void OnRuneLoaded(object sender, RoutedEventArgs e)
    {
        lastRune = (ItemPicker)sender;
        if (!focusesNextRune) return;
        focusesNextRune = false;
        lastRune.FocusSearch();
    }
}
