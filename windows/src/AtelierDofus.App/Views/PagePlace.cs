using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using AtelierDofus.Core.Items;

namespace AtelierDofus.App.Views;

internal sealed record PagePlace(IReadOnlyList<double> Offsets, GameItem Item)
{
    public static PagePlace Of(FrameworkElement page, GameItem item) => new([.. ScrollersIn(page).Select(scroller => scroller.VerticalOffset)], item);

    public void ReturnTo(FrameworkElement page)
    {
        page.UpdateLayout();
        foreach (var (scroller, offset) in ScrollersIn(page).Zip(Offsets).ToList()) scroller.ScrollToVerticalOffset(offset);
        page.UpdateLayout();
        VisualSearch.AllIn<ItemNameLink>(page).FirstOrDefault(link => link.IsVisible && link.Item?.Id == Item.Id)?.FocusName();
    }

    private static IEnumerable<ScrollViewer> ScrollersIn(FrameworkElement page) => VisualSearch.AllIn<ScrollViewer>(page).Where(scroller => scroller is { IsVisible: true, TemplatedParent: not TextBoxBase });
}
