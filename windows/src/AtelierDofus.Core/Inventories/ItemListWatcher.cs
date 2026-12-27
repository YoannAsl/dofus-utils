using AtelierDofus.Core.Capture;
using AtelierDofus.Core.Imaging;
using AtelierDofus.Core.Items;
using AtelierDofus.Core.Ocr;

namespace AtelierDofus.Core.Inventories;

public sealed class ItemListWatcher(IScreenTextReader reader)
{
    private const int LooksBeforeAskingAgain = 8;
    private const int ShortestTitle = 4;
    private const int ReadingCell = 180;
    private const int LargestUpscale = 4;
    private const double NearTitleReach = 1;
    private const double FarTitleReach = 9;
    private const double HighestTitle = 3.2;
    private const double LowestTitle = 1.2;
    private const double SameLine = 0.3;
    private const double HeaderTop = 0.4;
    private const double HeaderBottom = 1.6;
    private const double ListTop = 1.82;
    private const double FirstTab = 0.81;
    private const double TabPitch = 0.75;
    private const int MostTabs = 9;

    private readonly List<Follow> follows = [];

    public bool SeesList => follows.Exists(follow => follow.Place is not null);

    public void Forget() => follows.Clear();

    public async Task<IReadOnlyList<ItemListSight>> ObserveAsync(PixelImage frame, DateTimeOffset now, CancellationToken cancellation = default)
    {
        var grids = ItemGridFinder.Find(frame);
        follows.RemoveAll(follow => !grids.Any(follow.IsFor));
        var sights = new List<ItemListSight>();
        foreach (var grid in grids)
        {
            var follow = follows.Find(known => known.IsFor(grid));
            if (follow is null) follows.Add(follow = new(grid, now));
            follow.Grid = grid;
            if (await SightOfAsync(frame, follow, cancellation).ConfigureAwait(false) is { } sight) sights.Add(sight);
        }
        return sights;
    }

    private async Task<ItemListSight?> SightOfAsync(PixelImage frame, Follow follow, CancellationToken cancellation)
    {
        var grid = follow.Grid;
        if (follow.TitleArea is { } title && (!frame.Bounds.Contains(title.Right - 1, title.Bottom - 1) || PixelDifference.ShowsNewText(follow.TitlePixels!, frame, title, title)))
        {
            follow.LoseTitle();
        }
        if (follow.Place is null)
        {
            if (follow.LooksToSkip-- > 0) return null;
            follow.LooksToSkip = LooksBeforeAskingAgain;
            await ReadTitleAsync(frame, follow, NearTitleReach, cancellation).ConfigureAwait(false);
            if (follow.Place is null) await ReadTitleAsync(frame, follow, FarTitleReach, cancellation).ConfigureAwait(false);
            if (follow.Place is null) return null;
        }
        var header = HeaderOf(follow).Intersect(frame.Bounds);
        if (follow.HeaderPixels is null || PixelDifference.ShowsNewContent(follow.HeaderPixels, frame, header))
        {
            follow.ShowsWholeTab = IsUnfiltered(await reader.ReadAsync(frame, header, UpscaleFor(grid), cancellation).ConfigureAwait(false));
            follow.HeaderPixels = frame.Crop(header);
            follow.CellPixels = null;
        }
        var watched = grid.Area.Expand(grid.CellSize, 0, grid.CellSize, 0).Intersect(frame.Bounds);
        var isUnchanged = follow.CellPixels is not null && !PixelDifference.ShowsNewContent(follow.CellPixels, frame, watched);
        if (isUnchanged && follow.IsRead) return null;
        follow.CellPixels = frame.Crop(watched);
        if (!follow.HasSettled)
        {
            follow.HasSettled = true;
            return null;
        }
        follow.IsRead = true;
        return Read(frame, follow);
    }

    private async Task ReadTitleAsync(PixelImage frame, Follow follow, double reach, CancellationToken cancellation)
    {
        var grid = follow.Grid;
        var area = PixelRect.FromEdges((int)(grid.Area.X - reach * grid.CellSize), (int)(grid.Area.Y - HighestTitle * grid.CellSize), grid.Area.Right + grid.CellSize / 2, (int)(grid.Area.Y - LowestTitle * grid.CellSize)).Intersect(frame.Bounds);
        if (area.IsEmpty) return;
        var words = (await reader.ReadAsync(frame, area, UpscaleFor(grid), cancellation).ConfigureAwait(false)).Lines.SelectMany(line => line.Words).Where(word => ItemNameIndex.KeyOf(word.Text).Length >= ShortestTitle).ToList();
        var center = grid.Area.X + grid.Area.Width / 2.0;
        var nearest = words.Where(word => PlaceNamed(word.Text) is not null).MinBy(word => Math.Abs(word.Box.CenterX - center));
        if (nearest is null || PlaceNamed(nearest.Text) is not { } place) return;
        if (words.Exists(word => Math.Abs(word.Box.CenterY - nearest.Box.CenterY) < SameLine * grid.CellSize && Math.Abs(word.Box.CenterX - center) < Math.Abs(nearest.Box.CenterX - center))) return;
        follow.Place = place;
        follow.TitleArea = PixelRect.FromEdges((int)nearest.Box.X, (int)nearest.Box.Y, (int)Math.Ceiling(nearest.Box.Right), (int)Math.Ceiling(nearest.Box.Bottom)).Intersect(frame.Bounds);
        follow.TitlePixels = frame.Crop(follow.TitleArea.Value);
    }

    private static ItemPlace? PlaceNamed(string title) => ItemNameIndex.KeyOf(title) switch
    {
        "inventaire" or "lnventaire" => ItemPlace.Inventory,
        "banque" => ItemPlace.Bank,
        _ => null,
    };

    private static bool IsUnfiltered(OcrDocument header)
    {
        var text = ItemNameIndex.KeyOf(string.Concat(header.Lines.Select(line => line.Text)));
        return text.Contains("recherche", StringComparison.Ordinal) && text.Contains("aucuntri", StringComparison.Ordinal) && text.Contains("toutescat", StringComparison.Ordinal);
    }

    private static ItemListSight Read(PixelImage frame, Follow follow)
    {
        var grid = follow.Grid;
        var cells = new SeenCell?[grid.Rows * grid.Columns];
        foreach (var cell in grid.Cells) cells[cell.Row * grid.Columns + cell.Column] = new(CellPicture.From(frame, cell.Area), QuantityReader.Read(frame, cell.Area));
        var last = Array.FindLastIndex(cells, cell => cell is null || !cell.Picture.IsEmpty);
        var (startsList, endsList) = ScrollEnds(frame, follow);
        return new(follow.Place!.Value, ActiveTab(frame, follow), follow.ShowsWholeTab, startsList, endsList || last < cells.Length - 1, cells[..(last + 1)], follow.OpenedAt);
    }

    private static int ActiveTab(PixelImage frame, Follow follow)
    {
        var (grid, title) = (follow.Grid, follow.TitleCenter);
        var (left, right) = ((int)(grid.Area.X - 0.95 * grid.CellSize), (int)(grid.Area.X - 0.45 * grid.CellSize));
        var (top, bottom) = ((int)(title + HeaderTop * grid.CellSize), Math.Min(frame.Height, (int)(title + (FirstTab + MostTabs * TabPitch) * grid.CellSize)));
        if (left < 0) return -1;
        var (sum, rows) = (0L, 0);
        for (var y = top; y < bottom; y++)
        {
            var green = 0;
            foreach (var pixel in frame.Row(y)[left..right])
            {
                var (r, g, b) = (pixel >> 16 & 0xFF, pixel >> 8 & 0xFF, pixel & 0xFF);
                if (g > r + 5 && g > b + 40) green++;
            }
            if (green * 2 < right - left) continue;
            sum += y;
            rows++;
        }
        return rows < grid.CellSize / 5 ? -1 : (int)Math.Round(((double)sum / rows - title - FirstTab * grid.CellSize) / (TabPitch * grid.CellSize));
    }

    private static (bool Starts, bool Ends) ScrollEnds(PixelImage frame, Follow follow)
    {
        var grid = follow.Grid;
        var top = (int)(follow.TitleCenter + ListTop * grid.CellSize);
        var x = (int)(grid.Area.Right + 0.47 * grid.CellSize);
        if (x >= frame.Width) return (false, false);
        var (first, last) = (-1, -1);
        for (var y = Math.Max(0, top - grid.CellSize / 12); y < Math.Min(frame.Height, grid.Area.Bottom); y++)
        {
            var pixel = frame.Row(y)[x];
            if ((pixel & 0xFF) < 130 || (pixel >> 16 & 0xFF) < 90) continue;
            if (first < 0) first = y;
            last = y;
        }
        if (last - first < grid.CellSize / 8) return (false, false);
        var tolerance = grid.CellSize / 12;
        var startsOnAWholeRow = Math.Abs(grid.Area.Y - top) <= tolerance;
        return (startsOnAWholeRow && first - grid.Area.Y <= Math.Max(1, grid.CellSize / 40), grid.Area.Bottom - last <= tolerance + 1);
    }

    private static PixelRect HeaderOf(Follow follow) =>
        PixelRect.FromEdges(follow.Grid.Area.X, (int)(follow.TitleCenter + HeaderTop * follow.Grid.CellSize), follow.Grid.Area.Right + follow.Grid.CellSize / 2, (int)(follow.TitleCenter + HeaderBottom * follow.Grid.CellSize));

    private static int UpscaleFor(ItemGrid grid) => (int)Math.Clamp(Math.Round((double)ReadingCell / grid.CellSize), 1, LargestUpscale);

    private sealed class Follow(ItemGrid grid, DateTimeOffset openedAt)
    {
        private const int Drift = 3;

        public ItemGrid Grid { get; set; } = grid;
        public DateTimeOffset OpenedAt { get; } = openedAt;
        public ItemPlace? Place { get; set; }
        public PixelRect? TitleArea { get; set; }
        public double TitleCenter => TitleArea is { } area ? area.Y + area.Height / 2.0 : 0;
        public PixelImage? TitlePixels { get; set; }
        public PixelImage? HeaderPixels { get; set; }
        public PixelImage? CellPixels { get; set; }
        public bool ShowsWholeTab { get; set; }
        public bool HasSettled { get; set; }
        public bool IsRead { get; set; }
        public int LooksToSkip { get; set; }

        public bool IsFor(ItemGrid other) =>
            other.Columns == Grid.Columns && Math.Abs(other.CellSize - Grid.CellSize) <= 2 && Math.Abs(other.Area.X - Grid.Area.X) <= Drift && Math.Abs(other.Area.Y - Grid.Area.Y) <= Grid.CellSize * 1.3;

        public void LoseTitle() => (Place, TitleArea, TitlePixels, HeaderPixels, CellPixels, HasSettled, IsRead, LooksToSkip) = (null, null, null, null, null, false, false, 0);
    }
}
