using System.Windows;
using System.Windows.Controls;
using AtelierDofus.App.Views;

namespace AtelierDofus.Tests;

public sealed class PageLayoutTests
{
    [Theory]
    [InlineData(800, 700, 584, false)]
    [InlineData(800, 300, 260, true)]
    [InlineData(2000, 700, 584, false)]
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
        Assert.InRange(page.ActualWidth, 1, 1120);
    });
}
