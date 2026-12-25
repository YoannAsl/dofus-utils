using System.Globalization;
using System.Text.Json;
using AtelierDofus.Core.Items;
using AtelierDofus.Core.Prices;
using AtelierDofus.Core.Text;

namespace AtelierDofus.Core.Storage;

public sealed class WebBackupReader
{
    private static readonly string[] Sections = ["prices", "itemPrices", "brisages", "brisageCoefficients", "trades"];

    private readonly List<string> problems = [];

    private WebBackupReader()
    {
    }

    public static WebBackup Read(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            return new WebBackupReader().ReadRoot(document.RootElement);
        }
        catch (JsonException)
        {
            throw new InvalidBackupException(["Le fichier n’est pas un JSON valide."]);
        }
    }

    private WebBackup ReadRoot(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object) throw new InvalidBackupException(["Le fichier n’est pas une sauvegarde d’Atelier Dofus."]);
        var isFirstVersionPriceMap = root.EnumerateObject().Any() && root.EnumerateObject().All(entry => ReadId(entry.Name) is not null);
        if (!isFirstVersionPriceMap && !Sections.Any(section => root.TryGetProperty(section, out _)))
        {
            throw new InvalidBackupException(["Le fichier n’est pas une sauvegarde d’Atelier Dofus."]);
        }

        var prices = new Dictionary<long, long>();
        if (isFirstVersionPriceMap) ReadPrices(root, "prices", prices);
        if (Section(root, "prices", JsonValueKind.Object) is { } runePrices) ReadPrices(runePrices, "prices", prices);
        if (Section(root, "itemPrices", JsonValueKind.Object) is { } itemPrices) ReadPrices(itemPrices, "itemPrices", prices);

        var coefficients = new Dictionary<long, double>();
        if (Section(root, "brisageCoefficients", JsonValueKind.Object) is { } savedCoefficients)
        {
            foreach (var entry in savedCoefficients.EnumerateObject())
            {
                var place = $"brisageCoefficients « {entry.Name} »";
                var id = Require(ReadId(entry.Name), place, "identifiant d’objet");
                coefficients[id] = Require(PositiveNumber(entry.Value), place, "coefficient");
            }
        }

        var shatters = ReadEntries(root, "brisages", ReadShatter);
        var trades = ReadEntries(root, "trades", ReadTrade);
        if (problems.Count > 0) throw new InvalidBackupException(problems);
        return new(prices, shatters, coefficients, trades, ExportDate(root));
    }

    private static DateTimeOffset? ExportDate(JsonElement root) =>
        Field(root, "exportedAt") is { ValueKind: JsonValueKind.String } text ? SiteDate.Parse(text.GetRawText().Trim('"')) : null;

    private JsonElement? Section(JsonElement root, string name, JsonValueKind kind)
    {
        if (!root.TryGetProperty(name, out var section) || section.ValueKind == JsonValueKind.Null) return null;
        if (section.ValueKind == kind) return section;
        problems.Add($"La section {name} est mal formée.");
        return null;
    }

    private void ReadPrices(JsonElement section, string name, Dictionary<long, long> prices)
    {
        foreach (var entry in section.EnumerateObject())
        {
            var isEmpty = entry.Value.ValueKind == JsonValueKind.Null || (entry.Value.ValueKind == JsonValueKind.String && string.IsNullOrWhiteSpace(entry.Value.GetString()));
            if (isEmpty) continue;
            var place = $"{name} « {entry.Name} »";
            var id = Require(ReadId(entry.Name), place, "identifiant d’objet");
            var price = entry.Value.ValueKind switch
            {
                JsonValueKind.Number => PriceRules.ToWholeKamas(entry.Value.GetDouble()),
                JsonValueKind.String => PriceRules.Parse(entry.Value.GetString()),
                _ => null,
            };
            prices[id] = Require(price, place, "prix");
        }
    }

    private List<T> ReadEntries<T>(JsonElement root, string name, Func<JsonElement, string, T> read)
    {
        var entries = new List<T>();
        if (Section(root, name, JsonValueKind.Array) is not { } section) return entries;
        foreach (var (index, entry) in section.EnumerateArray().Index())
        {
            var place = $"{name} n°{index + 1}";
            if (entry.ValueKind == JsonValueKind.Object) entries.Add(read(entry, place));
            else problems.Add($"{place} : entrée mal formée.");
        }
        return entries;
    }

    private Shatter ReadShatter(JsonElement entry, string place) => new(
        RequireText(entry, "id", place),
        RequireDate(entry, place),
        ReadOptionalId(entry, "itemId", place),
        RequireText(entry, "itemName", place),
        ReadOptionalId(entry, "iconId", place),
        ReadOptionalId(entry, "level", place),
        Require(PositiveInteger(Field(entry, "quantity")), place, "quantity"),
        RequireAmount(entry, "unitCost", place),
        Field(entry, "coefficient") is { } coefficient ? Require(PositiveNumber(coefficient), place, "coefficient") : null,
        ReadRunes(entry, place, (rune, runePlace) => new ShatterRune(
            RequireRune(rune, "id", GameData.IsRune, runePlace),
            Require(PositiveInteger(Field(rune, "quantity")), runePlace, "quantity"),
            Field(rune, "price") is { } price ? Require(PositiveNumber(price), runePlace, "price") : null)));

    private Trade ReadTrade(JsonElement entry, string place)
    {
        TradeKind? kind = Field(entry, "kind") is { ValueKind: JsonValueKind.String } text
            ? text.GetString() switch
            {
                "craft" => TradeKind.Craft,
                "smithmagic" => TradeKind.Smithmagic,
                "sale" => TradeKind.Sale,
                _ => null,
            }
            : null;
        return new(
            RequireText(entry, "id", place),
            RequireDate(entry, place),
            Require(kind, place, "kind"),
            Require(ReadId(Field(entry, "itemId")), place, "itemId"),
            RequireText(entry, "itemName", place),
            ReadOptionalId(entry, "iconId", place),
            ReadOptionalId(entry, "level", place),
            Require(PositiveInteger(Field(entry, "quantity")), place, "quantity"),
            RequireAmount(entry, "amount", place),
            kind == TradeKind.Sale && Field(entry, "fees") is not null ? RequireAmount(entry, "fees", place) : 0,
            ReadRunes(entry, place, (rune, runePlace) => new TradeRune(
                RequireRune(rune, "runeId", GameData.IsSmithmagicRune, runePlace),
                Require(PositiveInteger(Field(rune, "count")), runePlace, "count"),
                Require(Number(Field(rune, "unitPrice")) is >= 0 and var price ? price : (double?)null, runePlace, "unitPrice"))));
    }

    private List<T> ReadRunes<T>(JsonElement entry, string place, Func<JsonElement, string, T> read)
    {
        if (Field(entry, "runes") is not { } runes) return [];
        if (runes.ValueKind == JsonValueKind.Array && runes.EnumerateArray().All(rune => rune.ValueKind == JsonValueKind.Object))
        {
            return [.. runes.EnumerateArray().Select((rune, index) => read(rune, $"{place}, rune n°{index + 1}"))];
        }
        problems.Add($"{place} : runes mal formées.");
        return [];
    }

    private T Require<T>(T? value, string place, string field) where T : struct
    {
        if (value is null) problems.Add($"{place} : {field} invalide.");
        return value ?? default;
    }

    private string RequireText(JsonElement entry, string field, string place)
    {
        if (Field(entry, field) is { ValueKind: JsonValueKind.String } text) return text.GetString()!;
        problems.Add($"{place} : {field} invalide.");
        return "";
    }

    private string RequireDate(JsonElement entry, string place)
    {
        var date = RequireText(entry, "date", place);
        if (date.Length > 0 && !DateTimeOffset.TryParse(date, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out _)) problems.Add($"{place} : date invalide.");
        return date;
    }

    private long RequireAmount(JsonElement entry, string field, string place) =>
        Require(Number(Field(entry, field)) is >= 0 and <= PriceRules.HighestPrice and var amount ? (long)Math.Floor(amount + 0.5) : (long?)null, place, field);

    private long RequireRune(JsonElement rune, string field, Func<long, bool> isKnown, string place) =>
        Require(ReadId(Field(rune, field)) is { } id && isKnown(id) ? id : (long?)null, place, field);

    private long? ReadOptionalId(JsonElement entry, string field, string place) =>
        Field(entry, field) is { } value ? Require(ReadId(value), place, field) : null;

    private static JsonElement? Field(JsonElement entry, string name) =>
        entry.TryGetProperty(name, out var value) && value.ValueKind != JsonValueKind.Null ? value : null;

    private static long? ReadId(JsonElement? value) => value switch
    {
        { ValueKind: JsonValueKind.Number } number when number.TryGetInt64(out var id) && id >= 0 => id,
        { ValueKind: JsonValueKind.String } text => ReadId(text.GetString()!),
        _ => null,
    };

    private static long? ReadId(string text) => long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var id) ? id : null;

    private static double? Number(JsonElement? value) => value is { ValueKind: JsonValueKind.Number } number ? number.GetDouble() : null;

    private static double? PositiveNumber(JsonElement value) => Number(value) is > 0 and var number && double.IsFinite(number) ? number : null;

    private static long? PositiveInteger(JsonElement? value) => Number(value) is > 0 and <= int.MaxValue and var number && double.IsInteger(number) ? (long)number : null;
}
