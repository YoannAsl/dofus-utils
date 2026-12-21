using System.Text.Json.Nodes;
using AtelierDofus.Core.Items;
using AtelierDofus.Core.Prices;
using AtelierDofus.Core.Smithmagic;
using AtelierDofus.Core.Storage;
using AtelierDofus.Core.Text;
using AtelierDofus.Core.Trading;

namespace AtelierDofus.Tests;

public class TrackingParityTests
{
    private const string Area = "tracking";

    [Fact]
    public void Ledgers()
    {
        foreach (var entry in SiteParity.Cases(Area, "ledgers"))
        {
            var prices = entry.Read<Dictionary<long, long>>("prices");
            var ledgers = ItemLedger.Summarize(entry["trades"]!.AsArray().Select(trade => ReadTrade(trade!)), entry["shatters"]!.AsArray().Select(shatter => ReadShatter(shatter!)));
            var actual = ledgers.Select(ledger => new
            {
                ledger.Key, ledger.ItemId, ledger.ItemName, ledger.IconId, ledger.Level, ledger.Crafted, ledger.Sold, ledger.Shattered, ledger.CraftCost, ledger.Smithmagic, ledger.Bought, ledger.Spent, ledger.Revenue, ledger.Fees,
                ledger.RuneValue, ledger.RuneMissing, ledger.Stock, ledger.StockCost, ledger.MatchedSales, ledger.MatchedMargin, ledger.LastDate, ledger.NetRevenue, ledger.Income, ledger.Balance, ledger.UnitCost, ledger.StockUnitCost, ledger.UnitSale,
                ledger.Margin, ledger.UncostedSales, StockValue = ledger.ItemId is { } id && prices.TryGetValue(id, out var price) ? ledger.Stock * price : (double?)null,
            });
            SiteParity.AssertSame(entry["expected"], actual, entry);
        }
    }

    [Fact]
    public void Taxes() => Compare("taxes", entry => ItemLedger.TaxOn(entry.Read<long>("amount")));

    [Fact]
    public void Money() => Compare("money", entry => French.Money(entry.Read<double>("value"))[..^2]);

    [Fact]
    public void Typed_prices() => Compare("prices", entry => PriceRules.Parse(entry.Read<string>("text")));

    [Fact]
    public void Runes() => Compare("runes", entry => GameData.SmithmagicRune(entry.Read<long>("id")) is { } rune
        ? new { rune.Tier, rune.BaseName, rune.ShortName, rune.Density, Label = rune.Effect?.Label ?? "Effet inconnu" }
        : null);

    [Fact]
    public void Typed_rune_names()
    {
        foreach (var entry in SiteParity.Cases(Area, "typedRunes"))
        {
            var text = entry.Read<string>("text");
            Assert.Equal((entry.Read<int?>("rune"), entry.Read<int?>("smithmagic")), (GameData.FindRune(text)?.Id, GameData.FindSmithmagicRune(text)?.Id));
        }
    }

    [Fact]
    public void Sorted_tables() => Compare("sorts", entry =>
        TableOrder.Sort(entry["values"]!.AsArray().Index(), row => row.Item is null ? null : row.Item.GetValueKind() == System.Text.Json.JsonValueKind.String ? row.Item.GetValue<string>() : (IComparable)row.Item.GetValue<double>(), entry.Read<string>("direction") == "desc")
            .Select(row => row.Index));

    [Fact]
    public void Effect_labels() => Compare("effects", entry => ForgeEffect.Match(entry.Read<string>("label"), entry.Read<bool>("percent"))?.Characteristic);

    [Fact]
    public void Runes_used_between_readings()
    {
        foreach (var entry in SiteParity.Cases(Area, "stocks"))
        {
            var tracker = new RuneStockTracker();
            foreach (var step in entry["steps"]!.AsArray().Select(step => step!))
            {
                if (step["leaves"] is not null)
                {
                    tracker.LeaveForge();
                    continue;
                }
                var row = new ForgeRow(1, 9, 1, entry.Read<bool>("percent"), entry.Read<string>("label"), "") { Stock = step.Read<List<int?>>("stock") };
                SiteParity.AssertSame(step["expected"], tracker.Follow(new("", null, [row], step.Read<bool>("settled"))), entry);
            }
        }
    }

    [Fact]
    public void Items_in_the_forge()
    {
        foreach (var entry in SiteParity.Cases(Area, "forgeItems"))
        {
            var (known, seen) = (ForgeItem.Of(ReadForge(entry["first"]!)), ForgeItem.Of(ReadForge(entry["second"]!)));
            var merged = known.CompletedBy(seen);
            var candidates = entry["candidates"]!.AsArray().Select(candidate => new ItemWithEffects(new(candidate!.Read<int>("id"), candidate!.Read<string>("name")), candidate!.Read<List<ItemEffect>>("effects"))).ToList();
            Assert.Equal(entry.Read<bool>("same"), known.IsSameAs(seen));
            SiteParity.AssertSame(entry["merged"], new { merged.Name, merged.Ranges }, entry);
            SiteParity.AssertSame(entry["identifying"], merged.IdentifyingRanges(), entry);
            Assert.Equal(entry.Read<int?>("best"), merged.Ranges.Count == 0 ? null : merged.BestMatch(candidates)?.Id);
        }
    }

    [Fact]
    public void Item_names()
    {
        foreach (var entry in SiteParity.Cases(Area, "names"))
        {
            var (left, right) = (entry.Read<string>("left"), entry.Read<string>("right"));
            Assert.Equal((entry.Read<bool>("same"), entry.Read<bool>("exact"), entry.Read<string>("pattern")), (ForgeItem.IsSameName(left, right), ForgeItem.IsExactName(left, right), NamePatterns.Market(left)));
        }
    }

    private static void Compare(string group, Func<JsonNode, object?> run)
    {
        foreach (var entry in SiteParity.Cases(Area, group)) SiteParity.AssertSame(entry["expected"], run(entry), entry);
    }

    private static Trade ReadTrade(JsonNode trade) => new(
        trade.Read<string>("id"), trade.Read<string>("date"), Enum.Parse<TradeKind>(trade.Read<string>("kind"), ignoreCase: true), trade.Read<long>("itemId"), trade.Read<string>("itemName"), trade.Read<long?>("iconId"), trade.Read<long?>("level"),
        trade.Read<long>("quantity"), trade.Read<long>("amount"), trade.Read<long>("fees"), trade.Read<List<TradeRune>>("runes"));

    private static Shatter ReadShatter(JsonNode shatter) => new(
        shatter.Read<string>("id"), shatter.Read<string>("date"), shatter.Read<long?>("itemId"), shatter.Read<string>("itemName"), shatter.Read<long?>("iconId"), shatter.Read<long?>("level"), shatter.Read<long>("quantity"), shatter.Read<long>("unitCost"),
        shatter.Read<double?>("coefficient"), [.. shatter["runes"]!.AsArray().Select(rune => new ShatterRune(rune!.Read<long>("id"), rune!.Read<long>("quantity"), rune!.Read<double?>("price")))]);

    private static ForgeReading ReadForge(JsonNode reading) => new(reading.Read<string>("item"), null, [.. reading["rows"]!.AsArray().Select(row =>
        new ForgeRow(row!.Read<int?>("min"), row!.Read<int?>("max"), row!.Read<int?>("value"), row!.Read<bool>("percent"), row!.Read<string>("label"), row!.Read<string>("text")))]);
}
