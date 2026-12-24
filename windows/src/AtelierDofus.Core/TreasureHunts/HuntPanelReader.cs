using AtelierDofus.Core.Capture;
using AtelierDofus.Core.Imaging;
using AtelierDofus.Core.Ocr;

namespace AtelierDofus.Core.TreasureHunts;

public static class HuntPanelReader
{
    private const int UsualUpscale = 3;
    private const int LargestUpscale = 6;
    private const int ReadingsThatMustAgree = 2;

    public static async Task<HuntReading?> ReadAsync(IScreenTextReader reader, PixelImage frame, PixelRect area, double scale, CancellationToken cancellation = default)
    {
        var upscale = Math.Clamp((int)Math.Round(UsualUpscale / scale), 1, LargestUpscale - 2);
        var clear = new List<HuntReading>();
        HuntReading? unclear = null;
        var looksWithoutPanel = 0;
        foreach (var (size, asDarkOnLight) in new[] { (upscale, false), (upscale, true), (upscale + 1, false), (Math.Max(1, upscale - 1), true), (upscale + 2, false), (upscale + 1, true) })
        {
            Task<OcrDocument> Look(PixelRect at) => asDarkOnLight ? reader.ReadAsDarkOnLightAsync(frame, at, size, cancellation) : reader.ReadAsync(frame, at, size, cancellation);
            var document = await Look(area).ConfigureAwait(false);
            if (HuntPanelParser.FindStartWithoutPosition(document) is { } start)
            {
                var closer = await Look(start.Intersect(frame.Bounds)).ConfigureAwait(false);
                document = new([.. document.Lines, .. closer.Lines.Select(WithoutStart).Where(line => line.Words.Count > 0)]);
            }
            if (HuntPanelParser.Parse(document, frame, area) is not { } reading)
            {
                if (++looksWithoutPanel > 1 && clear.Count == 0 && unclear is null) return null;
                continue;
            }
            if (reading.Panel is null) unclear ??= reading;
            else clear.Add(reading);
            if (clear.Count >= ReadingsThatMustAgree) break;
        }
        if (clear.Count < ReadingsThatMustAgree) return unclear ?? (clear.Count == 0 ? null : new(clear[0].Region, null, HuntProblem.LinesUnread));
        if (Agreed(clear) is { } panel) return panel.MarkersAgreeWithClues ? new(clear[0].Region, panel, null) : new(clear[0].Region, null, HuntProblem.MarkersDisagree);
        return new(clear[0].Region, null, clear.Exists(other => other.Panel!.Start != clear[0].Panel!.Start) ? HuntProblem.StartUnread : HuntProblem.LinesUnread);
    }

    private static OcrLine WithoutStart(OcrLine line)
    {
        var words = line.Words.SkipWhile(word => !word.Text.Contains(',')).ToList();
        return new(string.Join(' ', words.Select(word => word.Text)), words);
    }

    private static HuntPanel? Agreed(List<HuntReading> readings)
    {
        var panels = readings.Select(reading => reading.Panel!).ToList();
        if (!panels.TrueForAll(panels[0].HasSameLayoutAs)) return null;
        return panels[0] with { Lines = [.. panels[0].Lines.Select((line, at) => line with { Readings = [.. panels.Select(panel => panel.Lines[at].Text).Distinct()], IsUnderWay = panels.Select(panel => panel.Lines[at].IsUnderWay).OrderDescending().First() })] };
    }
}
