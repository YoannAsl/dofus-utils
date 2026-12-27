using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using AtelierDofus.Core.Items;

namespace AtelierDofus.Tests;

internal sealed class FakeDofusDb(params (int Id, string Slug, string Name)[] items) : HttpMessageHandler
{
    public bool IsOffline { get; set; }
    public int? FailsAfter { get; set; }
    public string GameVersion { get; set; } = "3.8.4.9";
    public byte[] Icon { get; set; } = [];
    public int Requests { get; private set; }

    public Dictionary<int, ItemEffect[]> Effects { get; } = [];
    public Dictionary<int, (int Id, int Quantity)[]> Recipes { get; } = [];

    public Dictionary<int, int> Types { get; } = [];
    public Dictionary<int, string> TypeNames { get; } = [];
    public int TypeRequests { get; private set; }
    public Task Answers { get; set; } = Task.CompletedTask;

    public DofusDbClient Client() => new(new HttpClient(this));

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Requests++;
        if (request.RequestUri!.AbsolutePath == "/item-types") TypeRequests++;
        await Answers.WaitAsync(cancellationToken);
        return await AnswerAsync(request);
    }

    private Task<HttpResponseMessage> AnswerAsync(HttpRequestMessage request)
    {
        if (IsOffline || Requests > FailsAfter) throw new HttpRequestException("offline");
        if (request.RequestUri!.AbsolutePath == "/version") return Reply(GameVersion);

        if (request.RequestUri.AbsolutePath.StartsWith("/img/", StringComparison.Ordinal)) return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(Icon) });

        var query = System.Web.HttpUtility.ParseQueryString(request.RequestUri.Query);
        if (Regex.Match(request.RequestUri.AbsolutePath, @"^/items/(\d+)$") is { Success: true } one)
        {
            var id = int.Parse(one.Groups[1].Value);
            return Reply(new { id, name = new { fr = items.First(item => item.Id == id).Name }, level = 60, typeId = Types.GetValueOrDefault(id), hasRecipe = Recipes.ContainsKey(id), effects = Effects.GetValueOrDefault(id) ?? [] });
        }
        if (request.RequestUri.AbsolutePath == "/item-types")
        {
            return Reply(new { data = TypeNames.Select(type => new { id = type.Key, categoryId = 2, name = new { fr = type.Value } }), total = TypeNames.Count });
        }
        if (request.RequestUri.AbsolutePath == "/recipes")
        {
            var wanted = (query.GetValues("resultId[$in][]") ?? []).Select(int.Parse).Where(Recipes.ContainsKey).ToList();
            return Reply(new { data = wanted.Select(id => new { resultId = id, ingredientIds = Recipes[id].Select(line => line.Id), quantities = Recipes[id].Select(line => line.Quantity) }), total = wanted.Count });
        }
        var after = int.Parse(query["id[$gt]"] ?? "0");
        var found = items.Where(item => item.Id > after && (query["typeId"] is not { } type || $"{Types.GetValueOrDefault(item.Id)}" == type) && Regex.IsMatch(item.Slug, query["slug.fr[$regex]"] ?? "")).OrderBy(item => item.Id).ToList();
        var page = found.Take(int.Parse(query["$limit"] ?? "10")).Select(item => new { id = item.Id, name = new { fr = item.Name }, exchangeable = true, hasRecipe = Recipes.ContainsKey(item.Id), level = 60, typeId = Types.GetValueOrDefault(item.Id), effects = Effects.GetValueOrDefault(item.Id) ?? [] });
        return Reply(new { data = page, total = found.Count });
    }

    private static Task<HttpResponseMessage> Reply<T>(T content) =>
        Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(JsonSerializer.Serialize(content)) });
}
