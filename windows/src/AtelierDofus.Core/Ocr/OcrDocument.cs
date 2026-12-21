namespace AtelierDofus.Core.Ocr;

public readonly record struct OcrBox(double X, double Y, double Width, double Height)
{
    public double Right => X + Width;
    public double Bottom => Y + Height;
    public double CenterX => X + Width / 2;
    public double CenterY => Y + Height / 2;

    public OcrBox ToSource(double scale, double offsetX, double offsetY) =>
        new(X / scale + offsetX, Y / scale + offsetY, Width / scale, Height / scale);

    public static OcrBox Union(IEnumerable<OcrBox> boxes)
    {
        var (left, top, right, bottom) = (double.PositiveInfinity, double.PositiveInfinity, double.NegativeInfinity, double.NegativeInfinity);
        foreach (var box in boxes)
        {
            left = Math.Min(left, box.X);
            top = Math.Min(top, box.Y);
            right = Math.Max(right, box.Right);
            bottom = Math.Max(bottom, box.Bottom);
        }
        return new(left, top, right - left, bottom - top);
    }
}

public sealed record OcrWord(string Text, OcrBox Box);

public sealed class OcrLine
{
    public OcrLine(string text, IReadOnlyList<OcrWord> words)
    {
        Text = text;
        Words = words;
        Box = OcrBox.Union(words.Select(word => word.Box));
    }

    public string Text { get; }
    public IReadOnlyList<OcrWord> Words { get; }
    public OcrBox Box { get; }
}

public sealed record OcrDocument(IReadOnlyList<OcrLine> Lines)
{
    public static OcrDocument Empty { get; } = new([]);

    public OcrDocument ToSource(double scale, double offsetX, double offsetY) =>
        new([.. Lines.Select(line => new OcrLine(line.Text, [.. line.Words.Select(word => word with { Box = word.Box.ToSource(scale, offsetX, offsetY) })]))]);
}
