using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media.Imaging;
using AtelierDofus.App.ViewModels;

namespace AtelierDofus.App.Platform;

internal static class ClipboardImage
{
    public static BitmapSource? Read() => Clipboard.ContainsImage() && !Clipboard.ContainsText() ? Clipboard.GetImage() : null;

    public static BitmapSource? Paste(Func<BitmapSource?> read, bool isPastingText, Notifications notifications)
    {
        try
        {
            return read();
        }
        catch (ExternalException)
        {
            if (!isPastingText) notifications.Show("Presse-papiers occupé par un autre programme. Réessaie.");
            return null;
        }
    }
}
