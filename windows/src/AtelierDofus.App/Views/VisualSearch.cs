using System.Windows;
using System.Windows.Media;

namespace AtelierDofus.App.Views;

internal static class VisualSearch
{
    public static T? FirstIn<T>(DependencyObject? parent) where T : DependencyObject
    {
        for (var index = 0; parent is not null && index < VisualTreeHelper.GetChildrenCount(parent); index++)
        {
            var child = VisualTreeHelper.GetChild(parent, index);
            if ((child as T ?? FirstIn<T>(child)) is { } found) return found;
        }
        return null;
    }
}
