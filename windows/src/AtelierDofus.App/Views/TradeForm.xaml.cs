using System.Windows.Controls;
using AtelierDofus.App.ViewModels;

namespace AtelierDofus.App.Views;

public partial class TradeForm : UserControl
{
    public TradeForm()
    {
        InitializeComponent();
        FormFocus.Follow<TradeFormViewModel, FormField>(this, (form, request) => form.FocusRequested += request, (form, request) => form.FocusRequested -= request, Focus);
    }

    private void Focus(FormField field)
    {
        if (field == FormField.Item) ItemField.FocusSearch();
        else (field switch { FormField.Amount => AmountField, FormField.Fees => FeesField, _ => QuantityField }).Focus();
    }
}
