using AtelierDofus.App.ViewModels;
using AtelierDofus.Core.Items;
using AtelierDofus.Core.Prices;
using AtelierDofus.Core.Trading;

namespace AtelierDofus.Tests;

public sealed class SmithmagicSearchParityTests
{
    private sealed record Equipment(int Id, string Name, int Level, int TypeId, string TypeName, List<ItemEffect> Effects);

    private sealed record Filter(int? TypeId, long? Min, long? Max, string Text);

    private sealed record Shown(int Id, long Min, long Max, long Uses, double Density, long? RuneCost, long? Total, double? CostPerDensity);

    [Fact]
    public void Offers_the_runes_and_jobs_of_the_site()
    {
        var site = Assert.Single(SiteParity.Cases("smithmagic", "reference"));
        Assert.Equal(site.Read<int>("defaultRune"), SmithmagicSearchViewModel.DefaultRune.Id);
        SiteParity.AssertSame(site["runes"], GameData.DenseRunes.Select(rune => rune.Id), site);
        SiteParity.AssertSame(site["jobs"], SmithmagicJob.All, site);
    }

    [Fact]
    public void Rune_costs_match_the_site()
    {
        foreach (var entry in SiteParity.Cases("smithmagic", "acquisitions"))
        {
            var prices = entry.Read<Dictionary<long, long>>("prices");
            var rune = GameData.SmithmagicRune(entry.Read<int>("rune"))!;
            SiteParity.AssertSame(entry["expected"], RuneAcquisition.Cheapest(rune, id => prices.TryGetValue(id, out var price) ? price : null), entry);
        }
    }

    [Fact]
    public void Items_and_their_order_match_the_site()
    {
        foreach (var entry in SiteParity.Cases("smithmagic", "searches"))
        {
            var prices = entry.Read<Dictionary<long, long>>("prices");
            var rune = GameData.SmithmagicRune(entry.Read<int>("rune"))!;
            var filter = entry.Read<Filter>("filter");
            var candidates = entry.Read<List<Equipment>>("items")
                .Select(item => SmithmagicCandidate.Of(new(new(item.Id, item.Name, item.Level, item.TypeId, item.TypeName), item.Effects), rune))
                .OfType<SmithmagicCandidate>();
            var offers = SmithmagicOffer.Search(candidates, new(filter.TypeId, filter.Min, filter.Max, filter.Text), Enum.Parse<SmithmagicOrder>(entry.Read<string>("sort"), ignoreCase: true), entry.Read<long?>("runeCost"), id => prices.TryGetValue(id, out var price) ? price : null);
            var app = offers.Select(offer => new Shown(offer.Candidate.Item.Id, offer.Candidate.MinValue, offer.Candidate.MaxValue, offer.Candidate.RuneUses, offer.Candidate.PotentialDensity, offer.RuneCost, offer.TotalCost, offer.CostPerDensity));
            SiteParity.AssertSame(entry.Read<List<Shown>>("expected"), app, entry);
        }
    }
}
