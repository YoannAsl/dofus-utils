using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AtelierDofus.App.Platform;
using AtelierDofus.App.ViewModels;
using AtelierDofus.Core.Harebourg;
using AtelierDofus.Core.Imaging;

namespace AtelierDofus.Tests;

public sealed class TurnMarkerTests
{
    private const int CropLeft = 620;
    private const int CropTop = 220;
    private const uint BracketWhite = 0xFFFEFEFE;
    private const uint TileGreen = 0xFF1A9D2D;

    private static readonly RoomCell Playing = new(13, 13);

    [Fact]
    public void The_playing_character_is_found_with_all_three_corners()
    {
        var game = Game("harebourg_turn.png");
        Assert.Equal(Playing, Find(game));
        Assert.Equal(3, TurnMarker.CornersSeen(game, 0, 0, new(game.Bounds), Playing));
        Assert.All(HarebourgRoom.Cells.Where(cell => cell != Playing), cell => Assert.Equal(0, TurnMarker.CornersSeen(game, 0, 0, new(game.Bounds), cell)));
    }

    [Fact]
    public void Nothing_is_found_when_nobody_plays()
    {
        var game = Game("harebourg_no_turn.png");
        Assert.Null(Find(game));
        Assert.All(HarebourgRoom.Cells, cell => Assert.Equal(0, TurnMarker.CornersSeen(game, 0, 0, new(game.Bounds), cell)));
    }

    [Theory]
    [InlineData(1.6)]
    [InlineData(1.28)]
    [InlineData(1.013)]
    [InlineData(0.8)]
    [InlineData(0.64)]
    public void Other_window_sizes_and_compression_give_the_same_answer(double scale)
    {
        Assert.Equal(Playing, Find(Compressed(Resized(Game("harebourg_turn.png"), scale))));
        Assert.Null(Find(Compressed(Resized(Game("harebourg_no_turn.png"), scale))));
    }

    [Fact]
    public void The_place_of_the_window_on_the_screen_does_not_matter()
    {
        var game = Game("harebourg_turn.png");
        var view = new RoomView(new(-1920, 40, game.Width, game.Height));
        Assert.Equal(Playing, TurnMarker.Find(game.Crop(view.Bounds.Offset(1920, -40)), view.Bounds.X, view.Bounds.Y, view));
    }

    [Fact]
    public void Green_cells_around_the_character_do_not_count()
    {
        var game = Game("harebourg_turn.png");
        foreach (var cell in HarebourgRoom.Cells.Where(cell => cell != Playing && Math.Abs(cell.Column - Playing.Column) + Math.Abs(cell.Row - Playing.Row) <= 3)) Paint(game, cell);
        Assert.Equal(Playing, Find(game));
    }

    [Fact]
    public void A_green_cell_without_brackets_is_not_enough()
    {
        var game = Game("harebourg_turn.png");
        Paint(game, Playing);
        Assert.Null(Find(game));
    }

    [Fact]
    public void One_hidden_corner_is_forgiven_but_not_two()
    {
        var game = Game("harebourg_turn.png");
        Fill(game, new(930, 670, 24, 24));
        Assert.Equal(Playing, Find(game));
        Fill(game, new(1000, 670, 24, 24));
        Assert.Null(Find(game));
    }

    [Fact]
    public void Two_marked_cells_give_no_answer()
    {
        var game = Game("harebourg_turn.png");
        for (var y = 660; y < 710; y++) game.Row(y).Slice(930, 94).CopyTo(System.Runtime.InteropServices.MemoryMarshal.Cast<byte, uint>(game.Bgra.AsSpan((y - 46) * game.Stride, game.Stride))[930..]);
        Assert.Null(Find(game));
    }

    [Fact]
    public void The_cell_changes_after_two_equal_answers_in_a_row()
    {
        var fight = new HarebourgFight();
        Assert.False(fight.NoteSeen(new(5, 5)));
        Assert.False(fight.NoteSeen(new(6, 5)));
        Assert.False(fight.NoteSeen(null));
        Assert.False(fight.NoteSeen(new(6, 5)));
        Assert.Null(fight.Player);
        Assert.True(fight.NoteSeen(new(6, 5)));
        Assert.Equal(new RoomCell(6, 5), fight.Player);
    }

    [Fact]
    public void The_last_cell_stays_when_the_marker_disappears()
    {
        var fight = FoundAt(new(6, 5));
        for (var look = 0; look < 5; look++) Assert.False(fight.NoteSeen(null));
        Assert.Equal(new RoomCell(6, 5), fight.Player);
    }

    [Fact]
    public void A_mark_made_by_hand_holds_until_another_cell_is_found()
    {
        var fight = FoundAt(new(6, 5));
        fight.MarkPlayer(new(7, 7));
        for (var look = 0; look < 3; look++) Assert.False(fight.NoteSeen(new(6, 5)));
        Assert.Equal(new RoomCell(7, 7), fight.Player);
        fight.NoteSeen(new(8, 5));
        Assert.True(fight.NoteSeen(new(8, 5)));
        Assert.Equal(new RoomCell(8, 5), fight.Player);
    }

    [Fact]
    public void What_one_window_sees_does_not_reach_the_others()
    {
        var fights = new HarebourgFights();
        fights.In(1).NoteSeen(new(6, 5));
        fights.In(2).NoteSeen(new(6, 5));
        Assert.Null(fights.In(2).Player);
        fights.In(1).NoteSeen(new(6, 5));
        Assert.Equal((new RoomCell(6, 5), (RoomCell?)null), (fights.In(1).Player, fights.In(2).Player));
    }

    [Theory]
    [InlineData(true, false, "Ta case sera trouvée quand ton tour commencera.")]
    [InlineData(false, false, "Ta case ne peut pas être trouvée toute seule.\nFais Ctrl+Alt+P, la souris sur ta case.")]
    [InlineData(true, true, "MOI est mal placé ?\nFais Ctrl+Alt+P, la souris sur ta case.")]
    public void The_panel_says_whether_the_cell_is_found_alone(bool findsPlayer, bool isFound, string message)
    {
        var panel = new HarebourgPanelViewModel();
        panel.Follow(isFound ? FoundAt(new(6, 5)) : new());
        panel.Explain("Ctrl+Alt+P", isShortcutTaken: false, findsPlayer, wasRefused: false, null);
        Assert.Equal(message, panel.Message);
    }

    private static HarebourgFight FoundAt(RoomCell cell)
    {
        var fight = new HarebourgFight();
        fight.NoteSeen(cell);
        Assert.True(fight.NoteSeen(cell));
        return fight;
    }

    private static RoomCell? Find(PixelImage game) => TurnMarker.Find(game, 0, 0, new(game.Bounds));

    private static PixelImage Game(string fixture)
    {
        var floor = ImageConversion.FromFile(Repository.ScreenFixture(fixture));
        var game = new PixelImage(2000, 1070);
        for (var y = 0; y < floor.Height; y++) floor.Bgra.AsSpan(y * floor.Stride, floor.Stride).CopyTo(game.Bgra.AsSpan((CropTop + y) * game.Stride + CropLeft * PixelImage.BytesPerPixel));
        return game;
    }

    private static PixelImage Resized(PixelImage game, double scale) =>
        ImageConversion.FromBitmap(new TransformedBitmap(ImageConversion.ToBitmap(game), new ScaleTransform(scale, scale)));

    private static PixelImage Compressed(PixelImage game)
    {
        var encoder = new JpegBitmapEncoder { QualityLevel = 85 };
        encoder.Frames.Add(BitmapFrame.Create(ImageConversion.ToBitmap(game)));
        using var file = new MemoryStream();
        encoder.Save(file);
        file.Position = 0;
        return ImageConversion.FromBitmap(BitmapDecoder.Create(file, BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames[0]);
    }

    private static void Paint(PixelImage game, RoomCell cell)
    {
        var view = new RoomView(game.Bounds);
        var (x, y) = view.CenterOf(cell);
        for (var row = (int)(y - view.HalfHeight); row <= y + view.HalfHeight; row++)
        {
            for (var column = (int)(x - view.HalfWidth); column <= x + view.HalfWidth; column++)
            {
                if (view.CellAt(column, row) == cell) Set(game, column, row, TileGreen);
            }
        }
    }

    private static void Fill(PixelImage game, PixelRect area)
    {
        for (var y = area.Y; y < area.Bottom; y++)
        {
            for (var x = area.X; x < area.Right; x++) Set(game, x, y, BracketWhite);
        }
    }

    private static void Set(PixelImage game, int x, int y, uint pixel) => BitConverter.TryWriteBytes(game.Bgra.AsSpan(y * game.Stride + x * PixelImage.BytesPerPixel), pixel);
}
