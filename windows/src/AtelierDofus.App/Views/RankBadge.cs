using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace AtelierDofus.App.Views;

public sealed class RankBadge : Border
{
    public static readonly DependencyProperty RankProperty = DependencyProperty.Register(nameof(Rank), typeof(int?), typeof(RankBadge), new(null, (badge, _) => ((RankBadge)badge).Show()));

    private readonly TextBlock number = new() { FontSize = 11, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };

    public RankBadge()
    {
        (Width, Height, CornerRadius, Child) = (20, 20, new(10), number);
        Margin = new(0, 0, 6, 0);
        SetResourceReference(BackgroundProperty, "SystemFillColorSuccessBrush");
        number.SetResourceReference(TextBlock.ForegroundProperty, "TextOnAccentFillColorPrimaryBrush");
        Show();
    }

    public int? Rank
    {
        get => (int?)GetValue(RankProperty);
        set => SetValue(RankProperty, value);
    }

    private void Show()
    {
        Visibility = Rank is null ? Visibility.Collapsed : Visibility.Visible;
        Opacity = Rank switch { 1 => 1, 2 => 0.75, _ => 0.55 };
        number.Text = $"{Rank}";
        AutomationProperties.SetName(this, $"Rang {Rank}");
    }
}
