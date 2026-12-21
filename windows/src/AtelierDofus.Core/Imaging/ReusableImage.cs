namespace AtelierDofus.Core.Imaging;

public sealed class ReusableImage
{
    private const int GrowthStep = 4 << 20;

    private byte[] buffer = [];

    public PixelImage Resize(int width, int height)
    {
        var needed = PixelImage.BytesFor(width, height);
        if (buffer.Length < needed) buffer = GC.AllocateUninitializedArray<byte>(checked((needed + GrowthStep - 1) / GrowthStep * GrowthStep));
        return new(width, height, buffer);
    }

    public void Release() => buffer = [];
}
