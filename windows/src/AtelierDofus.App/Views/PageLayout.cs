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
    internal const double UsualWidth = 1000;
    private const double WideWidth = 1400;
    private const double LargestWidth = 2000;

    public static readonly DependencyProperty IsWideProperty = DependencyProperty.RegisterAttached("IsWide", typeof(bool), typeof(PagePanel), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.Inherits | FrameworkPropertyMetadataOptions.AffectsMeasure));

    public static readonly DependencyProperty ViewportHeightProperty = DependencyProperty.Register(nameof(ViewportHeight), typeof(double), typeof(PagePanel), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

    public static readonly DependencyProperty LeastFillProperty = DependencyProperty.Register(nameof(LeastFill), typeof(double), typeof(PagePanel), new FrameworkPropertyMetadata(260.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

    public PagePanel()
    {
        Margin = new(12, 16, 16, 16);
        HorizontalAlignment = HorizontalAlignment.Left;
        VerticalAlignment = VerticalAlignment.Top;
    }

    public static bool GetIsWide(DependencyObject target) => (bool)target.GetValue(IsWideProperty);

    public static void SetIsWide(DependencyObject target, bool value) => target.SetValue(IsWideProperty, value);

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
        SetIsWide(this, width >= WideWidth);
        var children = InternalChildren.Cast<UIElement>().ToList();
        var needed = children.Count > 0 && children[^1].Visibility != Visibility.Collapsed ? LeastFill : 0;
        var room = width;
        foreach (var child in children.SkipLast(1))
        {
            child.Measure(new(room, double.PositiveInfinity));
            if (GetDock(child) is Dock.Left or Dock.Right) room = Math.Max(0, room - child.DesiredSize.Width);
            else needed += child.DesiredSize.Height;
        }
        var size = new Size(width, Math.Max(needed, double.IsFinite(ViewportHeight) ? ViewportHeight - Margin.Top - Margin.Bottom : 0));
        base.MeasureOverride(size);
        return size;
    }
}

public sealed class CardColumns : Panel
{
    private const double ColumnGap = 12;

    public double RowGap { get; set; }

    private IReadOnlyList<UIElement> Shown => [.. InternalChildren.Cast<UIElement>().Where(child => child.Visibility != Visibility.Collapsed)];

    protected override Size MeasureOverride(Size constraint)
    {
        var shown = Shown;
        foreach (var hidden in InternalChildren.Cast<UIElement>().Except(shown)) hidden.Measure(constraint);
        if (shown.Count == 0) return new();
        var isWide = PagePanel.GetIsWide(this);
        var width = isWide ? ColumnWidth(constraint.Width, shown.Count) : constraint.Width;
        foreach (var child in shown) child.Measure(new(width, double.PositiveInfinity));
        var widest = shown.Max(child => child.DesiredSize.Width);
        return isWide
            ? new(widest * shown.Count + ColumnGap * (shown.Count - 1), shown.Max(child => child.DesiredSize.Height))
            : new(widest, shown.Sum(child => child.DesiredSize.Height) + RowGap * (shown.Count - 1));
    }

    protected override Size ArrangeOverride(Size size)
    {
        var shown = Shown;
        var isWide = PagePanel.GetIsWide(this);
        var width = isWide ? ColumnWidth(size.Width, shown.Count) : size.Width;
        var tallest = shown.Select(child => child.DesiredSize.Height).DefaultIfEmpty().Max();
        var place = new Point();
        foreach (var child in shown)
        {
            var height = isWide ? tallest : child.DesiredSize.Height;
            child.Arrange(new(place, new Size(width, height)));
            if (isWide) place.X += width + ColumnGap;
            else place.Y += height + RowGap;
        }
        return size;
    }

    private static double ColumnWidth(double width, int count) => Math.Max(0, (width - ColumnGap * (count - 1)) / Math.Max(1, count));
}

public sealed class SpreadPanel : WrapPanel
{
    public double LeastItemWidth { get; set; }

    protected override Size MeasureOverride(Size constraint)
    {
        ItemWidth = double.IsFinite(constraint.Width) && constraint.Width >= PagePanel.UsualWidth ? constraint.Width / InternalChildren.Count : LeastItemWidth;
        return base.MeasureOverride(constraint);
    }
}
