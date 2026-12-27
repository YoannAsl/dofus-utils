using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using AtelierDofus.Core.Items;
using AtelierDofus.Core.Text;
using Xunit.Abstractions;

namespace AtelierDofus.Tests;

public sealed class ItemNameIndexTests(ITestOutputHelper output)
{
    private static readonly ItemNameIndex Names = new(
    [
        .. GameData.Runes.Select(rune => Item(rune.Id, rune.Name, 1)),
        .. GameData.BreedingFuels.Select(fuel => Item(fuel.Id, fuel.Name, 100)),
        Item(13164, "Sphénoïde du Kimbo", 160),
        Item(8675, "Relique du Kimbo", 160),
        Item(1, "Amulette de l'Œil Attentif", 50),
        Item(2, "Bouf'gomme Fraîcheur Lavande", 1),
        Item(3, "Clef du Belvédère d'Ilyzaelle", 200),
        Item(4, "Caleçon Blanc", 20),
        Item(5, "Corne Brûlée du Minotoror", 60),
        Item(6, "Tornade", 90),
        Item(7, "Tournade", 40),
        Item(8, "Cape du Bouftou Noir", 20),
        Item(9, "Cape du Bouftou Noir Royal", 60),
        Item(10, "Parchemin de sort niveau 2", 1),
        Item(11, "Parchemin de sort niveau 3", 1),
        Item(12, "Masque cauchemardesque de l'Éternel Conflit", 200),
        Item(13, "Boussole", 1),
        Item(14, "Boussole", 1),
        Item(15, "Coffre de guilde", 1) with { IsTradable = false },
        Item(16, "Fer", 1),
        Item(17, "Relique Ancienne du Dragon Cochon", 150),
        Item(18, "Relique Ancienne du Dragon Sage", 190),
    ]);

    [Theory]
    [InlineData("SphénoTde du Kimbo", 13164)]
    [InlineData("Sphénofde du Kimbo", 13164)]
    [InlineData("Sphénöide  du Kimbo", 13164)]
    [InlineData("Amulette de l'Cil Attentif", 1)]
    [InlineData("Amulette de I'ceil Attentif", 1)]
    [InlineData("Boufgomme Fraicheur Lavande", 2)]
    [InlineData("Bourgomme Fraîcheur Lavande", 2)]
    [InlineData("Clef du Belvédére d'llyzaelle", 3)]
    [InlineData("Caleson Blanc", 4)]
    [InlineData("Caleçon B1anc", 4)]
    [InlineData("Come Brülée du Minot0ror", 5)]
    [InlineData("Masque cauchemardesque de l'Éternel Co...", 12)]
    [InlineData("Masque cauchemardesque de l'Éternel Cq…", 12)]
    [InlineData("Masque cauchemardesque de l'Éternel", 12)]
    public void Recognizes_misread_and_cut_names(string read, int expected) => Assert.Equal(expected, Names.Recognize(read)?.Id);

    [Theory]
    [InlineData("Boussole")]
    [InlineData("Coffre de guilde")]
    [InlineData("Parchemin de sort niveau 8")]
    [InlineData("Parchemin de sort niveau")]
    [InlineData("Ter")]
    [InlineData("Relique Ancienne du Dragon…")]
    [InlineData("Objet jamais vu nulle part")]
    [InlineData("…")]
    [InlineData("")]
    public void Leaves_doubtful_names_to_the_user(string read) => Assert.Null(Names.Recognize(read));

    [Theory]
    [InlineData("Relique Ancienne du Dragon…", 190, 18)]
    [InlineData("Tornade", 90, 6)]
    [InlineData("Tornade", 40, null)]
    [InlineData("Cape du Bouftou Noir", 20, 8)]
    [InlineData("Cape du Bouftou Noir", 60, null)]
    [InlineData("SphénoTde du Kimbo", 12, null)]
    [InlineData("Sphénoïde du Kimbo", 12, 13164)]
    public void Uses_the_level_shown_to_tell_items_apart(string read, int level, int? expected) => Assert.Equal(expected, Names.Recognize(read, level)?.Id);

    [Theory]
    [InlineData("Fer")]
    [InlineData("  FÉR ")]
    public void A_name_typed_in_full_comes_before_the_names_that_start_with_it_then_the_others(string typed)
    {
        var index = new ItemNameIndex(
        [
            Item(1, "Bague d'Enfer", 200),
            Item(2, "Griffe de Fer", 150),
            Item(3, "Fermoir Usé", 20),
            Item(4, "Ferraille Bénie", 90),
            Item(5, "Fer", 1),
        ]);
        Assert.Equal([5, 4, 3, 1, 2], index.Search(typed, 8, _ => true).Select(item => item.Id));
        Assert.Equal([5], index.Search(typed, 1, _ => true).Select(item => item.Id));
    }

    [FullCatalogueFact]
    public void Every_tradable_name_of_the_whole_catalogue_comes_first_when_typed_in_full()
    {
        using var file = JsonDocument.Parse(File.ReadAllText(FullCatalogueFactAttribute.File!));
        var items = file.RootElement.GetProperty("Items").Deserialize<List<IndexedItem>>()!;
        var index = new ItemNameIndex(items);
        var names = items.Where(item => item.IsTradable && ItemNameIndex.KeyOf(item.Name).Length > 0).Select(item => item.Name).Distinct().ToList();
        var misplaced = names.AsParallel().Where(name => index.Search(name, 8, _ => true) is not [var first, ..] || ItemNameIndex.KeyOf(first.Name) != ItemNameIndex.KeyOf(name)).ToList();
        var watch = Stopwatch.StartNew();
        foreach (var typed in new[] { "e", "an", "fer", "anneau du bouftou" }) index.Search(typed, 8, _ => true);
        output.WriteLine($"{names.Count} names, {watch.ElapsedMilliseconds / 4} ms per search. Not first: {string.Join(", ", misplaced)}");
        Assert.Empty(misplaced);
    }

    [Fact]
    public void Suggests_the_closest_names_first()
    {
        Assert.Equal("Sphénoïde du Kimbo", Names.Closest("Sphxxoide du Kimb", 3)[0].Name);
        Assert.Contains(Names.Closest("bouftou", 8), item => item.Id == 8);
        Assert.Equal([17, 18], Names.Closest("Relique Ancienne du Dragon…", 2).Select(item => item.Id).Order());
    }

    [Fact]
    public void Simulated_misreadings_of_invented_near_twins_never_match_a_name_that_was_not_read()
    {
        var items = InventedNames.All.Select((name, index) => Item(index + 1, name, 1)).ToList();
        foreach (var (damage, tally) in SimulateAll(new(items), items))
        {
            Assert.InRange(tally.WrongShare, 0, damage.Errors < 2 ? 0 : 0.015);
            Assert.InRange(tally.RecognizedShare, damage.LeastRecognized * 0.8, 1);
        }
    }

    [FullCatalogueFact]
    public void Simulated_misreadings_of_the_whole_catalogue_rarely_match_a_wrong_item()
    {
        using var file = JsonDocument.Parse(File.ReadAllText(FullCatalogueFactAttribute.File!));
        var items = file.RootElement.GetProperty("Items").Deserialize<List<IndexedItem>>()!;
        foreach (var (damage, tally) in SimulateAll(new(items), [.. items.Where(item => item.IsTradable)]))
        {
            Assert.InRange(tally.WrongShare + tally.ReadAsAnotherNameShare, 0, damage.MostWrong);
            Assert.InRange(tally.RecognizedShare, damage.LeastRecognized, 1);
        }
    }

    private List<(OcrDamage Damage, Tally Tally)> SimulateAll(ItemNameIndex index, List<IndexedItem> items)
    {
        var elapsed = Stopwatch.StartNew();
        var results = OcrDamage.All.Select(damage => (damage, Simulate(index, items, damage))).ToList();
        foreach (var (damage, tally) in results) output.WriteLine($"{damage.Name}: {tally}");
        output.WriteLine($"{elapsed.Elapsed.TotalSeconds:F0} s");
        return results;
    }

    private static Tally Simulate(ItemNameIndex index, List<IndexedItem> items, OcrDamage damage)
    {
        int recognized = 0, reviewed = 0, wrong = 0, readAsAnotherName = 0;
        Parallel.ForEach(items, new() { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount * 5 / 8) }, item =>
        {
            if (damage.Apply(item.Name, new Random(item.Id)) is not { } read) return;
            var found = index.Recognize(read);
            if (found is null) Interlocked.Increment(ref reviewed);
            else if (ItemNameIndex.KeyOf(found.Name) == ItemNameIndex.KeyOf(item.Name)) Interlocked.Increment(ref recognized);
            else if (ItemNameIndex.KeyOf(found.Name) == ItemNameIndex.KeyOf(read)) Interlocked.Increment(ref readAsAnotherName);
            else Interlocked.Increment(ref wrong);
        });
        return new(recognized, reviewed, wrong, readAsAnotherName);
    }

    private static IndexedItem Item(int id, string name, int level) => new(id, name, level, null, false, true);

    private sealed record Tally(int Recognized, int Reviewed, int Wrong, int ReadAsAnotherName)
    {
        private double Total => Math.Max(1, Recognized + Reviewed + Wrong + ReadAsAnotherName);

        public double RecognizedShare => Recognized / Total;
        public double WrongShare => Wrong / Total;
        public double ReadAsAnotherNameShare => ReadAsAnotherName / Total;

        public override string ToString() => $"{Total} noms, reconnus {RecognizedShare:P2}, à vérifier {Reviewed / Total:P2}, faux {WrongShare:P3} ({Wrong}), lus exactement comme un autre nom {ReadAsAnotherName}";
    }
}

public sealed class FullCatalogueFactAttribute : FactAttribute
{
    public FullCatalogueFactAttribute()
    {
        if (!System.IO.File.Exists(File)) Skip = "Mesure locale sur la vraie liste d’objets : ATELIER_CATALOGUE doit donner le chemin du catalogue-objets.json téléchargé par l’application.";
    }

    public static string? File => Environment.GetEnvironmentVariable("ATELIER_CATALOGUE");
}

internal sealed record OcrDamage(string Name, int Errors, double MostWrong, double LeastRecognized, Func<string, Random, string?> Apply)
{
    private const string Letters = "abcdefghijklmnopqrstuvwxyz";
    private const int ShortestCutName = 25;

    private static readonly (string Printed, string Read)[] LookAlikes =
        [("rn", "m"), ("m", "rn"), ("ï", "T"), ("î", "t"), ("ç", "g"), ("œ", "c"), ("l", "I"), ("i", "l"), ("e", "c"), ("o", "0"), ("u", "ii"), ("h", "b"), ("n", "r")];

    public static IReadOnlyList<OcrDamage> All { get; } =
    [
        new("lecture exacte", 0, 0, 0.95, (name, _) => name),
        new("accents perdus", 0, 0, 0.95, (name, _) => GameText.Normalize(name)),
        new("lettre accentuée mal lue", 1, 0.001, 0.85, MisreadAccent),
        new("une confusion courante", 1, 0.001, 0.8, Confuse),
        new("un caractère au hasard", 1, 0.001, 0.85, Damage),
        new("deux confusions courantes", 2, 0.001, 0.6, (name, random) => Confuse(Confuse(name, random), random)),
        new("deux caractères au hasard", 2, 0.001, 0.6, (name, random) => Damage(Damage(name, random), random)),
        new("nom coupé", 0, 0.001, 0, (name, random) => Cut(name, random) is { } cut ? $"{cut}…" : null),
        new("nom coupé et un caractère au hasard", 1, 0.001, 0, (name, random) => Cut(name, random) is { } cut ? $"{Damage(cut, random)}…" : null),
        new("nom coupé dont le « … » est perdu", 0, 0.02, 0, Cut),
    ];

    private static string? MisreadAccent(string name, Random random)
    {
        var accented = Enumerable.Range(0, name.Length).Where(index => name[index] > 127 && char.IsLetter(name[index])).ToList();
        return accented.Count == 0 ? null : Replace(name, accented[random.Next(accented.Count)], Letters[random.Next(Letters.Length)]);
    }

    private static string Confuse(string name, Random random)
    {
        var possible = LookAlikes.Where(pair => name.Contains(pair.Printed, StringComparison.Ordinal)).ToList();
        if (possible.Count == 0) return Damage(name, random);
        var (printed, read) = possible[random.Next(possible.Count)];
        var start = name.IndexOf(printed, StringComparison.Ordinal);
        return name[..start] + read + name[(start + printed.Length)..];
    }

    private static string Damage(string name, Random random)
    {
        var letters = Enumerable.Range(0, name.Length).Where(index => char.IsLetter(name[index])).ToList();
        if (letters.Count == 0) return name;
        var position = letters[random.Next(letters.Count)];
        var letter = Letters[random.Next(Letters.Length)];
        return random.Next(4) switch
        {
            0 => name.Remove(position, 1),
            1 => name.Insert(position, $"{letter}"),
            _ => Replace(name, position, letter),
        };
    }

    private static string? Cut(string name, Random random) =>
        name.Length < ShortestCutName ? null : name[..(int)(name.Length * (0.6 + random.NextDouble() * 0.35))].TrimEnd();

    private static string Replace(string name, int position, char letter) => $"{name[..position]}{letter}{name[(position + 1)..]}";
}

public sealed class ItemCatalogueTests : IDisposable
{
    private readonly TemporaryData data = new();
    private readonly FakeDofusDb dofusDb = new([.. Enumerable.Range(1, 120).Select(id => (id, $"objet {id}", $"Objet {id}"))]);

    public ItemCatalogueTests() => Directory.CreateDirectory(data.Directory.Path);

    public void Dispose() => data.Dispose();

    [Fact]
    public async Task Downloads_every_page_once_and_works_offline_afterwards()
    {
        Assert.True(await Catalogue().RefreshAsync());

        dofusDb.IsOffline = true;
        var reopened = Catalogue();
        reopened.LoadFromDisk();
        Assert.Equal(120, reopened.Names?.Recognize("Objet 120")?.Id);
        await Assert.ThrowsAsync<HttpRequestException>(() => reopened.RefreshAsync());
        Assert.NotNull(reopened.Names);
    }

    [Fact]
    public async Task Downloads_again_only_when_the_game_version_changes()
    {
        var catalogue = Catalogue();
        await catalogue.RefreshAsync();

        Assert.False(await catalogue.RefreshAsync());
        dofusDb.GameVersion = "3.9.0.0";
        Assert.True(await catalogue.RefreshAsync());
    }

    [Fact]
    public async Task An_interrupted_download_leaves_nothing_behind()
    {
        dofusDb.FailsAfter = 3;
        var catalogue = Catalogue();

        await Assert.ThrowsAsync<HttpRequestException>(() => catalogue.RefreshAsync());
        Assert.Null(catalogue.Names);
        Assert.False(File.Exists(data.Directory.CatalogueFile));
    }

    [Fact]
    public void Ignores_a_damaged_file()
    {
        File.WriteAllText(data.Directory.CatalogueFile, "{");
        var catalogue = Catalogue();
        catalogue.LoadFromDisk();

        Assert.Null(catalogue.Names);
    }

    private ItemCatalogue Catalogue() => new(dofusDb.Client(), data.Directory.CatalogueFile);
}
