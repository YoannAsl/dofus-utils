using System.IO;
using System.Net.Http;
using AtelierDofus.App.Platform;
using AtelierDofus.Core.Inventories;

namespace AtelierDofus.Tests;

public sealed class InventoryTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 25, 18, 0, 0, TimeSpan.Zero);
    private static readonly int[] TopQuantities = [2, 1, 1, 1, 1, 1, 9, 6, 12, 68, 8, 12, 24, 8, 22, 16, 2, 2, 18, 2, 23, 14, 14, 10, 100, 15, 13, 2, 12, 15, 2, 12, 1, 1, 2, 1, 12, 1, 1, 1, 4, 6, 3, 1, 1];
    private static readonly int[] BottomQuantities = [15, 13, 2, 12, 15, 2, 12, 1, 1, 2, 1, 12, 1, 1, 1, 4, 6, 3, 1, 1, 1, 1, 20, 6, 1, 1, 1, 1, 1, 2, 4, 2, 1, 1, 1, 1, 1, 1, 5755, 1987];
    private static readonly int[] BankQuantities = [4119, 3295, 2634, 2623, 2493, 2467, 2107, 1503, 1296, 1262, 1087, 1070, 1063, 976, 936, 934, 901, 889, 885, 836, 787, 786, 782, 781, 767, 757, 740, 737, 724, 704, 694, 677, 655, 642, 640, 640, 639, 639, 637, 637, 636, 634, 628, 622, 593];
    private const int SharedCells = 20;
    private const int StapesPlace = 36;

    private readonly TemporaryData data = new();
    private readonly InventoryScreen screen = new();

    private string Folder => data.Directory.CharacterItemsFolder;

    public void Dispose() => data.Dispose();

    [Theory]
    [InlineData("inventory_top.png", nameof(TopQuantities), 30)]
    [InlineData("inventory_bottom.png", nameof(BottomQuantities), 30)]
    [InlineData("bank_by_quantity.png", nameof(BankQuantities), 30)]
    public async Task A_quantity_is_right_or_not_read(string picture, string expected, int leastRead)
    {
        var quantities = expected switch { nameof(TopQuantities) => TopQuantities, nameof(BottomQuantities) => BottomQuantities, _ => BankQuantities };
        var read = await CellsOfAsync(picture);
        Assert.Equal(quantities.Length, read.Count);
        Assert.All(quantities.Zip(read), cell => Assert.True(cell.Second.Quantity is null || cell.Second.Quantity == cell.First, $"{cell.First} was read {cell.Second.Quantity}"));
        Assert.True(read.Count(cell => cell.Quantity is not null) >= leastRead);
    }

    [Fact]
    public async Task A_cut_row_and_a_covered_cell_are_not_kept()
    {
        var sight = await screen.SightOfAsync(screen.Frame("inventory_top.png", cutAt: 8 * InventoryScreen.CellPitch + 40, box: new(80, 90, 130, 50)), Now);
        Assert.Equal(40, sight!.Cells.Count);
        Assert.Equal([6, 7], sight.Cells.Index().Where(cell => cell.Item is null).Select(cell => cell.Index));
    }

    [Theory]
    [InlineData("inventory_top.png", "inventory_bottom.png")]
    [InlineData("inventory_bottom.png", "inventory_top.png")]
    public async Task Two_scrolled_views_join_without_duplicates(params string[] pictures)
    {
        var list = new ItemList(ItemPlace.Inventory, 3, []);
        foreach (var picture in pictures) list.Note(await SightAsync(picture), Now);
        int[] expected = [.. TopQuantities, .. BottomQuantities.Skip(SharedCells)];
        Assert.Equal(expected.Length, list.Items.Count);
        Assert.All(expected.Zip(list.Items), item => Assert.True(item.Second.Quantity is null || item.Second.Quantity == item.First));
    }

    [Fact]
    public async Task A_filtered_view_updates_what_it_shows_and_forgets_nothing()
    {
        var list = new ItemList(ItemPlace.Inventory, 3, []);
        list.Note(await SightAsync("inventory_top.png"), Now);
        screen.Sort = "Trier par quantité";
        var filtered = await SightAsync("inventory_bottom.png", Now.AddHours(1));
        Assert.False(filtered.ShowsWholeTab);
        list.Note(filtered, Now.AddHours(1));
        Assert.Equal(TopQuantities.Length + BottomQuantities.Length - SharedCells, list.Items.Count);
        Assert.Equal(BottomQuantities.Length, list.Items.Count(item => item.SeenAt == Now.AddHours(1)));
    }

    [Fact]
    public async Task A_later_visit_forgets_what_left_the_rows_it_shows_and_keeps_the_time_of_the_rest()
    {
        var cells = await CellsOfAsync("bank_by_quantity.png");
        var list = new ItemList(ItemPlace.Bank, 0, []);
        list.Note(Sight([.. cells], Now), Now);
        var later = Now.AddDays(1);
        list.Note(Sight([.. cells.Take(5), .. cells.Skip(6).Take(14)], later), later);
        Assert.Equal(cells.Count - 1, list.Items.Count);
        Assert.DoesNotContain(list.Items, item => item.Picture.ShowsSameIconAs(cells[5].Picture));
        Assert.Equal((19, 25), (list.Items.Count(item => item.SeenAt == later), list.Items.Count(item => item.SeenAt == Now)));
    }

    [Fact]
    public async Task Each_character_keeps_its_own_readings_with_their_time()
    {
        var archive = new CharacterItemsArchive(Folder);
        var recorder = new CharacterItemsRecorder(new(screen), archive, TimeSpan.Zero);
        var frame = screen.Frame("inventory_top.png");
        foreach (var look in new[] { 0, 1 }) await recorder.ObserveAsync("Alba", frame, Now.AddSeconds(look));
        screen.Title = "Banque";
        frame = screen.Frame("bank_by_quantity.png");
        foreach (var look in new[] { 60, 61 }) await recorder.ObserveAsync("Brune", frame, Now.AddSeconds(look));
        recorder.Leave();

        var (alba, brune) = (archive.Load("Alba"), archive.Load("Brune"));
        Assert.Equal((Now.AddSeconds(1), null), (alba.LastSeen(ItemPlace.Inventory), alba.LastSeen(ItemPlace.Bank)));
        Assert.Equal((null, Now.AddSeconds(61)), (brune.LastSeen(ItemPlace.Inventory), brune.LastSeen(ItemPlace.Bank)));
        Assert.Equal(BankQuantities.Length, Assert.Single(brune.Lists).Items.Count);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(40)]
    [InlineData(20_000)]
    public async Task A_damaged_file_only_loses_its_own_readings(int keptBytes)
    {
        var archive = new CharacterItemsArchive(Folder);
        Assert.Empty(archive.LoadAll());
        archive.Save(await ReadingsAsync("Alba", "inventory_top.png"));
        var file = Directory.GetFiles(Folder).Single();
        File.WriteAllBytes(file, File.ReadAllBytes(file)[..keptBytes]);
        archive.Save(await ReadingsAsync("Brune", "inventory_bottom.png"));

        Assert.Equal("Brune", Assert.Single(archive.LoadAll()).Character);
        Assert.Empty(archive.Load("Alba").Lists);
        File.WriteAllBytes(file, [.. Enumerable.Range(0, 500).Select(number => (byte)(number * 31))]);
        Assert.Single(archive.LoadAll());
    }

    [Fact]
    public async Task The_wanted_item_is_found_where_it_was_seen()
    {
        var found = Assert.Single(ItemSearch.Find(InventoryScreen.Icon("stapes_icon.png"), [await ReadingsAsync("Alba", "inventory_top.png"), await ReadingsAsync("Brune", "bank_by_quantity.png")]));
        Assert.Equal(("Alba", ItemPlace.Inventory, true, Now), (found.Character, found.Place, found.IsSure, found.Item.SeenAt));
        Assert.True((await CellsOfAsync("inventory_top.png"))[StapesPlace].Picture.ShowsSameIconAs(found.Item.Picture));
    }

    [Fact]
    public async Task The_same_shape_in_another_tint_is_uncertain()
    {
        var pixels = (byte[])(await CellsOfAsync("inventory_top.png"))[StapesPlace].Picture.Pixels.Clone();
        for (var blue = 0; blue < pixels.Length; blue += 3) pixels[blue] = (byte)Math.Max(pixels[blue] * 0.6, Math.Min(pixels[blue], (byte)67));
        var list = new ItemList(ItemPlace.Bank, 0, [new(new(pixels), 5, Now)]);
        Assert.False(Assert.Single(ItemSearch.Find(InventoryScreen.Icon("stapes_icon.png"), [new("Alba", [list])])).IsSure);
    }

    [Fact]
    public async Task An_icon_is_downloaded_once()
    {
        var dofusDb = new FakeDofusDb { Icon = File.ReadAllBytes(InventoryScreen.Fixture("stapes_icon.png")) };
        ItemIconStore Store() => new(dofusDb.Client(), data.Directory.IconsFolder, ImageConversion.WithTransparency);
        Assert.NotNull(await Store().GetAsync(40));
        dofusDb.IsOffline = true;
        Assert.NotNull(await Store().GetAsync(40));
        Assert.Equal(1, dofusDb.Requests);
        await Assert.ThrowsAsync<HttpRequestException>(() => Store().GetAsync(41));
    }

    private static ItemListSight Sight(IReadOnlyList<SeenCell?> cells, DateTimeOffset openedAt) => new(ItemPlace.Bank, 0, ShowsWholeTab: true, StartsTheList: true, EndsTheList: false, cells, openedAt);

    private async Task<ItemListSight> SightAsync(string picture, DateTimeOffset? now = null) => (await screen.SightOfAsync(screen.Frame(picture), now ?? Now))!;

    private async Task<IReadOnlyList<SeenCell>> CellsOfAsync(string picture) => [.. (await SightAsync(picture)).Cells.Select(cell => cell!)];

    private async Task<CharacterItems> ReadingsAsync(string character, string picture)
    {
        var items = new CharacterItems(character, []);
        items.Note(await SightAsync(picture), Now);
        return items;
    }
}
