using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Media;
using AtelierDofus.App.ViewModels;

namespace AtelierDofus.App.Views;

public static class Table
{
    private const double ComfortableShare = 2;
    private const string SelectedBackgroundInTheme = "DataGridRowSelectedBackgroundThemeBrush";
    private static readonly SolidColorBrush SelectedBackground = Frozen(Color.FromArgb(0x48, 0x3D, 0x9B, 0xE0));

    public static readonly DependencyProperty RowsProperty = DependencyProperty.RegisterAttached("Rows", typeof(ISortableRows), typeof(Table), new(null, OnRowsChanged));

    public static readonly DependencyProperty HoldsNumbersProperty = DependencyProperty.RegisterAttached("HoldsNumbers", typeof(bool), typeof(Table));

    public static readonly DependencyProperty HighlightProperty = DependencyProperty.RegisterAttached("Highlight", typeof(string), typeof(Table), new(null, (target, _) => ExtendOnceLoaded((DataGrid)target)));

    public static readonly DependencyProperty DetailsProperty = DependencyProperty.RegisterAttached("Details", typeof(string), typeof(Table), new(null, (target, _) => ExtendOnceLoaded((DataGrid)target)));

    public static readonly DependencyProperty AlignsNumbersProperty = DependencyProperty.RegisterAttached("AlignsNumbers", typeof(bool), typeof(Table), new(false, (target, _) => ExtendOnceLoaded((DataGrid)target)));

    public static readonly DependencyProperty HiddenBelowProperty = DependencyProperty.RegisterAttached("HiddenBelow", typeof(double), typeof(Table), new(0.0));

    public static double GetHiddenBelow(DataGridColumn column) => (double)column.GetValue(HiddenBelowProperty);

    public static void SetHiddenBelow(DataGridColumn column, double width) => column.SetValue(HiddenBelowProperty, width);

    public static bool GetAlignsNumbers(DataGrid grid) => (bool)grid.GetValue(AlignsNumbersProperty);

    public static void SetAlignsNumbers(DataGrid grid, bool value) => grid.SetValue(AlignsNumbersProperty, value);

    public static bool GetHoldsNumbers(DataGridColumn column) => (bool)column.GetValue(HoldsNumbersProperty);

    public static void SetHoldsNumbers(DataGridColumn column, bool value) => column.SetValue(HoldsNumbersProperty, value);

    public static string? GetDetails(DataGrid grid) => (string?)grid.GetValue(DetailsProperty);

    public static void SetDetails(DataGrid grid, string? path) => grid.SetValue(DetailsProperty, path);

    public static string? GetHighlight(DataGrid grid) => (string?)grid.GetValue(HighlightProperty);

    public static void SetHighlight(DataGrid grid, string? path) => grid.SetValue(HighlightProperty, path);

    public static ISortableRows? GetRows(DataGrid grid) => (ISortableRows?)grid.GetValue(RowsProperty);

    public static void SetRows(DataGrid grid, ISortableRows? rows) => grid.SetValue(RowsProperty, rows);

    internal static void GoToPrice(DataGrid grid, object? item)
    {
        if (item is null) return;
        grid.ScrollIntoView(item);
        grid.UpdateLayout();
        if (grid.ItemContainerGenerator.ContainerFromItem(item) is not DataGridRow row || VisualSearch.FirstIn<PriceBox>(row) is not { } box) return;
        box.BringIntoView();
        box.Focus();
    }

    private static void OnRowsChanged(DependencyObject target, DependencyPropertyChangedEventArgs change)
    {
        var grid = (DataGrid)target;
        grid.Sorting -= OnSorting;
        if (change.NewValue is not ISortableRows rows) return;
        grid.Sorting += OnSorting;
        ExtendOnceLoaded(grid);
        grid.SetBinding(ItemsControl.ItemsSourceProperty, new Binding("Shown") { Source = rows, NotifyOnTargetUpdated = true });
        Binding.RemoveTargetUpdatedHandler(grid, OnItemsReplaced);
        Binding.AddTargetUpdatedHandler(grid, OnItemsReplaced);
        ShowDirection(grid, rows);
    }

    private static void ExtendOnceLoaded(DataGrid grid)
    {
        if (grid.IsLoaded) return;
        grid.Loaded -= OnLoaded;
        grid.Loaded += OnLoaded;
    }

    private static void OnLoaded(object sender, RoutedEventArgs e)
    {
        var grid = (DataGrid)sender;
        grid.Loaded -= OnLoaded;
        ExtendThemeStyles(grid);
        var usualWidths = grid.Columns.Where(column => column.Width.IsAbsolute && column.Header is string { Length: > 0 }).ToDictionary(column => column, column => column.Width.Value);
        var givenWidths = new Dictionary<DataGridColumn, double>(usualWidths);
        FitColumns(grid, usualWidths, givenWidths);
        grid.SizeChanged += (_, _) => FitColumns(grid, usualWidths, givenWidths);
        KeepDraggedWidths(grid, usualWidths.Keys);
    }

    private static void KeepDraggedWidths(DataGrid grid, IReadOnlyCollection<DataGridColumn> columns)
    {
        var before = new Dictionary<DataGridColumn, double>();
        grid.AddHandler(Thumb.DragStartedEvent, new DragStartedEventHandler((_, _) =>
        {
            before.Clear();
            foreach (var column in columns.Where(column => column.Width.IsAbsolute)) before[column] = column.Width.DisplayValue;
        }), handledEventsToo: true);
        grid.AddHandler(Thumb.DragCompletedEvent, new DragCompletedEventHandler((_, _) =>
        {
            var dragged = before.Where(column => column.Key.Width.IsAbsolute && Math.Abs(column.Key.Width.DisplayValue - column.Value) > 0.5).Select(column => (column.Key, column.Key.Width.DisplayValue)).ToList();
            foreach (var (column, width) in dragged) column.Width = width;
        }), handledEventsToo: true);
    }

    private static void FitColumns(DataGrid grid, Dictionary<DataGridColumn, double> usualWidths, Dictionary<DataGridColumn, double> givenWidths)
    {
        if (grid.ActualWidth <= 0) return;
        var hasHidden = HideColumns(grid);
        var hasSpread = SpreadExtraWidth(grid, usualWidths, givenWidths);
        if (hasHidden || hasSpread) grid.Dispatcher.InvokeAsync(() => ShareWidthAgain(grid), System.Windows.Threading.DispatcherPriority.Loaded);
    }

    private static bool SpreadExtraWidth(DataGrid grid, Dictionary<DataGridColumn, double> usualWidths, Dictionary<DataGridColumn, double> givenWidths)
    {
        var shown = grid.Columns.Where(column => column.Visibility == Visibility.Visible).ToList();
        bool CanShare(DataGridColumn column) => column.Width.IsStar || usualWidths.ContainsKey(column);
        double WantedWidth(DataGridColumn column) => column.Width.IsStar ? column.MinWidth * ComfortableShare : usualWidths.GetValueOrDefault(column, column.ActualWidth);
        var wanted = shown.Sum(WantedWidth);
        var share = Math.Floor(Math.Clamp(grid.ActualWidth - wanted, 0, Math.Max(0, grid.ActualWidth - PagePanel.UsualWidth)) / Math.Max(1, shown.Count(CanShare)));
        var changed = false;
        foreach (var (column, usual) in usualWidths)
        {
            var wasResizedByUser = !column.Width.IsAbsolute || Math.Abs(column.Width.Value - givenWidths[column]) > 0.5;
            if (wasResizedByUser || givenWidths[column] == usual + share) continue;
            column.Width = givenWidths[column] = usual + share;
            changed = true;
        }
        return changed;
    }

    private static bool HideColumns(DataGrid grid)
    {
        var changed = grid.Columns.Where(column => GetHiddenBelow(column) > 0 && column.Visibility == Visibility.Visible == grid.ActualWidth < GetHiddenBelow(column)).ToList();
        foreach (var column in changed) column.Visibility = column.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
        return changed.Count > 0;
    }

    private static SolidColorBrush Frozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    private static void KeepSelectedRowReadable(DataGrid grid)
    {
        grid.Resources[SelectedBackgroundInTheme] = SelectedBackground;
        var selected = new Trigger { Property = DataGridCell.IsSelectedProperty, Value = true };
        selected.Setters.Add(new Setter(Control.ForegroundProperty, new DynamicResourceExtension("TextFillColorPrimaryBrush")));
        var cell = new Style(typeof(DataGridCell), grid.CellStyle);
        cell.Triggers.Add(selected);
        grid.CellStyle = cell;
    }

    private static void ExtendThemeStyles(DataGrid grid)
    {
        KeepSelectedRowReadable(grid);
        if (grid.Columns.Where(GetHoldsNumbers).ToList() is { Count: > 0 } numbers)
        {
            var header = new Style(typeof(DataGridColumnHeader), grid.ColumnHeaderStyle);
            header.Setters.Add(new Setter(Control.HorizontalContentAlignmentProperty, HorizontalAlignment.Right));
            header.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(4, 0, 0, 0)));
            foreach (var column in numbers) column.HeaderStyle = header;
        }
        if (GetDetails(grid) is { } isOpen)
        {
            var details = new Style(typeof(DataGridRow), grid.RowStyle);
            details.Setters.Add(new Setter(DataGridRow.DetailsVisibilityProperty, new Binding(isOpen) { Converter = new BooleanToVisibilityConverter() }));
            grid.RowStyle = details;
        }
        if (GetHighlight(grid) is not { } path) return;
        var highlight = new DataTrigger { Binding = new Binding(path), Value = true };
        highlight.Setters.Add(new Setter(Control.BorderBrushProperty, new DynamicResourceExtension("AccentFillColorDefaultBrush")));
        highlight.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(0, 1, 0, 1)));
        var row = new Style(typeof(DataGridRow), grid.RowStyle);
        row.Triggers.Add(highlight);
        grid.RowStyle = row;
    }

    private static void ShareWidthAgain(DataGrid grid)
    {
        foreach (var column in grid.Columns.Where(column => column.Width.IsStar))
        {
            var width = column.Width;
            column.Width = column.MinWidth;
            column.Width = width;
        }
    }

    private static void OnSorting(object sender, DataGridSortingEventArgs e)
    {
        e.Handled = true;
        var grid = (DataGrid)sender;
        if (GetRows(grid) is not { } rows) return;
        rows.SortBy(e.Column.SortMemberPath);
        ShowDirection(grid, rows);
    }

    private static void OnItemsReplaced(object? sender, DataTransferEventArgs e)
    {
        if (e.Property != ItemsControl.ItemsSourceProperty || sender is not DataGrid grid) return;
        if (GetRows(grid) is { } rows) ShowDirection(grid, rows);
        if (VisualSearch.FirstIn<ScrollViewer>(grid) is not { } scroller) return;
        var offset = scroller.VerticalOffset;
        grid.Dispatcher.InvokeAsync(() => scroller.ScrollToVerticalOffset(offset), System.Windows.Threading.DispatcherPriority.Loaded);
    }

    private static void ShowDirection(DataGrid grid, ISortableRows rows)
    {
        foreach (var column in grid.Columns)
        {
            column.SortDirection = column.SortMemberPath == rows.SortedBy ? rows.IsDescending ? ListSortDirection.Descending : ListSortDirection.Ascending : null;
        }
    }
}
