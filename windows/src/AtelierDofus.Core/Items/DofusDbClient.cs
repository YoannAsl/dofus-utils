using System.Collections.Concurrent;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AtelierDofus.Core.Items;

public sealed record CatalogQuery(string Search, IReadOnlyList<int> TypeIds, int Page);

public sealed class DofusDbClient(HttpClient http)
{
    public const string BaseUrl = "https://api.dofusdb.fr";
    public const int PageSize = 50;
    private const int SuggestionCount = 8;
    private const int LongestSearch = 120;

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

    public async Task<IReadOnlyList<GameItem>> SearchByNameAsync(string name, CancellationToken cancellation = default)
    {
        var pattern = NamePatterns.Market(Shorten(name.Trim()));
        if (pattern.Length == 0) return [];
        return (await GetItemsAsync([("$limit", $"{SuggestionCount}"), ("$sort[level]", "-1"), ("slug.fr[$regex]", pattern)], cancellation)).Items;
    }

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

    private static string Shorten(string search) => search.Length <= LongestSearch ? search : search[..LongestSearch];

    private async Task<ItemPage> GetItemsAsync(IEnumerable<(string, string)> filters, CancellationToken cancellation)
    {
        var page = await GetAsync<Page<ItemDto>>("items", [.. Select(ItemFields), .. filters], cancellation);
        return new([.. page.Data.Select(item => item.ToItem())], page.Total);
    }

    private static IEnumerable<(string, string)> Select(params string[] fields) => fields.Select((field, index) => ($"$select[{index}]", field));

    private async Task<T> GetAsync<T>(string path, IEnumerable<(string Name, string Value)> parameters, CancellationToken cancellation) where T : class
    {
        var query = string.Join('&', parameters.Select(parameter => $"{Uri.EscapeDataString(parameter.Name)}={Uri.EscapeDataString(parameter.Value)}"));
        var url = $"{BaseUrl}/{path}?{query}";
        if (pagesForThisSession.TryGetValue(url, out var known)) return (T)known;
        try
        {
            var page = await http.GetFromJsonAsync<T>(url, JsonSerializerOptions.Web, cancellation) ?? throw new HttpRequestException("Réponse DofusDB vide.");
            pagesForThisSession[url] = page;
            return page;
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

    private sealed record ItemTypeNameDto(NameDto? Name);

    private sealed record ItemDto(int Id, NameDto? Name, int? Level, int? TypeId, ItemTypeNameDto? Type, bool HasRecipe, string? Img, int? IconId)
    {
        public GameItem ToItem() => new(Id, Name?.French ?? GameItem.FallbackName(Id), Level, TypeId, Type?.Name?.French, HasRecipe, Icon());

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
