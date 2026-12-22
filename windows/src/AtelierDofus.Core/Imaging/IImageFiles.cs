namespace AtelierDofus.Core.Imaging;

public interface IImageFiles
{
    string Extension { get; }

    PixelImage Read(string path);

    void Write(PixelImage image, string path);
}
