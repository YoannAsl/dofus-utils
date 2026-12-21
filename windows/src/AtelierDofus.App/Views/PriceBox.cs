using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using AtelierDofus.Core.Prices;
using AtelierDofus.Core.Text;

namespace AtelierDofus.App.Views;

public sealed class PriceBox : TextBox
{
    public static readonly DependencyProperty PriceProperty = DependencyProperty.Register(
        nameof(Price), typeof(long?), typeof(PriceBox),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, (box, _) => ((PriceBox)box).OnSavedPriceChanged()));

    private static readonly DependencyPropertyKey IsInvalidKey = DependencyProperty.RegisterReadOnly(nameof(IsInvalid), typeof(bool), typeof(PriceBox), new(false));
    public static readonly DependencyProperty IsInvalidProperty = IsInvalidKey.DependencyProperty;

    private bool isShowingSavedPrice;
    private bool isEdited;

    public PriceBox()
    {
        SetResourceReference(StyleProperty, typeof(TextBox));
        MinWidth = 110;
        TextAlignment = TextAlignment.Right;
    }

    public long? Price
    {
        get => (long?)GetValue(PriceProperty);
        set => SetValue(PriceProperty, value);
    }

    public bool IsInvalid => (bool)GetValue(IsInvalidProperty);

    protected override void OnTextChanged(TextChangedEventArgs e)
    {
        base.OnTextChanged(e);
        if (isShowingSavedPrice) return;
        isEdited = true;
        MarkInvalid(false);
    }

    protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        base.OnGotKeyboardFocus(e);
        SelectAll();
    }

    protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        base.OnLostKeyboardFocus(e);
        Commit();
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            Commit();
            SelectAll();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape && isEdited)
        {
            ShowSavedPrice();
            e.Handled = true;
        }
        base.OnPreviewKeyDown(e);
    }

    private void Commit()
    {
        if (!isEdited) return;
        var typed = PriceRules.Parse(Text);
        if (typed is null && !string.IsNullOrWhiteSpace(Text))
        {
            MarkInvalid(true);
            return;
        }
        isEdited = false;
        SetCurrentValue(PriceProperty, typed);
        BindingOperations.GetBindingExpression(this, PriceProperty)?.UpdateSource();
        ShowSavedPrice();
    }

    private void OnSavedPriceChanged()
    {
        var isTyping = isEdited && IsKeyboardFocusWithin;
        if (!isTyping) ShowSavedPrice();
    }

    private void ShowSavedPrice()
    {
        isShowingSavedPrice = true;
        Text = Price is { } price ? French.Number(price) : "";
        isShowingSavedPrice = false;
        isEdited = false;
        MarkInvalid(false);
    }

    private void MarkInvalid(bool isInvalid)
    {
        SetValue(IsInvalidKey, isInvalid);
        if (isInvalid)
        {
            SetResourceReference(BorderBrushProperty, "SystemFillColorCriticalBrush");
            ToolTip = "Saisis un prix positif ou vide le champ.";
        }
        else
        {
            ClearValue(BorderBrushProperty);
            ClearValue(ToolTipProperty);
        }
    }
}
