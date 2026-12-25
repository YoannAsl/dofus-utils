using AtelierDofus.Core.Capture;
using AtelierDofus.Core.Imaging;
using AtelierDofus.Core.Ocr;

namespace AtelierDofus.Tests;

internal sealed class WrittenText : IScreenTextReader
{
    private const int LineHeight = 40;

    public string[] Lines { get; set; } = [];
    public Queue<string[]> Next { get; } = [];
    public Exception? Failure { get; set; }
    public Task Answers { get; set; } = Task.CompletedTask;

    public async Task<OcrDocument> ReadAsync(PixelImage frame, PixelRect region, int upscale, CancellationToken cancellation = default)
    {
        await Answers;
        if (Failure is not null) throw Failure;
        if (Next.TryDequeue(out var next)) Lines = next;
        return new([.. Lines.Select((line, row) => new OcrLine(line, [.. line.Split(' ').Select((word, column) => new OcrWord(word, new(column * 200, row * LineHeight, 180, 20)))]))]);
    }

    public void ReleaseBuffers()
    {
    }
}
