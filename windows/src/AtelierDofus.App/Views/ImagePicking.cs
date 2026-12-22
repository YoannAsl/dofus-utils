using System.Windows;
using Microsoft.Win32;

namespace AtelierDofus.App.Views;

public static class ImagePicking
{
    public static void ReadPickedImage(this DependencyObject view) => ReadPicked(view, severalAtOnce: false);

    public static void ReadPickedImages(this DependencyObject view) => ReadPicked(view, severalAtOnce: true);

    private static void ReadPicked(DependencyObject view, bool severalAtOnce)
    {
        var window = (MainWindow)Window.GetWindow(view)!;
        var dialog = new OpenFileDialog { Filter = "Images|*.png;*.jpg;*.jpeg;*.bmp;*.webp", Multiselect = severalAtOnce };
        if (dialog.ShowDialog(window) == true) _ = window.ReadImageFilesAsync(dialog.FileNames);
    }
}
