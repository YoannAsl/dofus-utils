using AtelierDofus.Core.Imaging;

namespace AtelierDofus.App.ViewModels;

public interface IReadsImages
{
    Task ReadImageAsync(PixelImage image);
}

public interface IReadsSeveralImages
{
    bool ReadsImagesNow { get; }

    Task ReadImagesAsync(IEnumerable<PixelImage> images);
}
