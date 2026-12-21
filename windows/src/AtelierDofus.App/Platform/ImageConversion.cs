using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AtelierDofus.Core.Imaging;

namespace AtelierDofus.App.Platform;

internal static class ImageConversion
{
    public static PixelImage FromFile(string path)
    {
        using var stream = File.OpenRead(path);
        return FromBitmap(BitmapDecoder.Create(stream, BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad).Frames[0]);
    }

    public static PixelImage FromBitmap(BitmapSource source)
    {
        var converted = new FormatConvertedBitmap(source, PixelFormats.Bgr32, null, 0);
        var image = new PixelImage(converted.PixelWidth, converted.PixelHeight);
        converted.CopyPixels(image.Bgra, image.Stride, 0);
        return image;
    }

    public static BitmapSource ToBitmap(PixelImage image)
    {
        var bitmap = BitmapSource.Create(image.Width, image.Height, 96, 96, PixelFormats.Bgr32, null, image.Bgra, image.Stride);
        bitmap.Freeze();
        return bitmap;
    }
}
