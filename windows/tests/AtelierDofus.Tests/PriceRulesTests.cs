using AtelierDofus.Core.Items;
using AtelierDofus.Core.Ocr;
using AtelierDofus.Core.Prices;

namespace AtelierDofus.Tests;

public class PriceRulesTests
{
    private const int Fuel = 33401;
    private const int Rune = 1519;
    private const int Other = 289;

    [Theory]
    [InlineData("12 500", 12500L)]
    [InlineData("12\u202f500", 12500L)]
    [InlineData("2,4", 2L)]
    [InlineData("0,2", 1L)]
    [InlineData("-5", null)]
    [InlineData("", null)]
    [InlineData("abc", null)]
    public void Reads_typed_prices(string typed, long? expected) => Assert.Equal(expected, PriceRules.Parse(typed));

    [Fact]
    public void Prices_fuels_by_the_single_lot_and_the_rest_by_the_practical_average()
    {
        var reading = new AuctionReading("Objet", 40, [new(1, 90), new(10, 126)], [], null);

        Assert.Equal(90, PriceRules.FromReading(reading, Fuel));
        Assert.Equal(13, PriceRules.FromReading(reading, Rune));
        Assert.Equal(13, PriceRules.FromReading(reading, Other));
    }

    [Fact]
    public void Falls_back_to_the_displayed_average_except_for_runes_and_fuels()
    {
        var reading = new AuctionReading("Objet", 40, [], [], null);

        Assert.Equal(40, PriceRules.FromReading(reading, Other));
        Assert.Null(PriceRules.FromReading(reading, Rune));
        Assert.Null(PriceRules.FromReading(reading, Fuel));
    }

    [Fact]
    public void Adds_known_recipe_subtotals_and_counts_missing_prices()
    {
        var cost = CraftCost.Of([new(new GameItem(1, "A"), 3), new(new GameItem(2, "B"), 2)], id => id == 1 ? 7 : null);

        Assert.Equal([21, null], cost.Subtotals);
        Assert.Equal((21, 1), (cost.Total, cost.Missing));
    }
}
