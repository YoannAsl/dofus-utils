using System.Windows;
using System.Windows.Media;

namespace AtelierDofus.App.Views;

internal static class VisualSearch
{
    public static T? FirstIn<T>(DependencyObject? parent) where T : DependencyObject => AllIn<T>(parent).FirstOrDefault();

    public static IEnumerable<T> AllIn<T>(DependencyObject? parent) where T : DependencyObject
    {
        for (var index = 0; parent is not null && index < VisualTreeHelper.GetChildrenCount(parent); index++)
        {
            var child = VisualTreeHelper.GetChild(parent, index);
            if (child is T found) yield return found;
            foreach (var inside in AllIn<T>(child)) yield return inside;
        }
    }
}
