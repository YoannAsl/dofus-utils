using System.Text.RegularExpressions;
using AtelierDofus.Core.Capture;
using AtelierDofus.Core.Imaging;
using AtelierDofus.Core.Ocr;

namespace AtelierDofus.Core.Breeding;

public sealed partial record StableCapture(IReadOnlyList<string> Names, IReadOnlyList<NameCorrection> Corrected, IReadOnlyList<string> Unreadable)
{
    private const int UpscaleBelowWidth = 2400;
    private const int Upscale = 2;
    private const double RowHeight = 1.5;
    private const int ShortestCandidate = 7;

    public static async Task<StableCapture> ReadAsync(IScreenTextReader reader, PixelImage image, MountFamily family)
    {
        if (image.Width >= UpscaleBelowWidth) return Read(await reader.ReadAsync(image, image.Bounds, 1), family);
        var enlarged = Read(await reader.ReadAsync(image, image.Bounds, Upscale), family);
        if (enlarged.Unreadable.Count == 0) return enlarged;
        var original = Read(await reader.ReadAsync(image, image.Bounds, 1), family);
        return original.Names.Count > enlarged.Names.Count ? original : enlarged;
    }

    public static StableCapture Read(OcrDocument document, MountFamily family)
    {
        List<string> names = [];
        List<NameCorrection> corrected = [];
        List<string> unreadable = [];
        List<OcrBox> generations = [];
        List<double> rowsWithName = [];
        List<OcrWord> otherText = [];
        foreach (var words in document.Lines.Select(line => line.Words).Where(words => words.Count > 0).OrderBy(words => words[0].Box.Y).ThenBy(words => words[0].Box.X))
        {
            OcrWord[] beforeGeneration = [.. words.TakeWhile(word => !Generation().IsMatch(word.Text.Trim()))];
            if (beforeGeneration.Length < words.Count) generations.Add(words[beforeGeneration.Length].Box);
            var candidates = Candidates([.. beforeGeneration.Select(word => word.Text)]);
            if (candidates.Count == 0)
            {
                otherText.AddRange(beforeGeneration);
                continue;
            }
            rowsWithName.Add(words[0].Box.CenterY);
            if (candidates.Select(candidate => (Read: candidate, Name: MountNameRepair.Repair(candidate, family))).FirstOrDefault(candidate => candidate.Name is not null) is not (var read, { } name))
            {
                unreadable.Add(candidates[0]);
                continue;
            }
            names.Add(name);
            if (read != name && MountNames.Parse(read, family) is null) corrected.Add(new(read, name));
        }
        foreach (var generation in generations)
        {
            bool IsOnRow(double y) => Math.Abs(y - generation.CenterY) < generation.Height * RowHeight;
            if (rowsWithName.Any(IsOnRow)) continue;
            var seen = string.Join(' ', otherText.Where(word => IsOnRow(word.Box.CenterY) && word.Box.X <= generation.X && TwoLetters().IsMatch(word.Text)).Select(word => word.Text));
            unreadable.Add(seen.Length > 0 ? seen : "(nom illisible)");
        }
        return new(names, corrected, unreadable);
    }

    private static List<string> Candidates(IReadOnlyList<string> words)
    {
        string[] pieces = [.. words.SkipWhile(word => word.Trim() is not ['M' or 'm' or 'F' or 'f', ..])];
        if (pieces.Length == 0) return [];
        List<string> candidates = [pieces[0]];
        foreach (var word in pieces.Skip(1))
        {
            if (MountNameRepair.LetterCount(candidates[^1]) >= MountNames.Length || !NamePiece().IsMatch(word.Trim())) break;
            candidates.Add(candidates[^1] + word);
        }
        candidates.Reverse();
        return MountNameRepair.LetterCount(candidates[0]) >= ShortestCandidate ? candidates : [];
    }

    [GeneratedRegex(@"^[Gg][Ee][Nn]\b", RegexOptions.ECMAScript)]
    private static partial Regex Generation();

    [GeneratedRegex(@"^[A-Za-z0-9|.…-]+\z")]
    private static partial Regex NamePiece();

    [GeneratedRegex("[A-Za-z]{2}")]
    private static partial Regex TwoLetters();
}
