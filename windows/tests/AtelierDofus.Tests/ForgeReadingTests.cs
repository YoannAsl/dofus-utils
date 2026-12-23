using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AtelierDofus.App.Platform;
using AtelierDofus.Core.Capture;
using AtelierDofus.Core.Imaging;
using AtelierDofus.Core.Ocr;
using AtelierDofus.Core.Smithmagic;

namespace AtelierDofus.Tests;

public class ForgeReadingTests
{
    private const int WindowLeft = 470;
    private const int WindowTop = 260;
    private const double StocksScale = 0.78;

    private static readonly StockTable Table = new(-362, 8, 370);
    private static readonly double[] RowCenters = [57, 102, 147, 192, 237, 283, 328, 373, 418, 463, 509, 554, 599];
    private static readonly int?[][] Stocks =
    [
        [15722, 168, 2201], [6797, 367, 329], [3229, 218, 720], [2113, 135, 26], [133, 0, 0], [112, 0, 0], [37, 0, 0], [820, 66, 0], [1116, 0, 0], [157, 0, 0], [178, 0, 0], [19, 0, 0], [486, 46, 0],
    ];

    private readonly RuneStockReader stockReader = new();

    [Theory]
    [InlineData("IO", 10)]
    [InlineData("-4l", -41)]
    [InlineData("1S3", 153)]
    [InlineData("Max", null)]
    public void Fixes_digits_read_as_letters(string text, int? number) => Assert.Equal(number, ForgeWindow.ParseNumber(text));

    [Theory]
    [InlineData("0 1 Portée", 1, false, "Portée")]
    [InlineData("G) 8 Résistances Terre", 8, false, "Résistances Terre")]
    [InlineData("@ 8% Résistance Eau", 8, true, "Résistance Eau")]
    [InlineData("5 %Critique", 5, true, "Critique")]
    [InlineData("-IO Intelligence", -10, false, "Intelligence")]
    public void Reads_an_effect_line(string text, int value, bool isPercent, string label) => Assert.Equal((value, isPercent, label), ForgeWindow.ParseEffect(text));

    [Fact]
    public void Rejects_text_without_a_value() => Assert.Null(ForgeWindow.ParseEffect("VIDER L'HISTORIQUE"));

    [Fact]
    public void Locates_the_forge_in_a_full_frame()
    {
        var region = ForgeWindow.Find(Repository.OcrFixture("smithmagic_frame").ToSource(3, 0, 0))!.RegionIn(new(0, 0, 2000, 1070))!.Value;

        Assert.InRange(region.X, 470, 490);
        Assert.InRange(region.Y, 255, 272);
        Assert.InRange(region.Right, 960, 985);
        Assert.InRange(region.Bottom, 835, 850);
    }

    [Fact]
    public void Reads_the_item_its_reliquat_and_its_lines()
    {
        var reading = ForgeWindow.Find(Repository.OcrFixture("smithmagic_window"))!.Read();

        Assert.Equal(("ANNEAU DE PADGREF", 3.2, 13), (reading.Item, reading.Reliquat, reading.Rows.Count));
        Assert.Equal(new(71, 100, 43, false, "Vitalité", "43 Vitalité"), reading.Rows[0]);
        Assert.Equal(new(4, 6, 5, true, "Critique", "5% Critique"), reading.Rows[4]);
        Assert.DoesNotContain(reading.Rows, row => row.Label == "Dommage Feu");
    }

    [Fact]
    public void Stops_at_the_end_of_the_table_without_the_history_button()
    {
        var reading = ForgeWindow.Find(Repository.OcrFixture("smithmagic_tall_window"))!.Read();

        Assert.Equal((13, "Dommages Critiques"), (reading.Rows.Count, reading.Rows[^1].Label));
    }

    [Fact]
    public void Needs_the_table_headers() => Assert.Null(ForgeWindow.Find(Repository.OcrFixture("sample")));

    [Theory]
    [InlineData(1)]
    [InlineData(1.25)]
    [InlineData(1.5)]
    [InlineData(2)]
    public void Reads_every_stock_at_any_interface_size(double scale)
    {
        var image = Fixture("smithmagic_stocks.png", scale);

        Assert.Equal(Stocks, stockReader.Read(image, new(Table.MinX * scale, Table.ModifX * scale, Table.Span * scale), [.. RowCenters.Select(center => center * scale)]));
    }

    [Theory]
    [InlineData(-6)]
    [InlineData(-4)]
    [InlineData(0)]
    [InlineData(4)]
    [InlineData(6)]
    public void Separates_tight_columns_even_when_the_headers_are_read_off_centre(int shift)
    {
        var rows = stockReader.Read(Fixture("smithmagic_tight_stocks.png"), new(-281, 8 + shift, 289), [46, 81, 186.5]);

        Assert.Equal(new int?[][] { [11042, 365, 197], [3790, 1114, 44], [2, 0, 0] }, rows);
    }

    [Theory]
    [InlineData(106, 116)]
    [InlineData(117, 123)]
    public void Leaves_a_number_with_a_hidden_digit_unread(int left, int right)
    {
        var image = Fixture("smithmagic_stocks.png");
        Fill(image, left, 91, right + 1, 108, 20, 20, 30);

        Assert.Null(stockReader.Read(image, Table, [57, 102, 147])[1][0]);
    }

    [Theory]
    [InlineData(0.8, 10)]
    [InlineData(0.8, 200)]
    [InlineData(0.65, 90)]
    [InlineData(0.4, 90)]
    public void Leaves_the_stocks_of_a_fading_forge_unread(double opacity, byte behind)
    {
        var image = Fixture("smithmagic_stocks.png");
        for (var index = 0; index < image.ByteCount; index++)
        {
            if (index % PixelImage.BytesPerPixel != 3) image.Bgra[index] = (byte)(image.Bgra[index] * opacity + behind * (1 - opacity));
        }

        Assert.All(stockReader.Read(image, Table, RowCenters), row => Assert.Equal([null, null, null], row));
    }

    [Fact]
    public void Leaves_a_row_cut_by_the_window_edge_unread()
    {
        var image = Fixture("smithmagic_stocks.png");

        Assert.Equal(new int?[][] { [null, null, null] }, stockReader.Read(image, Table, [image.Height - 2]));
    }

    [Fact]
    public async Task Finds_the_forge_then_reads_only_its_region_when_it_changes()
    {
        var reader = new FixtureReader();
        var watcher = new ForgeWatcher(reader);
        var frame = Frame();

        var (sight, first) = await watcher.ObserveAsync(frame);
        Assert.Equal((ForgeSight.Read, "ANNEAU DE PADGREF", 2), (sight, first!.Item, reader.Regions.Count));

        Assert.Equal((ForgeSight.Read, first with { IsSettled = true }), await watcher.ObserveAsync(frame));
        Assert.Equal((ForgeSight.Unchanged, null), await watcher.ObserveAsync(frame));
        Assert.Equal(2, reader.Regions.Count);

        Fill(frame, 700, 380, 704, 386, 230, 230, 230);
        await watcher.ObserveAsync(frame);
        Assert.Equal(3, reader.Regions.Count);
        Assert.True(reader.Regions[^1].Area < frame.Bounds.Area / 2);
    }

    [Fact]
    public async Task Reads_a_real_forge_with_the_windows_ocr()
    {
        var (sight, reading) = await new ForgeWatcher(new UpscalingTextReader(new WindowsTextRecognizer())).ObserveAsync(Frame());

        Assert.Equal((ForgeSight.Read, "ANNEAU DE PADGREF", 13), (sight, reading!.Item, reading.Rows.Count));
        Assert.All(reading.Rows, row => Assert.NotNull(ForgeEffect.Match(row.Label, row.IsPercent)));
        Assert.Equal(Stocks, reading.Rows.Select(row => row.Stock));
    }

    private static PixelImage Frame()
    {
        var frame = new PixelImage(2000, 1070);
        Fill(frame, 0, 0, frame.Width, frame.Height, 10, 10, 30);
        Paste(Fixture("smithmagic_window.png"), frame, WindowLeft, WindowTop);
        Paste(Fixture("smithmagic_stocks.png", StocksScale), frame, WindowLeft + 502, WindowTop + 76);
        return frame;
    }

    private static void Paste(PixelImage part, PixelImage frame, int left, int top)
    {
        for (var y = 0; y < part.Height; y++) part.Bgra.AsSpan(y * part.Stride, part.Stride).CopyTo(frame.Bgra.AsSpan((top + y) * frame.Stride + left * 4));
    }

    private static PixelImage Fixture(string file, double scale = 1)
    {
        var image = ImageConversion.FromFile(Repository.ServerFixture(file));
        if (scale == 1) return image;
        var visual = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(visual, BitmapScalingMode.HighQuality);
        var (width, height) = ((int)Math.Round(image.Width * scale), (int)Math.Round(image.Height * scale));
        using (var drawing = visual.RenderOpen()) drawing.DrawImage(ImageConversion.ToBitmap(image), new Rect(0, 0, width, height));
        var target = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        target.Render(visual);
        return ImageConversion.FromBitmap(target);
    }

    private static void Fill(PixelImage image, int left, int top, int right, int bottom, byte red, byte green, byte blue)
    {
        for (var y = top; y < bottom; y++)
        {
            for (var x = left; x < right; x++)
            {
                var pixel = y * image.Stride + x * 4;
                (image.Bgra[pixel], image.Bgra[pixel + 1], image.Bgra[pixel + 2]) = (blue, green, red);
            }
        }
    }

    private sealed class FixtureReader : IScreenTextReader
    {
        public List<PixelRect> Regions { get; } = [];

        public Task<OcrDocument> ReadAsync(PixelImage frame, PixelRect region, int upscale, CancellationToken cancellation = default)
        {
            Regions.Add(region);
            return Task.FromResult(region == frame.Bounds
                ? Repository.OcrFixture("smithmagic_frame").ToSource(3, 0, 0)
                : Repository.OcrFixture("smithmagic_window").ToSource(3, WindowLeft, WindowTop));
        }

        public void ReleaseBuffers()
        {
        }
    }
}
