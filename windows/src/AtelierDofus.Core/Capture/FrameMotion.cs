using AtelierDofus.Core.Imaging;

namespace AtelierDofus.Core.Capture;

public sealed class FrameMotion
{
    private const int TileSize = 64;
    private const int SampleStep = 4;
    private const int ChangedSamplesPerTile = 2;
    private const int SmallestPopupInTiles = 6;

    private uint[] samples = [];
    private bool[] changedNow = [];
    private bool[] waitingToBeRead = [];
    private int width;
    private int height;
    private int columns;
    private int rows;

    public void Observe(PixelImage frame, PixelRect? ignored = null)
    {
        if (frame.Width != width || frame.Height != height)
        {
            StartOver(frame);
            return;
        }

        Parallel.For(0, rows, row => ObserveTileRow(frame, row, ignored));
        for (var tile = 0; tile < changedNow.Length; tile++) waitingToBeRead[tile] |= changedNow[tile];
    }

    public PixelRect? FindSettledChange() => BoundsOf(SettledTiles());

    public PixelRect? FindUnreadChange() => BoundsOf([.. Enumerable.Range(0, waitingToBeRead.Length).Where(tile => waitingToBeRead[tile])]);

    public bool HasUnreadChangeIn(PixelRect area) => Enumerable.Range(0, waitingToBeRead.Length).Any(tile => waitingToBeRead[tile] && TileBounds(tile).Intersects(area));

    public void MarkSettledChangeAsRead()
    {
        foreach (var tile in SettledTiles()) waitingToBeRead[tile] = false;
    }

    public void MarkAsRead(PixelRect area)
    {
        for (var tile = 0; tile < waitingToBeRead.Length; tile++)
        {
            if (TileBounds(tile).Intersects(area)) waitingToBeRead[tile] = false;
        }
    }

    public void MarkAsChanged(PixelRect area)
    {
        for (var tile = 0; tile < waitingToBeRead.Length; tile++)
        {
            if (TileBounds(tile).Intersects(area)) changedNow[tile] = waitingToBeRead[tile] = true;
        }
    }

    private void StartOver(PixelImage frame)
    {
        (width, height) = (frame.Width, frame.Height);
        columns = (width + TileSize - 1) / TileSize;
        rows = (height + TileSize - 1) / TileSize;
        samples = new uint[SamplesAcross * ((height + SampleStep - 1) / SampleStep)];
        changedNow = new bool[columns * rows];
        waitingToBeRead = new bool[columns * rows];
        Array.Fill(changedNow, true);
        Array.Fill(waitingToBeRead, true);
        for (var y = 0; y < height; y += SampleStep)
        {
            var pixels = frame.Row(y);
            for (var x = 0; x < width; x += SampleStep) samples[SampleIndex(x, y)] = pixels[x];
        }
    }

    private int SamplesAcross => (width + SampleStep - 1) / SampleStep;

    private int SampleIndex(int x, int y) => y / SampleStep * SamplesAcross + x / SampleStep;

    private void ObserveTileRow(PixelImage frame, int row, PixelRect? ignored)
    {
        Span<int> changed = stackalloc int[columns];
        var bottom = Math.Min(height, (row + 1) * TileSize);
        for (var y = row * TileSize; y < bottom; y += SampleStep)
        {
            var pixels = frame.Row(y);
            for (var x = 0; x < width; x += SampleStep)
            {
                ref var sample = ref samples[SampleIndex(x, y)];
                if (PixelDifference.IsVisible(sample, pixels[x])) changed[x / TileSize]++;
                sample = pixels[x];
            }
        }
        for (var column = 0; column < columns; column++)
        {
            var covered = ignored is { } area && area.Intersects(TileBounds(row * columns + column));
            changedNow[row * columns + column] = !covered && changed[column] >= ChangedSamplesPerTile;
        }
    }

    private List<int> SettledTiles()
    {
        var settled = new List<int>();
        var visited = new bool[waitingToBeRead.Length];
        for (var start = 0; start < visited.Length; start++)
        {
            var cluster = ClusterFrom(start, visited);
            if (cluster.Count >= SmallestPopupInTiles) settled.AddRange(cluster);
        }
        return settled;
    }

    private List<int> ClusterFrom(int start, bool[] visited)
    {
        var cluster = new List<int>();
        var frontier = new Stack<int>();
        void Visit(int tile)
        {
            if (visited[tile] || !waitingToBeRead[tile] || changedNow[tile]) return;
            visited[tile] = true;
            frontier.Push(tile);
        }

        Visit(start);
        while (frontier.TryPop(out var tile))
        {
            cluster.Add(tile);
            var column = tile % columns;
            if (column > 0) Visit(tile - 1);
            if (column < columns - 1) Visit(tile + 1);
            if (tile >= columns) Visit(tile - columns);
            if (tile + columns < visited.Length) Visit(tile + columns);
        }
        return cluster;
    }

    private PixelRect TileBounds(int tile) => new(tile % columns * TileSize, tile / columns * TileSize, TileSize, TileSize);

    private PixelRect? BoundsOf(List<int> tiles) => tiles.Count == 0 ? null : tiles.Select(TileBounds).Aggregate((all, tile) => all.Union(tile));
}
