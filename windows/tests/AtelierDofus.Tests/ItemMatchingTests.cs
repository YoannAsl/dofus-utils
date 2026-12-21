using System.Text.RegularExpressions;
using AtelierDofus.Core.Items;

namespace AtelierDofus.Tests;

public class ItemMatchingTests
{
    private readonly FakeDofusDb dofusDb = new(
        (26037, "masque cauchemardesque de l'eternel conflit", "Masque cauchemardesque de l'Éternel Conflit"),
        (32256, "ame glacee du chevalier de glace", "Âme glacée du Chevalier de Glace"));

    [Theory]
    [InlineData("Gigantesque Philtre d'Expérience de", new[] { 33404 })]
    [InlineData("Gigantesque Philtre d'Amour", new[] { 33401 })]
    [InlineData("Gigantesque Philtre de", new[] { 33399, 33400, 33403 })]
    public async Task Matches_breeding_fuels_without_the_catalogue(string name, int[] expected)
    {
        Assert.Equal(expected, (await FindAsync(name)).Order());
        Assert.Equal(0, dofusDb.Requests);
    }

    [Theory]
    [InlineData("Masque cauchemardesque de l'Éternel Co...", 26037)]
    [InlineData("Masque cauchemardesque de l'Éternel Cq…", 26037)]
    [InlineData("Masque cauchemardesque de l'Éternel", 26037)]
    [InlineData("Arne glacée du Chevalier de Glace", 32256)]
    public async Task Matches_names_the_game_cut_or_the_ocr_misread(string name, int expected)
    {
        Assert.Equal([expected], await FindAsync(name));
    }

    [Fact]
    public async Task Asks_the_catalogue_once_for_a_name_read_again()
    {
        var matcher = new MarketItemMatcher(dofusDb.Client());
        await matcher.FindAsync("Âme glacée du Chevalier de Glace");
        var requests = dofusDb.Requests;
        await matcher.FindAsync("Âme glacée du Chevalier de Glace");

        Assert.Equal(requests, dofusDb.Requests);
    }

    [Theory]
    [InlineData("Cil de verre", "oeil-de-verre")]
    [InlineData("Cil de verre", "œil de verre")]
    [InlineData("Gil", "oeil")]
    [InlineData("Cape de verre", "cape-de-verre")]
    public void Reads_a_leading_c_or_g_as_the_ligature_windows_ocr_misses(string read, string slug)
    {
        Assert.Matches(new Regex($"^{NamePatterns.Misread(read)}$"), slug);
    }

    [Fact]
    public void Matches_rune_names_read_by_ocr()
    {
        Assert.Equal("Rune Pa Fo", GameData.FindRuneByOcrName("Rune  Pa-Fo")?.Name);
        Assert.Null(GameData.FindRuneByOcrName("Gelano"));
    }

    [Theory]
    [InlineData("runes.ts")]
    [InlineData("transcendence-runes.ts")]
    [InlineData("breeding.ts")]
    public void Embedded_game_data_matches_the_web_app(string file)
    {
        var web = Regex.Matches(Repository.ReadText("front", "src", "data", file), """["\s]id"?: (\d+),\s*"?name"?: "([^"]+)""").Select(match => (int.Parse(match.Groups[1].Value), match.Groups[2].Value));
        var windows = file switch
        {
            "runes.ts" => GameData.Runes.Select(rune => (rune.Id, rune.Name)),
            "transcendence-runes.ts" => GameData.TranscendenceRunes.Select(rune => (rune.Id, rune.Name)),
            _ => GameData.BreedingFuels.Select(fuel => (fuel.Id, fuel.Name)),
        };

        Assert.Equal(web, windows);
    }

    private async Task<IEnumerable<int>> FindAsync(string name) => (await new MarketItemMatcher(dofusDb.Client()).FindAsync(name)).Select(item => item.Id);
}
