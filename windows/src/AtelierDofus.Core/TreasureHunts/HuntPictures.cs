using AtelierDofus.Core.Imaging;

namespace AtelierDofus.Core.TreasureHunts;

public sealed class HuntPictures(string folder, IImageFiles images, TimeProvider? clock = null)
{
    private const int MostKept = 5;

    private readonly TimeProvider clock = clock ?? TimeProvider.System;
    private string? lastReason;

    public string Folder => folder;

    public void Keep(PixelImage picture, string reason)
    {
        if (reason == lastReason) return;
        lastReason = reason;
        try
        {
            Directory.CreateDirectory(folder);
            images.Write(picture, Path.Combine(folder, $"chasse-{clock.GetLocalNow():yyyy-MM-dd-HH-mm-ss-fff}{images.Extension}"));
            foreach (var older in Directory.GetFiles(folder, $"chasse-*{images.Extension}").OrderDescending(StringComparer.Ordinal).Skip(MostKept)) File.Delete(older);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            System.Diagnostics.Trace.TraceWarning($"Image de chasse : {error.Message}");
        }
    }
}
