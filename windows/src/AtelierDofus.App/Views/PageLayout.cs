using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace AtelierDofus.App.Views;

public sealed class PageScroller : ScrollViewer
{
    public PageScroller()
    {
        SetResourceReference(StyleProperty, typeof(ScrollViewer));
        Focusable = false;
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
    }

    protected override Size MeasureOverride(Size constraint)
    {
        if (Content is PagePanel page) page.ViewportHeight = constraint.Height;
        return base.MeasureOverride(constraint);
    }

    protected override void OnPreviewMouseWheel(MouseWheelEventArgs e)
    {
        base.OnPreviewMouseWheel(e);
        if (e.Handled || e.OriginalSource is not Visual source || !IsAncestorOf(source)) return;
        var goesDown = e.Delta < 0;
        var movesPage = goesDown ? VerticalOffset < ScrollableHeight : VerticalOffset > 0 && !HasInnerContentAbove(source);
        if (!movesPage) return;
        ScrollToVerticalOffset(VerticalOffset - e.Delta);
        e.Handled = true;
    }

    private bool HasInnerContentAbove(Visual source)
    {
        for (DependencyObject? visual = source; visual is not null && visual != this; visual = VisualTreeHelper.GetParent(visual))
        {
            if (visual is ScrollViewer { ScrollableHeight: > 0, VerticalOffset: > 0 }) return true;
        }
        return false;
    }
}

public sealed class PagePanel : DockPanel
{
    private const double LargestWidth = 1120;

    public static readonly DependencyProperty ViewportHeightProperty = DependencyProperty.Register(nameof(ViewportHeight), typeof(double), typeof(PagePanel), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

    public static readonly DependencyProperty LeastFillProperty = DependencyProperty.Register(nameof(LeastFill), typeof(double), typeof(PagePanel), new FrameworkPropertyMetadata(260.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

    public PagePanel()
    {
        Margin = new(12, 16, 16, 16);
        HorizontalAlignment = HorizontalAlignment.Left;
        VerticalAlignment = VerticalAlignment.Top;
    }

    public double ViewportHeight
    {
        get => (double)GetValue(ViewportHeightProperty);
        set => SetValue(ViewportHeightProperty, value);
    }

    public double LeastFill
    {
        get => (double)GetValue(LeastFillProperty);
        set => SetValue(LeastFillProperty, value);
    }

    protected override Size MeasureOverride(Size constraint)
    {
        var width = Math.Min(constraint.Width, LargestWidth);
        var children = InternalChildren.Cast<UIElement>().ToList();
        var needed = children.Count > 0 && children[^1].Visibility != Visibility.Collapsed ? LeastFill : 0;
        foreach (var child in children.SkipLast(1))
        {
            child.Measure(new(width, double.PositiveInfinity));
            needed += child.DesiredSize.Height;
        }
        var size = new Size(width, Math.Max(needed, double.IsFinite(ViewportHeight) ? ViewportHeight - Margin.Top - Margin.Bottom : 0));
        base.MeasureOverride(size);
        return size;
    }
}
