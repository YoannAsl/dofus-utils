using System.Windows;
using System.Windows.Controls;
using AtelierDofus.Core.Text;

namespace AtelierDofus.App.Views;

public sealed class GainText : TextBlock
{
    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(nameof(Value), typeof(double?), typeof(GainText), new(null, (text, _) => ((GainText)text).Show()));

    public GainText() => Show();

    public double? Value
    {
        get => (double?)GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    private void Show()
    {
        Text = Value is { } gain ? French.Gain(gain) : "–";
        if (Value is > 0) SetResourceReference(ForegroundProperty, "SystemFillColorSuccessBrush");
        else if (Value is < 0) SetResourceReference(ForegroundProperty, "SystemFillColorCriticalBrush");
        else ClearValue(ForegroundProperty);
    }
}
