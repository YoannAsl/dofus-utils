using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AtelierDofus.Core.Imaging;

namespace AtelierDofus.App.Platform;

public sealed class PngFiles : IImageFiles
{
    public string Extension => ".png";

    public PixelImage Read(string path) => ImageConversion.FromFile(path);

    public void Write(PixelImage image, string path)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(ImageConversion.ToBitmap(image)));
        using var stream = File.Create(path);
        encoder.Save(stream);
    }
}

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

    public static PixelImage? WithTransparency(byte[] content)
    {
        try
        {
            using var stream = new MemoryStream(content);
            var converted = new FormatConvertedBitmap(BitmapDecoder.Create(stream, BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad).Frames[0], PixelFormats.Bgra32, null, 0);
            var image = new PixelImage(converted.PixelWidth, converted.PixelHeight);
            converted.CopyPixels(image.Bgra, image.Stride, 0);
            return image;
        }
        catch (Exception error) when (error is FileFormatException or NotSupportedException or IOException or ArgumentException or InvalidOperationException or OverflowException)
        {
            return null;
        }
    }

    public static BitmapSource ToBitmap(PixelImage image)
    {
        var bitmap = BitmapSource.Create(image.Width, image.Height, 96, 96, PixelFormats.Bgr32, null, image.Bgra, image.Stride);
        bitmap.Freeze();
        return bitmap;
    }
}
