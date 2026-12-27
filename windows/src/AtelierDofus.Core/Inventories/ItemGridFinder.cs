using AtelierDofus.Core.Imaging;

namespace AtelierDofus.Core.Inventories;

public readonly record struct GridCell(int Row, int Column, PixelRect Area);

public sealed record ItemGrid(PixelRect Area, int CellSize, int Columns, int Rows, IReadOnlyList<GridCell> Cells);

public static class ItemGridFinder
{
    private const int SmallestCell = 22;
    private const int LargestCell = 160;
    private const int FewestColumns = 3;
    private const int FarthestRow = 3;
    private const double SmallestPitch = 1.04;
    private const double LargestPitch = 1.2;
    private const int LeastFaintEdge = 4;
    private const double LeastFaintShare = 0.8;
    private const int TallFrame = 1500;
    private const int LeastEdgeOutside = 10;
    private const int LeastEdgeInside = 7;
    private const int DarkestBorder = 45;
    private const int BrightestBorder = 170;

    private readonly record struct Run(int Y, int Left, int Right)
    {
        public int Length => Right - Left;
    }

    public static IReadOnlyList<ItemGrid> Find(PixelImage frame)
    {
        var reach = frame.Height > TallFrame ? 4 : 2;
        var runs = BorderRuns(frame, reach);
        var squares = Squares(runs);
        return [.. Lattices(squares).Select(grid => WithFaintCells(frame, grid))];
    }

    private static List<List<Run>> BorderRuns(PixelImage frame, int reach)
    {
        var levels = new byte[frame.Width * frame.Height];
        Parallel.For(0, frame.Height, y =>
        {
            var from = y * frame.Stride;
            var to = y * frame.Width;
            for (var x = 0; x < frame.Width; x++, from += PixelImage.BytesPerPixel) levels[to + x] = (byte)((frame.Bgra[from] + 2 * frame.Bgra[from + 1] + frame.Bgra[from + 2]) >> 2);
        });
        var found = new List<Run>[frame.Height];
        Parallel.For(0, frame.Height, y => found[y] = y < reach || y >= frame.Height - reach ? [] : RunsOn(levels, frame.Width, y, reach));
        return [.. found];
    }

    private static List<Run> RunsOn(byte[] levels, int width, int y, int reach)
    {
        var runs = new List<Run>();
        var row = levels.AsSpan(y * width, width);
        var above = levels.AsSpan((y - reach) * width, width);
        var below = levels.AsSpan((y + reach) * width, width);
        var start = -1;
        for (var x = 0; x <= width; x++)
        {
            var isBorder = false;
            if (x < width)
            {
                int level = row[x];
                var (darker, lighter) = above[x] < below[x] ? (above[x], below[x]) : (below[x], above[x]);
                isBorder = level is >= DarkestBorder and <= BrightestBorder && level - darker >= LeastEdgeOutside && level - lighter >= LeastEdgeInside;
            }
            if (isBorder)
            {
                if (start < 0) start = x;
            }
            else if (start >= 0)
            {
                if (x - start is >= SmallestCell * 3 / 4 and <= LargestCell) runs.Add(new(y, start, x));
                start = -1;
            }
        }
        return runs;
    }

    private static List<PixelRect> Squares(List<List<Run>> runs)
    {
        var squares = new List<PixelRect>();
        foreach (var top in runs.SelectMany(row => row))
        {
            for (var height = top.Length - 2; height <= top.Length * 1.12 + 3; height++)
            {
                if (top.Y + height >= runs.Count) break;
                var bottom = runs[top.Y + height].Find(run => Math.Abs(run.Left - top.Left) <= 2 && Math.Abs(run.Right - top.Right) <= 2);
                if (bottom.Length == 0) continue;
                var middle = (top.Left + top.Right) / 2.0;
                var square = new PixelRect((int)Math.Round(middle - (height + 1) / 2.0), top.Y, height + 1, height + 1);
                if (!squares.Exists(known => Math.Abs(known.X - square.X) <= 3 && Math.Abs(known.Y - square.Y) <= 3)) squares.Add(square);
                break;
            }
        }
        return squares;
    }

    private static IEnumerable<ItemGrid> Lattices(List<PixelRect> squares)
    {
        var left = new List<PixelRect>(squares);
        while (left.Count > 0)
        {
            var group = new List<PixelRect> { left[0] };
            left.RemoveAt(0);
            for (var index = 0; index < group.Count; index++)
            {
                var cell = group[index];
                group.AddRange(left.Where(other => AreNeighbours(cell, other)));
                left.RemoveAll(other => AreNeighbours(cell, other));
            }
            if (ToGrid(group) is { } grid) yield return grid;
        }
    }

    private static bool AreNeighbours(PixelRect cell, PixelRect other)
    {
        if (Math.Abs(cell.Width - other.Width) > Math.Max(2, cell.Width / 25)) return false;
        var (across, down) = (Math.Abs(cell.X - other.X), Math.Abs(cell.Y - other.Y));
        return (IsPitch(across, 1) && down <= 2) || (across <= 2 && Enumerable.Range(1, FarthestRow).Any(rows => IsPitch(down, rows)));

        bool IsPitch(int distance, int steps) => distance >= cell.Width * steps * SmallestPitch && distance <= cell.Width * steps * LargestPitch;
    }

    private static ItemGrid? ToGrid(List<PixelRect> cells)
    {
        var size = cells.Select(cell => cell.Width).Order().ElementAt(cells.Count / 2);
        var (columns, columnPitch) = Lines([.. cells.Select(cell => cell.X)], size);
        var (rows, rowPitch) = Lines([.. cells.Select(cell => cell.Y)], size);
        if (columns.Count < FewestColumns) return null;
        var area = PixelRect.FromEdges(columns[0], rows[0], columns[^1] + size, rows[^1] + size);
        return new(area, size, 1 + Step(columns[^1] - columns[0], columnPitch), 1 + Step(rows[^1] - rows[0], rowPitch),
            [.. cells.Select(cell => new GridCell(Step(cell.Y - rows[0], rowPitch), Step(cell.X - columns[0], columnPitch), cell)).OrderBy(cell => cell.Row).ThenBy(cell => cell.Column)]);

        static int Step(int distance, double pitch) => pitch == 0 ? 0 : (int)Math.Round(distance / pitch);
    }

    private static ItemGrid WithFaintCells(PixelImage frame, ItemGrid grid)
    {
        var (pitchX, pitchY) = (Pitch(grid.Area.Width, grid.Columns), Pitch(grid.Area.Height, grid.Rows));
        var cells = new List<GridCell>();
        for (var row = 0; row < grid.Rows; row++)
        {
            for (var column = 0; column < grid.Columns; column++)
            {
                if (grid.Cells.FirstOrDefault(cell => cell.Row == row && cell.Column == column) is { Area.IsEmpty: false } known) cells.Add(known);
                else if (new PixelRect((int)Math.Round(grid.Area.X + column * pitchX), (int)Math.Round(grid.Area.Y + row * pitchY), grid.CellSize, grid.CellSize) is var place && HasFaintBorder(frame, place)) cells.Add(new(row, column, place));
            }
        }
        return grid with { Cells = cells };

        double Pitch(int length, int count) => count < 2 ? 0 : (double)(length - grid.CellSize) / (count - 1);
    }

    private static bool HasFaintBorder(PixelImage frame, PixelRect cell)
    {
        var reach = Math.Max(2, cell.Width / 25);
        if (cell.X < 2 * reach || cell.Y < 2 * reach || cell.Right + 2 * reach > frame.Width || cell.Bottom + 2 * reach > frame.Height) return false;
        var margin = cell.Width / 8;
        return IsEdge(cell.Y, 0, 1) && IsEdge(cell.Bottom - 1, 0, 1) && IsEdge(cell.X, 1, 0) && IsEdge(cell.Right - 1, 1, 0);

        bool IsEdge(int line, int alongX, int alongY)
        {
            var (seen, total) = (0, 0);
            for (var place = margin; place < cell.Width - margin; place++, total++)
            {
                var (x, y) = alongY == 1 ? (cell.X + place, line) : (line, cell.Y + place);
                var edge = Enumerable.Range(-1, 3).Max(shift => LevelAt(x + shift * alongX, y + shift * alongY));
                var (before, after) = (LevelAt(x - (reach + 1) * alongX, y - (reach + 1) * alongY), LevelAt(x + (reach + 1) * alongX, y + (reach + 1) * alongY));
                if (edge - Math.Max(before, after) >= LeastFaintEdge && edge <= BrightestBorder) seen++;
            }
            return seen >= total * LeastFaintShare;
        }

        int LevelAt(int x, int y)
        {
            var pixel = y * frame.Stride + x * PixelImage.BytesPerPixel;
            return (frame.Bgra[pixel] + 2 * frame.Bgra[pixel + 1] + frame.Bgra[pixel + 2]) >> 2;
        }
    }

    private static (List<int> Lines, double Pitch) Lines(List<int> positions, int size)
    {
        var lines = new List<int>();
        foreach (var position in positions.Order())
        {
            if (lines.Count == 0 || position - lines[^1] > size / 2) lines.Add(position);
        }
        var steps = lines.Zip(lines.Skip(1), (before, after) => after - before).ToList();
        return (lines, steps.Count == 0 ? 0 : (double)steps.Sum() / steps.Sum(step => (int)Math.Round(step / (size * (SmallestPitch + LargestPitch) / 2))));
    }
}
