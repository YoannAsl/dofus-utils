using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using AtelierDofus.Core.Items;

namespace AtelierDofus.Tests;

internal sealed class FakeDofusDb(params (int Id, string Slug, string Name)[] items) : HttpMessageHandler
{
    public bool IsOffline { get; set; }
    public int Requests { get; private set; }

    public DofusDbClient Client() => new(new HttpClient(this));

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Requests++;
        if (IsOffline) throw new HttpRequestException("offline");
        var query = System.Web.HttpUtility.ParseQueryString(request.RequestUri!.Query);
        var pattern = query["slug.fr[$regex]"] ?? "";
        var found = items.Where(item => Regex.IsMatch(item.Slug, pattern)).Select(item => new { id = item.Id, name = new { fr = item.Name } }).ToList();
        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(JsonSerializer.Serialize(new { data = found, total = found.Count })) });
    }
}
