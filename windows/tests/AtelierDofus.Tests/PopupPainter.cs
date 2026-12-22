using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AtelierDofus.App.Platform;
using AtelierDofus.Core.Imaging;

namespace AtelierDofus.Tests;

internal sealed record PaintedPopup(string Name, string Level, string Average, params (string Quantity, string Price)[] Lots);

internal static class PopupPainter
{
    public static PixelImage Paint(int width, int height, PaintedPopup? popup, double x = 0, double y = 0) => Paint(width, height, canvas => Draw(canvas, width, height, popup, x, y));

    public static PixelImage PaintStable(int width, int height, IReadOnlyList<(string Name, int Generation)> mounts) => Paint(width, height, canvas =>
    {
        canvas.DrawRectangle(new SolidColorBrush(Color.FromRgb(0x2B, 0x2D, 0x45)), null, new Rect(0, 0, width, height));
        foreach (var (row, (name, generation)) in mounts.Index())
        {
            var top = 20 + row * 44;
            canvas.DrawRectangle(new SolidColorBrush(Color.FromRgb(0x35, 0x38, 0x56)), null, new Rect(10, top - 8, width - 20, 38));
            WriteLine(canvas, name, 70, top, 15, FontWeights.SemiBold);
            WriteLine(canvas, $"GEN. {generation}", 330, top + 2, 13, FontWeights.Normal);
        }
    });

    private static void WriteLine(DrawingContext canvas, string text, double left, double top, double size, FontWeight weight, TextAlignment alignment = TextAlignment.Left)
    {
        var typeface = new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, weight, FontStretches.Normal);
        canvas.DrawText(new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, typeface, size, Brushes.White, 1) { TextAlignment = alignment }, new Point(left, top));
    }

    private static PixelImage Paint(int width, int height, Action<DrawingContext> draw)
    {
        PixelImage? painted = null;
        var painter = new Thread(() =>
        {
            var visual = new DrawingVisual();
            using (var canvas = visual.RenderOpen()) draw(canvas);
            var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(visual);
            painted = ImageConversion.FromBitmap(bitmap);
        });
        painter.SetApartmentState(ApartmentState.STA);
        painter.Start();
        painter.Join();
        return painted!;
    }

    public static void Draw(DrawingContext canvas, int width, int height, PaintedPopup? popup, double x, double y)
    {
        canvas.DrawRectangle(new SolidColorBrush(Color.FromRgb(0x4A, 0x5A, 0x3A)), null, new Rect(0, 0, width, height));
        if (popup is null) return;

        void Write(string text, double left, double top, double size, FontWeight weight) => WriteAligned(text, left, top, size, weight, TextAlignment.Left);

        void WriteAligned(string text, double left, double top, double size, FontWeight weight, TextAlignment alignment) => WriteLine(canvas, text, x + left, y + top, size, weight, alignment);

        canvas.DrawRectangle(new SolidColorBrush(Color.FromRgb(0x2B, 0x2D, 0x45)), null, new Rect(x, y, 430, 395));
        Write(popup.Name, 93, 48, 15, FontWeights.SemiBold);
        Write(popup.Level, 93, 72, 13, FontWeights.Normal);
        Write($"Prix moyen : {popup.Average}", 93, 95, 13, FontWeights.Normal);
        Write("Quantité en inventaire : 0", 93, 119, 13, FontWeights.Normal);
        Write("Lot", 69, 205, 13, FontWeights.Normal);
        Write("Prix", 281, 205, 13, FontWeights.Normal);
        for (var row = 0; row < popup.Lots.Length; row++)
        {
            var top = 240 + row * 41;
            canvas.DrawRectangle(new SolidColorBrush(Color.FromRgb(0x35, 0x38, 0x56)), null, new Rect(x + 60, y + top - 8, 350, 36));
            Write(popup.Lots[row].Quantity, 84, top, 13, FontWeights.SemiBold);
            WriteAligned(popup.Lots[row].Price, 305, top, 13, FontWeights.SemiBold, TextAlignment.Right);
            Write("ACHETER", 328, top, 13, FontWeights.SemiBold);
        }
    }
}
