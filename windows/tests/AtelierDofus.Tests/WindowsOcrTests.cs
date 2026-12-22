using AtelierDofus.App.Platform;
using AtelierDofus.Core.Breeding;
using AtelierDofus.Core.Capture;
using AtelierDofus.Core.Imaging;
using AtelierDofus.Core.Items;
using AtelierDofus.Core.Ocr;
using AtelierDofus.Core.Text;

namespace AtelierDofus.Tests;

public class WindowsOcrTests
{
    private static readonly PaintedPopup Tree = new("Bois de Frêne", "Niv. 1 • Bois", "35", ("1", "43"), ("10", "979"), ("100", "2 397"), ("1000", "26 190"));

    private readonly UpscalingTextReader reader = new(new WindowsTextRecognizer());

    [Theory]
    [InlineData(2560, 1440, 1900, 700)]
    [InlineData(1920, 1080, 120, 80)]
    [InlineData(430, 395, 0, 0)]
    public async Task Reads_a_popup_anywhere_on_the_screen(int width, int height, int x, int y)
    {
        var found = await AuctionPopup.FindInAsync(reader, PopupPainter.Paint(width, height, Tree, x, y));

        Assert.NotNull(found);
        Assert.Equal("bois de frene", GameText.Normalize(found.Reading.ItemName));
        Assert.Equal([new(1, 43), new(10, 979), new(100, 2397), new(1000, 26190)], found.Reading.Lots);
        Assert.True(found.Reading.IsClear);
    }

    [Theory]
    [InlineData("Sphénoïde du Kimbo")]
    [InlineData("Amulette de l'Œil Attentif")]
    [InlineData("Caleçon Fourré du Glutin")]
    [InlineData("Boîte de Bouataklône")]
    [InlineData("Haïku du Kharnozor")]
    public async Task Reads_french_letters(string name)
    {
        var found = await AuctionPopup.FindInAsync(reader, PopupPainter.Paint(1280, 720, Tree with { Name = name, Level = "Niv. 160 • Os" }, 300, 200));

        Assert.Equal(ItemNameIndex.KeyOf(name), ItemNameIndex.KeyOf(found?.Reading.ItemName ?? ""));
        Assert.Equal(160, found?.Reading.Level);
        Assert.Contains("ACHETER", found?.Reading.RawText);
    }

    [Fact]
    public async Task Finds_nothing_on_a_screen_without_a_popup()
    {
        Assert.Null(await AuctionPopup.FindInAsync(reader, PopupPainter.Paint(1280, 720, null)));
    }

    [Fact]
    public async Task Reads_the_names_of_a_stable()
    {
        (string Name, int Generation)[] mounts = [("MPOPOSAUVSAUV", 5), ("FORORSAUVSAUV", 5), ("MEMPOPOPOEMEM", 6), ("FAMDOAMAMDODO", 2), ("MTUTUORPOEBOR", 7), ("FINIVINIVINIV", 4), ("MIVIVPUPUINIV", 9)];
        var family = MountFamily.Dragodinde;
        var readable = mounts.Where(mount => MountNames.Parse(mount.Name, family) is not null).ToArray();

        var capture = await StableCapture.ReadAsync(reader, PopupPainter.PaintStable(460, 340, readable), family);

        Assert.Equal(readable.Select(mount => mount.Name), capture.Names);
        Assert.Empty(capture.Unreadable);
    }

    [Theory]
    [InlineData("birth_card.png")]
    [InlineData("game_birth_card.png")]
    [InlineData("twin_birth_card.png")]
    public async Task Reads_real_game_screenshots(string file)
    {
        var image = ImageConversion.FromFile(Repository.ServerFixture(file));
        var document = await reader.ReadAsync(image, image.Bounds, 3);

        Assert.Contains(document.Lines, line => GameText.NormalizeOcr(line.Text).Contains("vous avez", StringComparison.Ordinal));
        Assert.All(document.Lines, line => Assert.True(line.Box.Right <= image.Width + 1 && line.Box.Bottom <= image.Height + 1));
    }

    [Fact]
    public async Task Watches_a_popup_open_and_change_with_the_real_ocr()
    {
        var clock = new ManualClock(DateTimeOffset.UnixEpoch);
        var watcher = new AuctionWatcher(reader, clock);
        var closed = PopupPainter.Paint(1920, 1080, null);
        var cheaper = PopupPainter.Paint(1920, 1080, Tree with { Lots = [.. Tree.Lots[..3], ("1000", "25 190")] }, 700, 300);
        var open = PopupPainter.Paint(1920, 1080, Tree, 700, 300);

        async Task<AuctionReading?> WatchAsync(PixelImage frame)
        {
            AuctionReading? read = null;
            for (var tick = 0; tick < 4; tick++)
            {
                clock.Advance(TimeSpan.FromMilliseconds(400));
                read = (await watcher.ObserveAsync(frame) as WatchEvent.PopupRead)?.Reading ?? read;
            }
            return read;
        }

        Assert.Null(await WatchAsync(closed));
        Assert.Equal(26190, (await WatchAsync(open))?.Lots[^1].TotalPrice);
        Assert.Equal(25190, (await WatchAsync(cheaper))?.Lots[^1].TotalPrice);
    }
}
