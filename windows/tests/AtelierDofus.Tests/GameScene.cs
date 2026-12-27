using System.Security.Cryptography;
using System.Text;
using AtelierDofus.Core.Capture;
using AtelierDofus.Core.Imaging;
using AtelierDofus.Core.Ocr;

namespace AtelierDofus.Tests;

internal sealed record PlacedText(OcrDocument Document, int X = 0, int Y = 0)
{
    public IReadOnlyList<(OcrBox Box, bool IsWhole)> Badges { get; init; } = [];

    public OcrDocument OnScreen => Document.ToSource(1, X, Y);
}

internal sealed class GameScene : IScreenTextReader
{
    private const uint Background = 0xFF1D2030;
    private const uint WindowColour = 0xFF353850;
    private const uint BadgeColour = 0xFFC85A64;

    private readonly Dictionary<PixelImage, OcrDocument> documents = [];

    public bool HidesSmallHeaders { get; set; }

    public List<(PixelRect Region, int Upscale)> Reads { get; } = [];

    public PixelImage Frame(params PlacedText[] texts)
    {
        var frame = new PixelImage(1600, 1000);
        Fill(frame, frame.Bounds, Background);
        var lines = texts.SelectMany(text => text.OnScreen.Lines).ToList();
        foreach (var text in texts)
        {
            var box = OcrBox.Union(text.OnScreen.Lines.Select(line => line.Box));
            Fill(frame, Area(box).Expand(20, 20, 20, 20), WindowColour);
        }
        foreach (var word in lines.SelectMany(line => line.Words)) Fill(frame, Area(word.Box), ColourOf(word.Text));
        foreach (var (text, badge) in texts.SelectMany(text => text.Badges.Select(badge => (text, badge)))) DrawBadge(frame, Area(badge.Box with { X = badge.Box.X + text.X, Y = badge.Box.Y + text.Y }), badge.IsWhole);
        documents[frame] = new(lines);
        return frame;
    }

    public Task<OcrDocument> ReadAsync(PixelImage frame, PixelRect region, int upscale, CancellationToken cancellation = default)
    {
        Reads.Add((region, upscale));
        var visible = documents[frame].Lines.Where(line => line.Box.X >= region.X && line.Box.Y >= region.Y && line.Box.Right <= region.Right && line.Box.Bottom <= region.Bottom && !(HidesSmallHeaders && upscale == 1 && line.Text is "Lot" or "Prix"));
        return Task.FromResult(new OcrDocument([.. visible]));
    }

    public void Alias(PixelImage frame, PixelImage original) => documents[frame] = documents[original];

    public void ReleaseBuffers()
    {
    }

    public static void Fill(PixelImage image, PixelRect area, uint color)
    {
        var visible = area.Intersect(image.Bounds);
        if (visible.IsEmpty) return;
        for (var y = visible.Y; y < visible.Bottom; y++)
        {
            System.Runtime.InteropServices.MemoryMarshal.Cast<byte, uint>(image.Bgra.AsSpan(y * image.Stride, image.Stride)).Slice(visible.X, visible.Width).Fill(color);
        }
    }

    private static void DrawBadge(PixelImage frame, PixelRect area, bool isWhole)
    {
        Fill(frame, area, BadgeColour);
        Fill(frame, isWhole ? area.Expand(-1, -1, -1, -1) : area.Expand(0, 0, 0, -4), WindowColour);
    }

    private static uint ColourOf(string text) => 0xFF808080 | BitConverter.ToUInt32(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

    private static PixelRect Area(OcrBox box) => PixelRect.FromEdges((int)box.X, (int)box.Y, (int)box.Right, (int)box.Bottom);
}
