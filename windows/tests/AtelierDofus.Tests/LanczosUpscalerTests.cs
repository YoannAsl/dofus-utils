using System.Security.Cryptography;
using AtelierDofus.Core.Imaging;

namespace AtelierDofus.Tests;

public sealed class LanczosUpscalerTests
{
    [Theory]
    [InlineData(90, 61, 2, "B8855AEB80A67D66")]
    [InlineData(90, 61, 3, "ACA3E32868E58527")]
    [InlineData(90, 61, 4, "B6ECBFCAEF5DFB90")]
    [InlineData(3, 2, 5, "8F5604F5032AD092")]
    public void Enlarged_pixels_stay_the_ones_the_readings_were_checked_with(int width, int height, int factor, string expected)
    {
        var source = new PixelImage(width, height);
        new Random(1).NextBytes(source.Bgra);

        var enlarged = new LanczosUpscaler().Upscale(source, factor);

        Assert.Equal((width * factor, height * factor), (enlarged.Width, enlarged.Height));
        Assert.Equal(expected, Convert.ToHexString(SHA256.HashData(enlarged.Bgra.AsSpan(0, enlarged.ByteCount)))[..16]);
    }
}
