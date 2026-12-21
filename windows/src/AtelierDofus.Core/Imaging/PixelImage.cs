using System.Runtime.InteropServices;

namespace AtelierDofus.Core.Imaging;

public sealed class PixelImage
{
    public const int BytesPerPixel = 4;

    public PixelImage(int width, int height) : this(width, height, new byte[checked(width * height * BytesPerPixel)])
    {
    }

    public PixelImage(int width, int height, byte[] bgra)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        ArgumentOutOfRangeException.ThrowIfNotEqual(bgra.Length, width * height * BytesPerPixel);
        Width = width;
        Height = height;
        Bgra = bgra;
    }

    public int Width { get; }
    public int Height { get; }
    public byte[] Bgra { get; }
    public int Stride => Width * BytesPerPixel;
    public PixelRect Bounds => new(0, 0, Width, Height);

    public ReadOnlySpan<uint> Row(int y) => MemoryMarshal.Cast<byte, uint>(Bgra.AsSpan(y * Stride, Stride));

    public PixelImage Crop(PixelRect region)
    {
        var area = region.Intersect(Bounds);
        var crop = new PixelImage(area.Width, area.Height);
        for (var y = 0; y < area.Height; y++)
        {
            Bgra.AsSpan((area.Y + y) * Stride + area.X * BytesPerPixel, crop.Stride).CopyTo(crop.Bgra.AsSpan(y * crop.Stride));
        }
        return crop;
    }
}
