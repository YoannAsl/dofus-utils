using System.Windows;
using System.Windows.Controls;
using AtelierDofus.Core.Text;

namespace AtelierDofus.App.Views;

public sealed class GainText : TextBlock
{
    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(nameof(Value), typeof(double?), typeof(GainText), new(null, (text, _) => ((GainText)text).Show()));

    public static readonly DependencyProperty IsAtLeastProperty = DependencyProperty.Register(nameof(IsAtLeast), typeof(bool), typeof(GainText), new(false, (text, _) => ((GainText)text).Show()));

    public static readonly DependencyProperty IsAtMostProperty = DependencyProperty.Register(nameof(IsAtMost), typeof(bool), typeof(GainText), new(false, (text, _) => ((GainText)text).Show()));

    public static readonly DependencyProperty IsSettledProperty = DependencyProperty.Register(nameof(IsSettled), typeof(bool), typeof(GainText), new(true, (text, _) => ((GainText)text).Show()));

    public GainText() => Show();

    public double? Value
    {
        get => (double?)GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    public bool IsAtLeast
    {
        get => (bool)GetValue(IsAtLeastProperty);
        set => SetValue(IsAtLeastProperty, value);
    }

    public bool IsAtMost
    {
        get => (bool)GetValue(IsAtMostProperty);
        set => SetValue(IsAtMostProperty, value);
    }

    public bool IsSettled
    {
        get => (bool)GetValue(IsSettledProperty);
        set => SetValue(IsSettledProperty, value);
    }

    private void Show()
    {
        Text = Value is not { } gain ? "–" : IsAtMost ? $"≤ {French.Gain(gain)}" : French.AtLeast(French.Gain(gain), IsAtLeast);
        if (!IsSettled) ClearValue(ForegroundProperty);
        else if (Value is > 0 && !IsAtMost) SetResourceReference(ForegroundProperty, "SystemFillColorSuccessBrush");
        else if (Value is < 0 && !IsAtLeast) SetResourceReference(ForegroundProperty, "SystemFillColorCriticalBrush");
        else ClearValue(ForegroundProperty);
    }
}
