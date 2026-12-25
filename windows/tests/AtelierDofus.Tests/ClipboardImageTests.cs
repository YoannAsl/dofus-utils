using System.Runtime.InteropServices;
using System.Windows.Media.Imaging;
using AtelierDofus.App.Platform;
using AtelierDofus.App.ViewModels;
using AtelierDofus.Core.Imaging;

namespace AtelierDofus.Tests;

public sealed class ClipboardImageTests
{
    private const int ClipboardCannotOpen = unchecked((int)0x800401D0);

    private readonly Notifications notifications = new();

    [Theory]
    [InlineData(false, "Presse-papiers occupé par un autre programme. Réessaie.")]
    [InlineData(true, null)]
    public void A_busy_clipboard_is_reported_unless_text_is_being_pasted(bool isPastingText, string? message)
    {
        Assert.Null(ClipboardImage.Paste(() => throw new COMException("CLIPBRD_E_CANT_OPEN", ClipboardCannotOpen), isPastingText, notifications));
        Assert.Equal(message, notifications.Message);
    }

    [Fact]
    public void A_copied_image_is_pasted_without_a_message()
    {
        BitmapSource image = ImageConversion.ToBitmap(new PixelImage(2, 2));

        Assert.Same(image, ClipboardImage.Paste(() => image, isPastingText: false, notifications));
        Assert.Null(notifications.Message);
    }
}
