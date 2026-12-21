using System.Windows;
using Microsoft.Win32;

namespace AtelierDofus.App.Views;

public static class ImagePicking
{
    public static void ReadPickedImage(this DependencyObject view)
    {
        var window = (MainWindow)Window.GetWindow(view)!;
        var dialog = new OpenFileDialog { Filter = "Images|*.png;*.jpg;*.jpeg;*.bmp;*.webp" };
        if (dialog.ShowDialog(window) == true) _ = window.ReadImageFileAsync(dialog.FileName);
    }
}
