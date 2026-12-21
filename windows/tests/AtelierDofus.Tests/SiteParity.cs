using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace AtelierDofus.Tests;

internal static class SiteParity
{
    private const string LargerRunFolder = "PARITY_DIR";

    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web) { NumberHandling = JsonNumberHandling.AllowReadingFromString };

    public static IEnumerable<JsonNode> Cases(string area, string group)
    {
        var folder = Environment.GetEnvironmentVariable(LargerRunFolder) ?? Path.Combine(Repository.Root, "windows", "tests", "AtelierDofus.Tests", "Fixtures", "parity");
        using var stream = File.OpenRead(Path.Combine(folder, $"{area}.json"));
        var cases = JsonNode.Parse(stream)![group]!.AsArray();
        Assert.NotEmpty(cases);
        return cases.Select(entry => entry!);
    }

    public static T Read<T>(this JsonNode node, string property) => node[property].Deserialize<T>(Options)!;

    public static T Read<T>(this JsonNode node) => node.Deserialize<T>(Options)!;

    public static void AssertSame(object? expected, object? actual, JsonNode input)
    {
        var (site, app) = (JsonSerializer.SerializeToNode(expected, Options), JsonSerializer.SerializeToNode(actual, Options));
        if (!JsonNode.DeepEquals(site, app)) Assert.Fail($"Site: {site?.ToJsonString()}\nApp:  {app?.ToJsonString()}\nCase: {input.ToJsonString()}");
    }
}
