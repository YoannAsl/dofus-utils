using AtelierDofus.Core.Imaging;
using AtelierDofus.Core.Items;

namespace AtelierDofus.Core.Inventories;

public sealed class ItemIconStore(DofusDbClient dofusDb, string folder, Func<byte[], PixelImage?> decode)
{
    public async Task<ItemIcon?> GetAsync(int iconId, CancellationToken cancellation = default)
    {
        var file = Path.Combine(folder, $"{iconId}.png");
        if (await ReadAsync(file, cancellation).ConfigureAwait(false) is { } kept && decode(kept) is { } known) return new(known);
        var content = await dofusDb.DownloadIconAsync(iconId, cancellation).ConfigureAwait(false);
        if (decode(content) is not { } icon) return null;
        try
        {
            Directory.CreateDirectory(folder);
            await File.WriteAllBytesAsync(file, content, cancellation).ConfigureAwait(false);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
        }
        return new(icon);
    }

    private static async Task<byte[]?> ReadAsync(string file, CancellationToken cancellation)
    {
        try
        {
            return await File.ReadAllBytesAsync(file, cancellation).ConfigureAwait(false);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
