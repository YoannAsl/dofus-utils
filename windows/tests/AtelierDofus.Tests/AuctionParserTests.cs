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

    [Theory]
    [InlineData("3@66-73 288@102-123", 3288)]
    [InlineData("9@66-73 920@76-97", 9920)]
    [InlineData("34@80-94 28@99-113", 3428)]
    [InlineData("3@66-73 44Z@76-97 288@102-123", 344288)]
    public void A_price_with_a_lost_group_is_never_clear(string price, long read)
    {
        var result = Popup("27 948", "809 723", price, "65 956 132");

        Assert.Equal(read, result.Lots[2].TotalPrice);
        Assert.Contains(AuctionWarning.PriceDigitsMissing, result.Warnings);
        Assert.False(result.IsClear);
    }

    [Fact]
    public void A_price_on_the_same_line_as_its_button_is_read()
    {
        var result = Popup("27 948", "809 723", "3 442 288", "65 956 132 ACHETER");

        Assert.Equal([27948, 809723, 3442288, 65956132], result.Lots.Select(lot => lot.TotalPrice));
        Assert.True(result.IsClear);
    }

    [Fact]
    public void A_price_split_over_two_lines_is_put_back_together()
    {
        var result = Popup("27 948", "809 723", "3 442|288", "65 956 132");

        Assert.Equal(3442288, result.Lots[2].TotalPrice);
        Assert.True(result.IsClear);
    }

    [Fact]
    public void A_lot_whose_price_is_not_read_is_never_clear()
    {
        var result = Popup("27 948", "", "3 442 288", "65 956 132");

        Assert.Contains(AuctionWarning.PriceMissing, result.Warnings);
        Assert.False(result.IsClear);
    }

    private static AuctionReading Popup(params string[] prices)
    {
        var lines = new List<OcrLine> { Line(0, "Bois@24-60"), Line(24, "Niv.@24-50 1@55-60"), Line(150, "Lot@0-20"), Line(150, "Prix@212-236") };
        foreach (var (row, price) in prices.Index())
        {
            var y = 190 + row * 41;
            lines.Add(Line(y, $"{new[] { 1, 10, 100, 1000 }[row]}@14-40"));
            if (!price.EndsWith("ACHETER", StringComparison.Ordinal)) lines.Add(Line(y, "ACHETER@259-315"));
            lines.AddRange(price.Split('|', StringSplitOptions.RemoveEmptyEntries).Select((part, index) => Line(y, Placed(part, index == 0 && price.Contains('|') ? 26 : 0))));
        }
        return AuctionParser.Parse(new(lines));
    }

    private static string Placed(string text, int shift)
    {
        if (text.Contains('@')) return string.Join(' ', text.Split(' ').Select(word => $"{word.Split('@')[0]}@{int.Parse(word.Split('@')[1].Split('-')[0]) + 113}-{int.Parse(word.Split('-')[1]) + 113}"));
        var right = 236 - shift;
        var placed = new List<string>();
        foreach (var word in text.Split(' ').Where(word => word != "ACHETER").Reverse())
        {
            placed.Insert(0, $"{word}@{right - word.Length * 7}-{right}");
            right -= word.Length * 7 + 5;
        }
        return string.Join(' ', text.EndsWith("ACHETER", StringComparison.Ordinal) ? placed.Append("ACHETER@259-315") : placed);
    }

    private static OcrLine Line(double y, string words)
    {
        var placed = words.Split(' ').Select(word =>
        {
            var edges = word.Split('@')[1].Split('-').Select(double.Parse).ToArray();
            return new OcrWord(word.Split('@')[0], new(edges[0], y, edges[1] - edges[0], 10));
        }).ToList();
        return new(string.Join(' ', placed.Select(word => word.Text)), placed);
    }

    private static void AssertPopup(string fixture, string nameEnd, params LotOffer[] lots)
    {
        var result = AuctionParser.Parse(Repository.OcrFixture(fixture));
        Assert.EndsWith(nameEnd, result.ItemName);
        Assert.Equal(lots, result.Lots);
        Assert.Empty(result.Warnings);
    }
}
