using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using AtelierDofus.Core.TreasureHunts;

namespace AtelierDofus.Core.Items;

public sealed record CatalogQuery(string Search, IReadOnlyList<int> TypeIds, int Page);

public sealed class DofusDbClient(HttpClient http)
{
    public const string BaseUrl = "https://api.dofusdb.fr";
    public const int PageSize = 50;
    private const int SuggestionCount = 8;
    private const int LongestSearch = 120;

    public static IReadOnlyList<int> SmithmagicTypeIds { get; } = [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 16, 17, 19, 22, 82, 271];

    private static readonly TimeSpan PauseBetweenPages = TimeSpan.FromMilliseconds(100);

    private static readonly string[] IndexFields = ["id", "name.fr", "level", "iconId", "hasRecipe", "exchangeable", "typeId"];
    private static readonly string[] EquipmentFields = ["id", "name.fr", "level", "typeId", "iconId", "effects.effectId", "effects.from", "effects.to", "effects.characteristic"];
    private static readonly string[] ItemFields = ["id", "name.fr", "level", "typeId", "hasRecipe", "img", "iconId"];

    private readonly ConcurrentDictionary<string, object> pagesForThisSession = new();
    private readonly ConcurrentDictionary<int, IReadOnlyList<RecipeIngredient>> recipesForThisSession = new();

    public static HttpClient CreateHttpClient() => new() { Timeout = TimeSpan.FromSeconds(15) };

    public static string IconUrl(int iconId) => $"{BaseUrl}/img/items/{iconId}.png";

    public async Task<IReadOnlyList<ItemType>> GetItemTypesAsync(CancellationToken cancellation = default)
    {
        var types = new List<ItemType>();
        int total;
        do
        {
            var page = await GetAsync<Page<ItemTypeDto>>("item-types", [.. Select("id", "categoryId", "name.fr"), ("$sort[id]", "1"), ("$limit", $"{PageSize}"), ("$skip", $"{types.Count}")], cancellation);
            if (page.Data.Count == 0 && types.Count < page.Total) throw new HttpRequestException("Types d’objets incomplets.");
            types.AddRange(page.Data.Select(type => new ItemType(type.Id, type.CategoryId, type.Name?.French ?? $"Type {type.Id}")));
            total = page.Total;
        } while (types.Count < total);
        return types;
    }

    public async Task<ItemPage> SearchCatalogAsync(CatalogQuery query, CancellationToken cancellation = default)
    {
        var search = query.Search.Trim();
        var parameters = new List<(string, string)> { ("$sort[id]", "-1"), ("$limit", $"{PageSize}"), ("$skip", $"{query.Page * PageSize}") };
        if (search.Length > 0 && search.All(char.IsAsciiDigit)) parameters.Add(("id", search));
        else if (NamePatterns.Market(Shorten(search)) is { Length: > 0 } pattern) parameters.Add(("slug.fr[$regex]", pattern));
        parameters.AddRange(query.TypeIds.Select(id => ("typeId[$in][]", $"{id}")));
        return await GetItemsAsync(parameters, cancellation);
    }

    public Task<IReadOnlyList<GameItem>> SearchByNameAsync(string name, CancellationToken cancellation = default) => SuggestAsync(name, [], cancellation);

    public Task<IReadOnlyList<GameItem>> SearchCraftableAsync(string name, CancellationToken cancellation = default) => SuggestAsync(name, [("hasRecipe", "true")], cancellation);

    public Task<IReadOnlyList<GameItem>> SearchEquipmentAsync(string name, CancellationToken cancellation = default) => SuggestAsync(name, AmongEquipment, cancellation);

    public async Task<IReadOnlyList<ItemWithEffects>> FindEquipmentByRangesAsync(IReadOnlyList<EffectRange> ranges, CancellationToken cancellation = default)
    {
        var filters = ranges.Index().SelectMany(entry => new[]
        {
            ($"$and[{entry.Index}][effects][$elemMatch][characteristic]", $"{entry.Item.Characteristic}"),
            ($"$and[{entry.Index}][effects][$elemMatch][from]", $"{entry.Item.Min}"),
            ($"$and[{entry.Index}][effects][$elemMatch][to]", $"{entry.Item.Max}"),
        });
        var page = await GetAsync<Page<ItemDto>>("items", [.. Select([.. ItemFields, "effects"]), ("$limit", $"{PageSize}"), .. filters, .. AmongEquipment], cancellation);
        return [.. page.Data.Select(item => item.ToItemWithEffects())];
    }

    public async Task<ItemWithEffects> GetWithEffectsAsync(int id, CancellationToken cancellation = default) =>
        (await GetAsync<ItemDto>($"items/{id}", Select([.. ItemFields, "effects"]), cancellation)).ToItemWithEffects();

    public async Task<IReadOnlyList<GameItem>> FindBySlugAsync(string regex, CancellationToken cancellation = default) =>
        (await GetItemsAsync([("$limit", $"{PageSize}"), ("slug.fr[$regex]", regex)], cancellation)).Items;

    public async Task<IReadOnlyList<GameItem>> GetByIdsAsync(IEnumerable<int> ids, CancellationToken cancellation = default)
    {
        var items = new List<GameItem>();
        foreach (var batch in ids.Chunk(PageSize))
        {
            items.AddRange((await GetItemsAsync([("$limit", $"{PageSize}"), .. batch.Select(id => ("id[$in][]", $"{id}"))], cancellation)).Items);
        }
        return items;
    }

    public async Task<IReadOnlyDictionary<int, IReadOnlyList<RecipeIngredient>>> GetRecipesAsync(IReadOnlyCollection<int> resultIds, CancellationToken cancellation = default)
    {
        foreach (var batch in resultIds.Where(id => !recipesForThisSession.ContainsKey(id)).Chunk(PageSize))
        {
            var page = await GetAsync<Page<RecipeDto>>("recipes", [("$limit", $"{PageSize}"), .. batch.Select(id => ("resultId[$in][]", $"{id}"))], cancellation);
            foreach (var recipe in page.Data)
            {
                if (recipe.ToIngredients() is { } ingredients) recipesForThisSession[recipe.ResultId] = ingredients;
            }
        }
        return resultIds.Distinct().Where(recipesForThisSession.ContainsKey).ToDictionary(id => id, id => recipesForThisSession[id]);
    }

    public async Task<byte[]> DownloadIconAsync(int iconId, CancellationToken cancellation = default)
    {
        try
        {
            return await http.GetByteArrayAsync(IconUrl(iconId), cancellation).ConfigureAwait(false);
        }
        catch (TaskCanceledException error) when (!cancellation.IsCancellationRequested)
        {
            throw new HttpRequestException("DofusDB ne répond pas.", error);
        }
    }

    public async Task<CatalogueStamp> GetStampAsync(CancellationToken cancellation = default)
    {
        var version = await FetchAsync<string>($"{BaseUrl}/version", cancellation).ConfigureAwait(false);
        var count = await FetchAsync<Page<ItemDto>>(Url("items", [("$limit", "0")]), cancellation).ConfigureAwait(false);
        return new(version, count.Total);
    }

    public async Task<IReadOnlyList<IndexedItem>> DownloadAllItemsAsync(CancellationToken cancellation = default)
    {
        var items = new List<IndexedItem>();
        while (true)
        {
            var after = items.Count == 0 ? 0 : items[^1].Id;
            var url = Url("items", [.. Select(IndexFields), ("$limit", $"{PageSize}"), ("$sort[id]", "1"), ("id[$gt]", $"{after}")]);
            var page = await FetchAsync<Page<ItemDto>>(url, cancellation).ConfigureAwait(false);
            items.AddRange(page.Data.Select(item => item.ToIndexedItem()));
            if (page.Data.Count == 0 || page.Data.Count >= page.Total) return items;
            await Task.Delay(PauseBetweenPages, cancellation).ConfigureAwait(false);
        }
    }

    public async Task<IReadOnlyList<ItemWithEffects>> DownloadTypeAsync(int typeId, CancellationToken cancellation = default)
    {
        var items = new List<ItemWithEffects>();
        while (true)
        {
            var after = items.Count == 0 ? 0 : items[^1].Item.Id;
            var url = Url("items", [.. Select(EquipmentFields), ("$limit", $"{PageSize}"), ("$sort[id]", "1"), ("typeId", $"{typeId}"), ("id[$gt]", $"{after}")]);
            var page = await FetchAsync<Page<ItemDto>>(url, cancellation).ConfigureAwait(false);
            items.AddRange(page.Data.Select(item => item.ToItemWithEffects()));
            if (page.Data.Count == 0 || page.Data.Count >= page.Total) return items;
            await Task.Delay(PauseBetweenPages, cancellation).ConfigureAwait(false);
        }
    }

    public async Task<IReadOnlyList<HuntClue>> GetHuntCluesAsync(CancellationToken cancellation = default)
    {
        var clues = new List<HuntClue>();
        while (true)
        {
            var page = await FetchAsync<Page<ClueDto>>(Url("point-of-interest", [("$limit", $"{PageSize}"), ("$skip", $"{clues.Count}"), ("lang", "fr")]), cancellation).ConfigureAwait(false);
            clues.AddRange(page.Data.Where(clue => clue.Name?.French is not null).Select(clue => new HuntClue(clue.Id, clue.Name!.French!)));
            if (page.Data.Count < PageSize) return clues;
            await Task.Delay(PauseBetweenPages, cancellation).ConfigureAwait(false);
        }
    }

    public async Task<IReadOnlyList<HuntMap>> GetHuntMapsAsync(MapPosition from, HuntDirection direction, CancellationToken cancellation = default)
    {
        try
        {
            var page = await FetchAsync<Page<HuntMapDto>>(Url("treasure-hunt", [("x", $"{from.X}"), ("y", $"{from.Y}"), ("direction", $"{(int)direction}"), ("$limit", $"{PageSize}"), ("lang", "fr")]), cancellation).ConfigureAwait(false);
            var maps = page.Data.Select(map => HuntMap.On(from, direction, new(map.PosX, map.PosY), map.Distance, [.. map.Pois.Select(clue => clue.Id)])).OfType<HuntMap>().ToList();
            return page.Data.Count == 0 || HuntMap.AreTowards(maps, from, direction) ? maps : throw new HttpRequestException("DofusDB a répondu pour une autre direction.");
        }
        catch (HttpRequestException error) when (error.StatusCode == HttpStatusCode.NotFound)
        {
            return [];
        }
    }

    private static IEnumerable<(string, string)> AmongEquipment => SmithmagicTypeIds.Select(id => ("typeId[$in][]", $"{id}"));

    private async Task<IReadOnlyList<GameItem>> SuggestAsync(string name, IEnumerable<(string, string)> filters, CancellationToken cancellation)
    {
        var pattern = NamePatterns.Market(Shorten(name.Trim()));
        if (pattern.Length == 0) return [];
        return (await GetItemsAsync([("$limit", $"{SuggestionCount}"), ("$sort[level]", "-1"), ("slug.fr[$regex]", pattern), .. filters], cancellation)).Items;
    }

    private static string Shorten(string search) => search.Length <= LongestSearch ? search : search[..LongestSearch];

    private async Task<ItemPage> GetItemsAsync(IEnumerable<(string, string)> filters, CancellationToken cancellation)
    {
        var page = await GetAsync<Page<ItemDto>>("items", [.. Select(ItemFields), .. filters], cancellation);
        return new([.. page.Data.Select(item => item.ToItem())], page.Total);
    }

    private static IEnumerable<(string, string)> Select(params string[] fields) => fields.Select((field, index) => ($"$select[{index}]", field));

    private async Task<T> GetAsync<T>(string path, IEnumerable<(string Name, string Value)> parameters, CancellationToken cancellation) where T : class
    {
        var url = Url(path, parameters);
        if (pagesForThisSession.TryGetValue(url, out var known)) return (T)known;
        var page = await FetchAsync<T>(url, cancellation);
        pagesForThisSession[url] = page;
        return page;
    }

    private static string Url(string path, IEnumerable<(string Name, string Value)> parameters) =>
        $"{BaseUrl}/{path}?{string.Join('&', parameters.Select(parameter => $"{Uri.EscapeDataString(parameter.Name)}={Uri.EscapeDataString(parameter.Value)}"))}";

    private async Task<T> FetchAsync<T>(string url, CancellationToken cancellation) where T : class
    {
        try
        {
            return await http.GetFromJsonAsync<T>(url, JsonSerializerOptions.Web, cancellation).ConfigureAwait(false) ?? throw new HttpRequestException("Réponse DofusDB vide.");
        }
        catch (JsonException error)
        {
            throw new HttpRequestException("Réponse DofusDB illisible.", error);
        }
        catch (TaskCanceledException error) when (!cancellation.IsCancellationRequested)
        {
            throw new HttpRequestException("DofusDB ne répond pas.", error);
        }
    }

    private sealed record Page<T>([property: JsonRequired] List<T> Data, int Total);

    private sealed record NameDto(string? Fr)
    {
        public string? French => string.IsNullOrWhiteSpace(Fr) ? null : Fr;
    }

    private sealed record ItemTypeDto(int Id, int CategoryId, NameDto? Name);

    private sealed record ClueDto(int Id, NameDto? Name);

    private sealed record HuntMapDto(int PosX, int PosY, int? Distance, [property: JsonRequired] List<ClueDto> Pois);

    private sealed record ItemTypeNameDto(NameDto? Name);

    private sealed record ItemDto(int Id, NameDto? Name, int? Level, int? TypeId, ItemTypeNameDto? Type, bool HasRecipe, string? Img, int? IconId, bool Exchangeable = false, List<ItemEffect>? Effects = null)
    {
        public GameItem ToItem() => new(Id, Name?.French ?? GameItem.FallbackName(Id), Level, TypeId, Type?.Name?.French, HasRecipe, Icon());

        public IndexedItem ToIndexedItem() => new(Id, Name?.French ?? GameItem.FallbackName(Id), Level, IconId, HasRecipe, Exchangeable, TypeId);

        public ItemWithEffects ToItemWithEffects() => new(ToItem(), Effects ?? []);

        private string? Icon()
        {
            if (!string.IsNullOrEmpty(Img) && !Img.Contains("undefined", StringComparison.Ordinal)) return Img;
            return IconId is { } id and > 0 ? IconUrl(id) : null;
        }
    }

    private sealed record RecipeDto(int ResultId, List<int> IngredientIds, List<int> Quantities, List<ItemDto>? Ingredients)
    {
        public IReadOnlyList<RecipeIngredient>? ToIngredients()
        {
            if (IngredientIds.Count == 0 || IngredientIds.Count != Quantities.Count || Quantities.Any(quantity => quantity <= 0)) return null;
            var known = (Ingredients ?? []).DistinctBy(item => item.Id).ToDictionary(item => item.Id, item => item.ToItem());
            return [.. IngredientIds.Zip(Quantities, (id, quantity) => new RecipeIngredient(known.GetValueOrDefault(id) ?? new(id, GameItem.FallbackName(id)), quantity))];
        }
    }
}
