using System.IO;
using System.Reflection;
using System.Text.Json;
using AtelierDofus.Core.Ocr;

namespace AtelierDofus.Tests;

internal static class Repository
{
    public static string Root { get; } = typeof(Repository).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().Single(entry => entry.Key == "RepositoryRoot").Value!;

    public static string ReadText(params string[] path) => File.ReadAllText(Path.Combine([Root, .. path]));

    public static string ScreenFixture(string name) => Path.Combine(Root, "windows", "tests", "AtelierDofus.Tests", "Fixtures", "screens", name);

    public static OcrDocument OcrFixture(string name)
    {
        using var json = JsonDocument.Parse(File.ReadAllText(ScreenFixture($"{name}_windows_ocr.json")));
        return new([.. json.RootElement.GetProperty("lines").EnumerateArray().Select(line => new OcrLine(line.GetProperty("text").GetString()!, [.. line.GetProperty("words").EnumerateArray().Select(Word)]))]);
    }

    private static OcrWord Word(JsonElement word)
    {
        var box = word.GetProperty("box");
        return new(word.GetProperty("text").GetString()!, new(box.GetProperty("x").GetDouble(), box.GetProperty("y").GetDouble(), box.GetProperty("width").GetDouble(), box.GetProperty("height").GetDouble()));
    }
}
