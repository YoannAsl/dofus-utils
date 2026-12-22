using System.Text.Json;

namespace AtelierDofus.Core.Items;

public sealed class EquipmentCatalogue(DofusDbClient dofusDb, string folder)
{
    private const int CurrentFormat = 1;

    private readonly Dictionary<int, IReadOnlyList<ItemWithEffects>> read = [];
    private CatalogueStamp? latest;

    public bool Has(IEnumerable<int> typeIds) => typeIds.All(read.ContainsKey);

    public IReadOnlyList<ItemWithEffects> Of(IEnumerable<int> typeIds) => [.. typeIds.SelectMany(typeId => read[typeId])];

    public async Task ReadAsync(IReadOnlyList<int> typeIds, Action<int> onStarted, CancellationToken cancellation = default)
    {
        foreach (var (index, typeId) in typeIds.Index())
        {
            onStarted(index);
            if (!read.ContainsKey(typeId)) read[typeId] = await ReadTypeAsync(typeId, cancellation);
        }
    }

    private async Task<IReadOnlyList<ItemWithEffects>> ReadTypeAsync(int typeId, CancellationToken cancellation)
    {
        var file = Path.Combine(folder, $"{typeId}.json");
        var saved = await Task.Run(() => Load(file), cancellation);
        try
        {
            latest ??= await dofusDb.GetStampAsync(cancellation);
            if (saved?.Stamp == latest) return saved.Items!;
            var items = await dofusDb.DownloadTypeAsync(typeId, cancellation);
            await SaveAsync(file, new(CurrentFormat, latest, items), cancellation);
            return items;
        }
        catch (HttpRequestException) when (saved is not null)
        {
            return saved.Items!;
        }
    }

    private static SavedType? Load(string file)
    {
        try
        {
            using var stream = File.OpenRead(file);
            return JsonSerializer.Deserialize<SavedType>(stream) is { Format: CurrentFormat, Stamp: not null, Items: not null } saved ? saved : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    private static async Task SaveAsync(string file, SavedType type, CancellationToken cancellation)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            var partial = file + ".partiel";
            await using (var stream = File.Create(partial)) await JsonSerializer.SerializeAsync(stream, type, cancellationToken: cancellation);
            File.Move(partial, file, overwrite: true);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
        }
    }

    private sealed record SavedType(int Format, CatalogueStamp? Stamp, IReadOnlyList<ItemWithEffects>? Items);
}
