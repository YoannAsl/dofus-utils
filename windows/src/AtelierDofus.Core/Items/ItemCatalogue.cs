using System.Text.Json;

namespace AtelierDofus.Core.Items;

public sealed record CatalogueStamp(string GameVersion, int ItemCount);

public sealed class ItemCatalogue(DofusDbClient dofusDb, string file)
{
    private const int CurrentFormat = 1;

    private CatalogueStamp? stamp;

    public ItemNameIndex? Names { get; private set; }

    public void LoadFromDisk()
    {
        try
        {
            using var stream = File.OpenRead(file);
            if (JsonSerializer.Deserialize<SavedCatalogue>(stream) is not { Format: CurrentFormat, Stamp: { } saved, Items: { Count: > 0 } items }) return;
            Names = new(items);
            stamp = saved;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
        }
    }

    public async Task<bool> RefreshAsync(CancellationToken cancellation = default)
    {
        var latest = await dofusDb.GetStampAsync(cancellation).ConfigureAwait(false);
        if (Names is not null && stamp == latest) return false;
        var items = await dofusDb.DownloadAllItemsAsync(cancellation).ConfigureAwait(false);
        if (items.Count < latest.ItemCount) throw new HttpRequestException("Liste d’objets DofusDB incomplète.");
        Names = new(items);
        stamp = latest;
        await SaveAsync(new(CurrentFormat, latest, items), cancellation).ConfigureAwait(false);
        return true;
    }

    private async Task SaveAsync(SavedCatalogue catalogue, CancellationToken cancellation)
    {
        var partial = file + ".partiel";
        await using (var stream = File.Create(partial)) await JsonSerializer.SerializeAsync(stream, catalogue, cancellationToken: cancellation).ConfigureAwait(false);
        File.Move(partial, file, overwrite: true);
    }

    private sealed record SavedCatalogue(int Format, CatalogueStamp? Stamp, IReadOnlyList<IndexedItem>? Items);
}
