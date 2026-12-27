using System.Windows;
using System.Windows.Media;
using AtelierDofus.Core.Harebourg;
using AtelierDofus.Core.Text;

namespace AtelierDofus.App.Views;

public sealed class HarebourgMarks : FrameworkElement
{
    private const double TextShare = 0.29;
    private const double BandShare = 0.25;

    private static readonly Typeface Letters = new(new("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
    private static readonly Pen GridLine = Frozen(new Pen(ColorOf(0xB0, 0xFF, 0xFF, 0xFF), 1));
    private static readonly Brush Dark = ColorOf(0xD8, 0x10, 0x14, 0x24);
    private static readonly Brush Orange = ColorOf(0xE6, 0xFF, 0x9A, 0x1F);
    private static readonly Brush Cyan = ColorOf(0xFF, 0x5C, 0xE1, 0xFF);

    private RoomView view;
    private RoomCell? player;
    private SpellGuide? guide;

    public void Show(RoomView newView, RoomCell? newPlayer, SpellGuide? newGuide)
    {
        if (newView == view && newPlayer == player && newGuide == guide) return;
        (view, player, guide) = (newView, newPlayer, newGuide);
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext drawing)
    {
        var bounds = view.Bounds;
        if (bounds.IsEmpty || ActualWidth == 0) return;
        var (across, down) = (ActualWidth / bounds.Width, ActualHeight / bounds.Height);
        drawing.PushTransform(new MatrixTransform(across, 0, 0, down, -bounds.X * across, -bounds.Y * down));
        if (player is { } own) DrawMarks(drawing, own);
        else foreach (var cell in HarebourgRoom.Cells.Where(IsFloor)) drawing.DrawGeometry(null, GridLine, Tile(cell, 1));
        drawing.Pop();
    }

    private void DrawMarks(DrawingContext drawing, RoomCell own)
    {
        DrawTile(drawing, own, null, Brushes.White, DashStyles.Solid);
        Write(drawing, own, Brushes.White, "MOI");
        if (guide is not { } spell) return;
        if (IsFloor(spell.Landing))
        {
            DrawTile(drawing, spell.Landing, Orange, Brushes.Black, DashStyles.Solid);
            if (spell.IsOneCell) Write(drawing, spell.Landing, Brushes.White, "VISE+TOMBE", BandShare, Dark);
            else Write(drawing, spell.Landing, Brushes.Black, "TOMBE");
        }
        if (spell.IsOneCell || !IsFloor(spell.Aim)) return;
        DrawTile(drawing, spell.Aim, Dark, Cyan, DashStyles.Dash);
        Write(drawing, spell.Aim, Cyan, "VISE");
    }

    private void DrawTile(DrawingContext drawing, RoomCell cell, Brush? fill, Brush edge, DashStyle dashes)
    {
        var thickness = view.HalfHeight * 0.11;
        var tile = Tile(cell, 0.9);
        drawing.DrawGeometry(fill, new(Dark, thickness * 2), tile);
        drawing.DrawGeometry(null, new(edge, thickness) { DashStyle = dashes }, tile);
    }

    private void Write(DrawingContext drawing, RoomCell cell, Brush color, string word, double share = TextShare, Brush? band = null)
    {
        var (x, y) = view.CenterOf(cell);
        var text = new FormattedText(word, French.Culture, FlowDirection.LeftToRight, Letters, view.HalfHeight * 2 * share, color, 1);
        var place = new Rect(x - text.Width / 2, y - text.Height / 2, text.Width, text.Height);
        if (band is not null) drawing.DrawRoundedRectangle(band, null, Rect.Inflate(place, text.Height / 4, 0), text.Height / 4, text.Height / 4);
        drawing.DrawText(text, place.Location);
    }

    private StreamGeometry Tile(RoomCell cell, double share)
    {
        var (x, y) = view.CenterOf(cell);
        var (width, height) = (view.HalfWidth * share, view.HalfHeight * share);
        var shape = new StreamGeometry();
        using (var outline = shape.Open())
        {
            outline.BeginFigure(new(x, y - height), isFilled: true, isClosed: true);
            outline.PolyLineTo([new(x + width, y), new(x, y + height), new(x - width, y)], isStroked: true, isSmoothJoin: false);
        }
        return Frozen(shape);
    }

    private static bool IsFloor(RoomCell cell) => HarebourgRoom.GroundAt(cell) == Ground.Floor;

    private static SolidColorBrush ColorOf(byte opacity, byte red, byte green, byte blue) => Frozen(new SolidColorBrush(Color.FromArgb(opacity, red, green, blue)));

    private static T Frozen<T>(T shape) where T : Freezable
    {
        shape.Freeze();
        return shape;
    }
}
