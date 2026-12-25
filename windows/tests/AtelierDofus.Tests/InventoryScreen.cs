using System.IO;
using AtelierDofus.App.Platform;
using AtelierDofus.Core.Capture;
using AtelierDofus.Core.Imaging;
using AtelierDofus.Core.Inventories;
using AtelierDofus.Core.Ocr;

namespace AtelierDofus.Tests;

internal sealed class InventoryScreen : IScreenTextReader
{
    public const int CellPitch = 70;
    private const int Left = 300;
    private const int Top = 220;
    private const uint Background = 0xFF1D2030;

    public string Title { get; set; } = "Inventaire";
    public string Sort { get; set; } = "Aucun tri";

    public static string Fixture(string name) => Path.Combine(Repository.Root, "windows", "tests", "AtelierDofus.Tests", "Fixtures", "items", name);

    public static ItemIcon Icon(string name) => new(ImageConversion.WithTransparency(File.ReadAllBytes(Fixture(name)))!);

    public PixelImage Frame(string grid, int? cutAt = null, PixelRect? box = null)
    {
        var frame = new PixelImage(900, 1000);
        Paint(frame, frame.Bounds, Background);
        var picture = ImageConversion.FromFile(Fixture(grid));
        for (var y = 0; y < (cutAt ?? picture.Height); y++) picture.Bgra.AsSpan(y * picture.Stride, picture.Stride).CopyTo(frame.Bgra.AsSpan((Top + y) * frame.Stride + Left * PixelImage.BytesPerPixel));
        if (box is { } area) Paint(frame, new(Left + area.X, Top + area.Y, area.Width, area.Height), Background);
        return frame;
    }

    public async Task<ItemListSight?> SightOfAsync(PixelImage frame, DateTimeOffset now)
    {
        var watcher = new ItemListWatcher(this);
        await watcher.ObserveAsync(frame, now);
        return (await watcher.ObserveAsync(frame, now)).SingleOrDefault();
    }

    public Task<OcrDocument> ReadAsync(PixelImage frame, PixelRect region, int upscale, CancellationToken cancellation = default) => Task.FromResult(new OcrDocument(
    [
        Line(Title, new(Left + 125, Top - 118, 100, 20)),
        Line("Recherche", new(Left + 30, Top - 70, 90, 16)),
        Line($"{Sort} Toutes catégories", new(Left + 30, Top - 35, 280, 16)),
    ]));

    public void ReleaseBuffers()
    {
    }

    private static OcrLine Line(string text, OcrBox box) => new(text, [new(text, box)]);

    private static void Paint(PixelImage image, PixelRect area, uint color)
    {
        for (var y = area.Y; y < area.Bottom; y++) System.Runtime.InteropServices.MemoryMarshal.Cast<byte, uint>(image.Bgra.AsSpan(y * image.Stride + area.X * PixelImage.BytesPerPixel, area.Width * PixelImage.BytesPerPixel)).Fill(color);
    }
}
