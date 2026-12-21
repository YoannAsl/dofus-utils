using AtelierDofus.Core.Imaging;

namespace AtelierDofus.App.ViewModels;

public interface IReadsImages
{
    Task ReadImageAsync(PixelImage image);
}
