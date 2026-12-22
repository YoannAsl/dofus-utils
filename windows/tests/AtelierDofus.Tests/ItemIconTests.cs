using System.Globalization;
using System.IO;
using System.Windows.Media.Imaging;
using AtelierDofus.App.Platform;
using AtelierDofus.App.Views;
using AtelierDofus.Core.Imaging;

namespace AtelierDofus.Tests;

public sealed class ItemIconTests : IDisposable
{
    private readonly string file = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.png");
    private readonly ItemIconConverter icons = new();

    public ItemIconTests() => new PngFiles().Write(new PixelImage(128, 128), file);

    [Fact]
    public void RefreshingARowKeepsTheIconAlreadyInMemory() => Assert.Same(IconOf(file), IconOf(file));

    [Fact]
    public void AnIconIsKeptAtTheSizeItIsShown() => Assert.Equal(80, Assert.IsType<BitmapImage>(IconOf(file)).PixelWidth);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("pas une adresse")]
    public void AnItemWithoutIconShowsNothing(string? address) => Assert.Null(IconOf(address));

    public void Dispose() => File.Delete(file);

    private object? IconOf(string? address) => icons.Convert(address, typeof(System.Windows.Media.ImageSource), null, CultureInfo.InvariantCulture);
}
