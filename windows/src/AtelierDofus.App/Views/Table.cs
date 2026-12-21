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
    public static readonly DependencyProperty RowsProperty = DependencyProperty.RegisterAttached("Rows", typeof(ISortableRows), typeof(Table), new(null, OnRowsChanged));

    public static readonly DependencyProperty HoldsNumbersProperty = DependencyProperty.RegisterAttached("HoldsNumbers", typeof(bool), typeof(Table));

    public static readonly DependencyProperty HighlightProperty = DependencyProperty.RegisterAttached("Highlight", typeof(string), typeof(Table), new(null, (target, _) => ExtendOnceLoaded((DataGrid)target)));

    public static readonly DependencyProperty AlignsNumbersProperty = DependencyProperty.RegisterAttached("AlignsNumbers", typeof(bool), typeof(Table), new(false, (target, _) => ExtendOnceLoaded((DataGrid)target)));

    public static bool GetAlignsNumbers(DataGrid grid) => (bool)grid.GetValue(AlignsNumbersProperty);

    public static void SetAlignsNumbers(DataGrid grid, bool value) => grid.SetValue(AlignsNumbersProperty, value);

    public static bool GetHoldsNumbers(DataGridColumn column) => (bool)column.GetValue(HoldsNumbersProperty);

    public static void SetHoldsNumbers(DataGridColumn column, bool value) => column.SetValue(HoldsNumbersProperty, value);

    public static string? GetHighlight(DataGrid grid) => (string?)grid.GetValue(HighlightProperty);

    public static void SetHighlight(DataGrid grid, string? path) => grid.SetValue(HighlightProperty, path);

    public static ISortableRows? GetRows(DataGrid grid) => (ISortableRows?)grid.GetValue(RowsProperty);

    public static void SetRows(DataGrid grid, ISortableRows? rows) => grid.SetValue(RowsProperty, rows);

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
    }

    private static void ExtendThemeStyles(DataGrid grid)
    {
        if (grid.Columns.Where(GetHoldsNumbers).ToList() is { Count: > 0 } numbers)
        {
            var header = new Style(typeof(DataGridColumnHeader), grid.ColumnHeaderStyle);
            header.Setters.Add(new Setter(Control.HorizontalContentAlignmentProperty, HorizontalAlignment.Right));
            header.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(4, 0, 0, 0)));
            foreach (var column in numbers) column.HeaderStyle = header;
        }
        if (GetHighlight(grid) is not { } path) return;
        var highlight = new DataTrigger { Binding = new Binding(path), Value = true };
        highlight.Setters.Add(new Setter(Control.BorderBrushProperty, new DynamicResourceExtension("AccentFillColorDefaultBrush")));
        highlight.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(0, 1, 0, 1)));
        var row = new Style(typeof(DataGridRow), grid.RowStyle);
        row.Triggers.Add(highlight);
        grid.RowStyle = row;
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
        if (FindScroller(grid) is not { } scroller) return;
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

    private static ScrollViewer? FindScroller(DependencyObject parent)
    {
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(parent); index++)
        {
            var child = VisualTreeHelper.GetChild(parent, index);
            if (child is ScrollViewer scroller || (scroller = FindScroller(child)!) is not null) return scroller;
        }
        return null;
    }
}
