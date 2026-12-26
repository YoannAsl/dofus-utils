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
        switch (field)
        {
            case FormField.Item: ItemField.FocusSearch(); break;
            case FormField.Quantity: QuantityField.Focus(); break;
            case FormField.UnitCost: UnitCostField.Focus(); break;
            case FormField.Coefficient: CoefficientField.Focus(); break;
            case FormField.WrongRune: FocusWrongRune(); break;
            default: FocusLastRune(); break;
        }
    }

    private void FocusWrongRune()
    {
        if (((ShatterFormViewModel)DataContext).WrongRune is not { } row || RuneList.ItemContainerGenerator.ContainerFromItem(row) is not ContentPresenter { ContentTemplate: { } template } place) return;
        if (row.HasWrongQuantity) ((TextBox)template.FindName("RuneQuantity", place)).Focus();
        else ((ItemPicker)template.FindName("RuneName", place)).FocusSearch();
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
