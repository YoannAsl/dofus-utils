using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using AtelierDofus.App.Views;

namespace AtelierDofus.Tests;

public sealed class PageLayoutTests
{
    [Theory]
    [InlineData(800, 700, 584, false)]
    [InlineData(800, 300, 260, true)]
    [InlineData(1700, 700, 584, false)]
    [InlineData(2600, 700, 584, false)]
    public void The_last_part_fills_the_page_and_a_short_page_scrolls(double width, double height, double tableHeight, bool scrolls) => WindowsThread.Run(() =>
    {
        var form = new Border { Height = 84 };
        DockPanel.SetDock(form, Dock.Top);
        var table = new Border();
        var page = new PagePanel { Margin = new(16), Children = { form, table } };
        var scroller = new PageScroller { Content = page };

        scroller.Measure(new Size(width, height));
        scroller.Arrange(new Rect(0, 0, width, height));

        Assert.Equal(tableHeight, table.ActualHeight);
        Assert.Equal(scrolls, page.ActualHeight + 32 > height);
        Assert.InRange(page.ActualWidth, Math.Min(width - 64, 2000), 2000);
    });

    [Theory]
    [InlineData(1000, false)]
    [InlineData(1600, true)]
    public void Cards_stack_until_the_page_is_wide(double width, bool areBeside) => WindowsThread.Run(() =>
    {
        var first = new Border { Height = 50 };
        var second = new Border { Height = 80 };
        var hidden = new Border { Height = 90, Visibility = Visibility.Collapsed };
        var cards = new CardColumns { RowGap = 10, Children = { first, hidden, second } };

        Show(new PageScroller { Content = new PagePanel { Children = { cards } } }, width);

        var place = second.TranslatePoint(new(), first);
        Assert.Equal(areBeside, place.X >= first.ActualWidth);
        Assert.Equal(!areBeside, place.Y >= first.ActualHeight);
        Assert.Equal(first.ActualWidth, second.ActualWidth);
    });

    [Fact]
    public void A_wide_table_shares_the_extra_width_and_gives_it_back() => WindowsThread.Run(() =>
    {
        var name = Column("Objet", new(1, DataGridLengthUnitType.Star));
        var price = Column("Prix", new(150));
        var actions = Column("", new(80));
        var resized = Column("Type", new(120));
        var table = new DataGrid { Columns = { name, price, resized, actions } };
        Table.SetAlignsNumbers(table, true);
        Show(table, 900);
        table.RaiseEvent(new(FrameworkElement.LoadedEvent));
        Assert.Equal(150, price.Width.Value);

        Show(table, 1600);
        Assert.True(price.Width.Value > 150);
        Assert.True(name.Width.IsStar);
        Assert.Equal(80, actions.Width.Value);

        resized.Width = 300;
        Show(table, 900);
        Assert.Equal(150, price.Width.Value);
        Assert.Equal(300, resized.Width.Value);
    });

    [Theory]
    [InlineData(-100, "Type", 100)]
    [InlineData(150, "Prix", -100)]
    public void Columns_resized_from_the_edge_of_the_name_column_keep_their_width(double move, string resized, double change) => AppThread.Run(() =>
    {
        var name = Column("Objet", new(1, DataGridLengthUnitType.Star));
        var actions = Column("", new(110));
        var table = new DataGrid { Columns = { name, Column("Type", new(150)), Column("Prix", new(150)), actions } };
        Table.SetAlignsNumbers(table, true);
        using var window = new HwndSource(new HwndSourceParameters("test", 1240, 700) { WindowStyle = 0 }) { RootVisual = new Border { Child = table } };
        AppThread.LetBindingsUpdate();

        var column = table.Columns.Single(column => (string)column.Header == resized);
        var expected = column.ActualWidth + change;
        var header = VisualSearch.AllIn<DataGridColumnHeader>(table).Single(header => header.Column == name);
        var edge = (Thumb)header.Template.FindName("PART_RightHeaderGripper", header);
        edge.RaiseEvent(new DragStartedEventArgs(0, 0));
        edge.RaiseEvent(new DragDeltaEventArgs(move, 0));
        edge.RaiseEvent(new DragCompletedEventArgs(move, 0, false));
        Assert.Equal(expected, column.ActualWidth, 1.0);

        foreach (var width in new[] { 1300, 900, 1900 })
        {
            table.Width = width;
            AppThread.LetBindingsUpdate();
            Assert.Equal(expected, column.ActualWidth, 1.0);
            Assert.Equal(110, actions.ActualWidth, 1.0);
        }
        Assert.True(name.Width.IsStar);
    });

    private static DataGridTextColumn Column(string header, DataGridLength width) => new() { Header = header, Width = width, MinWidth = 60 };

    private static void Show(FrameworkElement element, double width)
    {
        element.Measure(new Size(width, 700));
        element.Arrange(new Rect(0, 0, width, 700));
        element.UpdateLayout();
    }
}
