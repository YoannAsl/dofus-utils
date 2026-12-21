using System.Runtime.InteropServices;

namespace AtelierDofus.Core.Imaging;

public sealed class PixelImage
{
    public const int BytesPerPixel = 4;

    public PixelImage(int width, int height) : this(width, height, new byte[BytesFor(width, height)])
    {
    }

    public PixelImage(int width, int height, byte[] bgra)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        ArgumentOutOfRangeException.ThrowIfLessThan(bgra.Length, BytesFor(width, height));
        Width = width;
        Height = height;
        Bgra = bgra;
    }

    public int Width { get; }
    public int Height { get; }
    public byte[] Bgra { get; }
    public int Stride => Width * BytesPerPixel;
    public int ByteCount => BytesFor(Width, Height);
    public PixelRect Bounds => new(0, 0, Width, Height);

    public ReadOnlySpan<uint> Row(int y) => MemoryMarshal.Cast<byte, uint>(Bgra.AsSpan(y * Stride, Stride));

    public static int Luminance(int red, int green, int blue) => (red * 19595 + green * 38470 + blue * 7471 + 0x8000) >> 16;

    public static int BytesFor(int width, int height) => checked(width * height * BytesPerPixel);

    public PixelImage Crop(PixelRect region)
    {
        var area = region.Intersect(Bounds);
        return CopyTo(new(area.Width, area.Height), area);
    }

    public PixelImage Crop(PixelRect region, ReusableImage target)
    {
        var area = region.Intersect(Bounds);
        return CopyTo(target.Resize(area.Width, area.Height), area);
    }

    private PixelImage CopyTo(PixelImage crop, PixelRect area)
    {
        for (var y = 0; y < area.Height; y++)
        {
            Bgra.AsSpan((area.Y + y) * Stride + area.X * BytesPerPixel, crop.Stride).CopyTo(crop.Bgra.AsSpan(y * crop.Stride));
        }
        return crop;
    }
}
