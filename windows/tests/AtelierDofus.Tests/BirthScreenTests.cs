using AtelierDofus.App.Platform;
using AtelierDofus.Core.Breeding;
using AtelierDofus.Core.Capture;
using AtelierDofus.Core.Imaging;
using AtelierDofus.Core.Ocr;
using AtelierDofus.Core.Text;

namespace AtelierDofus.Tests;

public class BirthScreenTests
{
    private const uint Night = 0xFF141832;

    [Fact]
    public void Reads_the_baby_and_both_parents()
    {
        var frame = Framed("birth_card.png", 3258, 1806, 2100, 440);

        var birth = Assert.Single(BirthScreen.Read(Repository.OcrFixture("birth"), frame));

        Assert.Equal(("Roux", 3, Sex.Female), (birth.Child, birth.Generation, birth.Sex));
        Assert.Equal("pourpre et orchidee", GameText.Normalize(birth.LeftParent));
        Assert.StartsWith("pourpre", GameText.Normalize(birth.RightParent));
    }

    [Fact]
    public void Reads_a_card_from_the_game()
    {
        var birth = Assert.Single(BirthScreen.Read(Repository.OcrFixture("game_birth").ToSource(3, 0, 0), Card("game_birth_card.png")));

        AssertEmeraldAndPurple(birth, Sex.Male);
    }

    [Fact]
    public void Reads_twins_as_two_babies()
    {
        var births = BirthScreen.Read(Repository.OcrFixture("twin_birth").ToSource(3, 0, 0), Card("twin_birth_card.png"));

        Assert.Equal(2, births.Count);
        Assert.All(births, birth => AssertEmeraldAndPurple(birth, Sex.Female));
    }

    [Theory]
    [InlineData("game_birth_card.png", 2000, 1100, 1)]
    [InlineData("game_birth_card.png", 1920, 1080, 1)]
    [InlineData("twin_birth_card.png", 2560, 1440, 2)]
    public async Task Reads_a_game_window_with_windows_ocr(string card, int width, int height, int babies)
    {
        var births = await new BirthWatcher(new UpscalingTextReader(new WindowsTextRecognizer())).ObserveAsync(Framed(card, width, height, 750, 330));

        Assert.Equal(babies, births.Count);
        Assert.All(births, birth => AssertEmeraldAndPurple(birth, babies == 1 ? Sex.Male : Sex.Female));
    }

    [Theory]
    [InlineData("GEN.6", true)]
    [InlineData("GENS", true)]
    [InlineData("CEN. 1", true)]
    [InlineData("CCN. 1", true)]
    [InlineData("GEN.", true)]
    [InlineData("Gen 3", true)]
    [InlineData("Pourpre", false)]
    [InlineData("Émeraude et", false)]
    [InlineData("Roux", false)]
    [InlineData("Gensane", false)]
    public void Recognises_misread_generation_labels(string text, bool expected) => Assert.Equal(expected, BirthScreen.IsGenerationLabel(text));

    [Fact]
    public async Task Counts_each_card_once()
    {
        var screen = new ScreenByHand();
        var watcher = new BirthWatcher(screen);

        var first = Assert.Single(await watcher.ObserveAsync(screen.Shows(Repository.OcrFixture("birth"), shade: 0)));
        Assert.Empty(await watcher.ObserveAsync(screen.Shows(Repository.OcrFixture("birth"), shade: 40)));
        Assert.Empty(await watcher.ObserveAsync(screen.Shows(OcrDocument.Empty, shade: 80)));
        var second = Assert.Single(await watcher.ObserveAsync(screen.Shows(Repository.OcrFixture("birth"), shade: 120)));

        Assert.Equal((Sex.Female, "Roux"), (first.Sex, second.Child));
        Assert.NotEqual(first.Card, second.Card);
        Assert.NotEqual(first.Litter, second.Litter);
    }

    [Fact]
    public async Task A_late_sex_reading_keeps_the_card()
    {
        var screen = new ScreenByHand();
        var watcher = new BirthWatcher(screen);

        var unread = Assert.Single(await watcher.ObserveAsync(screen.Shows(Repository.OcrFixture("birth"), shade: 0, hidesIcons: true)));
        var read = Assert.Single(await watcher.ObserveAsync(screen.Shows(Repository.OcrFixture("birth"), shade: 40)));

        Assert.Equal((null, Sex.Female), (unread.Sex, read.Sex));
        Assert.Equal((unread.Card, unread.Litter), (read.Card, read.Litter));
    }

    [Fact]
    public async Task An_unchanged_screen_is_not_read_again()
    {
        var screen = new ScreenByHand();
        var watcher = new BirthWatcher(screen);
        var frame = screen.Shows(OcrDocument.Empty, shade: 0);
        await watcher.ObserveAsync(frame);
        await watcher.ObserveAsync(frame);
        Assert.Equal(1, screen.Reads);

        watcher.LoseSight();
        await watcher.ObserveAsync(frame);
        Assert.Equal(2, screen.Reads);
    }

    private static void AssertEmeraldAndPurple(BirthSighting birth, Sex sex)
    {
        Assert.Equal(("emeraude et pourpre", 6, "pourpre", "emeraude"), (GameText.Normalize(birth.Child), birth.Generation, GameText.Normalize(birth.LeftParent), GameText.Normalize(birth.RightParent)));
        Assert.Equal((sex, ParentSide.Left), (birth.Sex, birth.Father));
    }

    private static PixelImage Card(string file) => ImageConversion.FromFile(Repository.ServerFixture(file));

    private static PixelImage Framed(string file, int width, int height, int left, int top)
    {
        var frame = Filled(width, height);
        Paste(Card(file), frame, left, top);
        return frame;
    }

    private static PixelImage Filled(int width, int height)
    {
        var frame = new PixelImage(width, height);
        System.Runtime.InteropServices.MemoryMarshal.Cast<byte, uint>(frame.Bgra.AsSpan()).Fill(Night);
        return frame;
    }

    private static void Paste(PixelImage image, PixelImage frame, int left, int top)
    {
        for (var y = 0; y < image.Height && top + y < frame.Height; y++)
        {
            var width = Math.Min(image.Stride, frame.Stride - left * PixelImage.BytesPerPixel);
            image.Bgra.AsSpan(y * image.Stride, width).CopyTo(frame.Bgra.AsSpan((top + y) * frame.Stride + left * PixelImage.BytesPerPixel));
        }
    }

    private sealed class ScreenByHand : IScreenTextReader
    {
        private OcrDocument document = OcrDocument.Empty;

        public int Reads { get; private set; }

        public PixelImage Shows(OcrDocument text, byte shade, bool hidesIcons = false)
        {
            document = text;
            var frame = hidesIcons ? Filled(3258, 1806) : Framed("birth_card.png", 3258, 1806, 2100, 440);
            for (var y = 0; y < 600; y++) frame.Bgra.AsSpan(y * frame.Stride, 600 * PixelImage.BytesPerPixel).Fill(shade);
            return frame;
        }

        public Task<OcrDocument> ReadAsync(PixelImage frame, PixelRect region, int upscale, CancellationToken cancellation = default)
        {
            Reads++;
            return Task.FromResult(document);
        }

        public void ReleaseBuffers()
        {
        }
    }
}
