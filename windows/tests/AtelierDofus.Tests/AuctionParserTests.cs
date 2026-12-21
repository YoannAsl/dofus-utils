using AtelierDofus.Core.Ocr;

namespace AtelierDofus.Tests;

public class AuctionParserTests
{
    [Fact]
    public void Reads_the_item_and_every_visible_lot()
    {
        var result = AuctionParser.Parse(Repository.OcrFixture("sample"));

        Assert.Equal("Blé", result.ItemName);
        Assert.Equal([new(1, 43), new(10, 979), new(100, 2397), new(1000, 6190)], result.Lots);
        Assert.Equal([43, 97.9, 23.97, 6.19], result.Lots.Select(lot => Math.Round(lot.UnitPrice, 6)));
        Assert.Equal(1000, result.BestLot?.Quantity);
        Assert.Equal(9609.0 / 1111, result.WeightedAverageUnitPrice!.Value, 7);
        Assert.Equal(6.19, result.PracticalAverageUnitPrice!.Value, 7);
        Assert.Empty(result.Warnings);
    }

    [Fact]
    public void Reads_the_letter_o_as_zero_in_lot_quantities()
    {
        var result = AuctionParser.Parse(Repository.OcrFixture("rune_fo"));

        Assert.Equal("Rune Fo", result.ItemName);
        Assert.Equal(35, result.DisplayedAveragePrice);
        Assert.Equal([new(1, 25), new(10, 276), new(100, 2977), new(1000, 31897)], result.Lots);
        Assert.Equal(new(1, 25), result.BestLot);
        Assert.Equal(35175.0 / 1111, result.WeightedAverageUnitPrice!.Value, 7);
        Assert.Equal((25 * 0.1 + 27.6) / 1.1, result.PracticalAverageUnitPrice!.Value, 7);
        Assert.Empty(result.Warnings);
    }

    [Fact]
    public void Finds_the_popup_in_a_full_screenshot()
    {
        var result = AuctionParser.Parse(Repository.OcrFixture("full_screenshot"));

        Assert.Equal("Rune Cri", result.ItemName);
        Assert.Equal([new(1, 2018), new(10, 21403), new(100, 218965)], result.Lots);
        Assert.Equal(new(1, 2018), result.BestLot);
        Assert.Equal(242386.0 / 111, result.WeightedAverageUnitPrice!.Value, 7);
        Assert.Equal((2018 * 0.1 + 2140.3 + 2189.65 * 2) / 3.1, result.PracticalAverageUnitPrice!.Value, 7);
        Assert.Empty(result.Warnings);
    }

    [Fact]
    public void Reads_names_and_every_lot_of_upscaled_popups()
    {
        AssertPopup("ame_glacee_upscaled", "me glacée du Chevalier de Glace", new(1, 2949989), new(10, 29377779));
        AssertPopup("culotte_missiz_upscaled", "Culotte de Missiz Frizz", new(1, 693989), new(10, 6949998));
        AssertPopup("masque_eternel_upscaled", "Masque cauchemardesque de l'Éternel Co...", new(1, 517998), new(10, 5429995), new(100, 49999999));
    }

    [Fact]
    public void Ignores_glyphs_read_on_the_item_icon()
    {
        Assert.Equal("Culotte de Missiz Frizz", AuctionParser.Parse(Repository.OcrFixture("culotte_missiz_native")).ItemName);
    }

    [Fact]
    public void Does_not_let_an_expensive_lot_of_1000_dominate_the_average()
    {
        LotOffer[] lots = [new(1, 1488), new(10, 14887), new(100, 145997), new(1000, 1613993)];

        Assert.Equal((1488 * 0.1 + 1488.7 + 1459.97 * 2) / 3.1, PracticalAverage.Of(lots)!.Value, 7);
    }

    [Fact]
    public void Reports_text_without_an_auction_table()
    {
        var result = AuctionParser.Parse(Repository.OcrFixture("birth"));

        Assert.Equal([AuctionWarning.TableNotFound], result.Warnings);
        Assert.False(result.IsClear);
    }

    private static void AssertPopup(string fixture, string nameEnd, params LotOffer[] lots)
    {
        var result = AuctionParser.Parse(Repository.OcrFixture(fixture));
        Assert.EndsWith(nameEnd, result.ItemName);
        Assert.Equal(lots, result.Lots);
        Assert.Empty(result.Warnings);
    }
}
