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
    public int Requests { get; private set; }

    public DofusDbClient Client() => new(new HttpClient(this));

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Requests++;
        if (IsOffline || Requests > FailsAfter) throw new HttpRequestException("offline");
        if (request.RequestUri!.AbsolutePath == "/version") return Reply(GameVersion);

        var query = System.Web.HttpUtility.ParseQueryString(request.RequestUri.Query);
        var after = int.Parse(query["id[$gt]"] ?? "0");
        var found = items.Where(item => item.Id > after && Regex.IsMatch(item.Slug, query["slug.fr[$regex]"] ?? "")).OrderBy(item => item.Id).ToList();
        var page = found.Take(int.Parse(query["$limit"] ?? "10")).Select(item => new { id = item.Id, name = new { fr = item.Name }, exchangeable = true });
        return Reply(new { data = page, total = found.Count });
    }

    private static Task<HttpResponseMessage> Reply<T>(T content) =>
        Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(JsonSerializer.Serialize(content)) });
}
