using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using AtelierDofus.Core.Items;

namespace AtelierDofus.Tests;

public class ItemMatchingTests
{
    private readonly FakeDofusDb dofusDb = new(
        (26037, "masque cauchemardesque de l'eternel conflit", "Masque cauchemardesque de l'Éternel Conflit"),
        (32256, "ame glacee du chevalier de glace", "Âme glacée du Chevalier de Glace"));

    [Theory]
    [InlineData("Gigantesque Philtre d'Expérience de", 33404)]
    [InlineData("Gigantesque Philtre d'Amour", 33401)]
    [InlineData("Gigantesque Philtre de", null)]
    public async Task Matches_breeding_fuels_without_the_catalogue(string name, int? expected)
    {
        Assert.Equal(expected, await FindAsync(name));
        Assert.Equal(0, dofusDb.Requests);
    }

    [Theory]
    [InlineData("Masque cauchemardesque de l'Éternel Co...", 26037)]
    [InlineData("Masque cauchemardesque de l'Éternel Cq…", 26037)]
    [InlineData("Masque cauchemardesque de l'Éternel", 26037)]
    [InlineData("Arne glacée du Chevalier de Glace", 32256)]
    public async Task Matches_names_the_game_cut_or_the_ocr_misread(string name, int expected)
    {
        Assert.Equal(expected, await FindAsync(name));
    }

    [Fact]
    public async Task Asks_the_catalogue_once_for_a_name_read_again()
    {
        var matcher = Matcher();
        await matcher.RecognizeAsync("Âme glacée du Chevalier de Glace");
        var requests = dofusDb.Requests;
        await matcher.RecognizeAsync("Âme glacée du Chevalier de Glace");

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
    [InlineData("runes")]
    [InlineData("transcendenceRunes")]
    [InlineData("breedingFuels")]
    public void Embedded_game_data_matches_the_lists_of_the_last_site(string list)
    {
        var site = JsonNode.Parse(Repository.ReadText("windows", "tests", "AtelierDofus.Tests", "Fixtures", "site-lists.json"))![list]!.AsArray().Select(entry => (entry!.Read<int>("id"), entry!.Read<string>("name")));
        var app = list switch
        {
            "runes" => GameData.Runes.Select(rune => (rune.Id, rune.Name)),
            "transcendenceRunes" => GameData.TranscendenceRunes.Select(rune => (rune.Id, rune.Name)),
            _ => GameData.BreedingFuels.Select(fuel => (fuel.Id, fuel.Name)),
        };

        Assert.Equal(site, app);
    }

    private async Task<int?> FindAsync(string name) => (await Matcher().RecognizeAsync(name))?.Id;

    private MarketItemMatcher Matcher() => new(dofusDb.Client(), new(dofusDb.Client(), "absent.json"));
}
