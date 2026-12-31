using System.IO;
using System.Net;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AtelierDofus.App.Platform;
using AtelierDofus.Core.Imaging;
using AtelierDofus.Core.Items;
using AtelierDofus.Core.TreasureHunts;

namespace AtelierDofus.Tests;

internal static class HuntScreen
{
    private const int FirstRow = 99;
    private const double RowPitch = 21.75;
    private const int MarkerLeft = 199;

    public static PixelImage Fixture(string name) => ImageConversion.FromFile(Path.Combine(Repository.Root, "windows", "tests", "AtelierDofus.Tests", "Fixtures", "treasure-hunt", $"{name}.png"));

    public static PixelImage FirstStep(int found)
    {
        var all = Fixture("all_found");
        if (found == 5) return all;
        var start = Fixture("first_clue_left");
        Copy(start, Marker(0), all, Marker(found).X, Marker(found).Y);
        if (found < 4) Copy(start, PixelRect.FromEdges(0, Row(found + 1).Y, all.Width, 197), all, 0, Row(found + 1).Y);
        Copy(start, PixelRect.FromEdges(140, 200, all.Width, 232), all, 140, 200);
        return all;
    }

    public static PixelImage Recoloured(PixelImage panel, int line, uint colour)
    {
        var area = Marker(line);
        for (var y = area.Y; y < area.Bottom; y++)
        {
            var row = PixelsOf(panel, y).Slice(area.X, area.Width);
            foreach (ref var pixel in row)
            {
                var share = Math.Clamp((PixelImage.Luminance((int)(pixel >> 16 & 0xFF), (int)(pixel >> 8 & 0xFF), (int)(pixel & 0xFF)) - 55) / 145.0, 0, 1);
                if (share > 0.1) pixel = Mix(colour, 0xFF33354A, share);
            }
        }
        return panel;
    }

    public static PixelImage WithShortY(PixelImage panel)
    {
        const int digit = 107, bracket = 113;
        for (var y = 48; y < 68; y++)
        {
            var row = PixelsOf(panel, y);
            var background = row[130];
            row[bracket..(bracket + 8)].ToArray().CopyTo(row[digit..]);
            row[(digit + 8)..(bracket + 8)].Fill(background);
        }
        return panel;
    }

    public static PixelImage WithoutArrow(PixelImage panel, int line)
    {
        GameScene.Fill(panel, new(8, Row(line).Y, 18, 20), 0xFF33354A);
        GameScene.Fill(panel, new(11, Row(line).Y + 5, 11, 11), 0xFFFFFFFF);
        return panel;
    }

    public static PixelImage Turned(PixelImage panel, Rotation rotation)
    {
        const int size = 16;
        var area = new PixelRect(9, FirstRow - size / 2, size, size);
        var arrow = panel.Crop(area);
        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                var (fromX, fromY) = rotation switch
                {
                    Rotation.Rotate90 => (y, size - 1 - x),
                    Rotation.Rotate180 => (size - 1 - x, size - 1 - y),
                    Rotation.Rotate270 => (size - 1 - y, x),
                    _ => (x, y),
                };
                PixelsOf(panel, area.Y + y)[area.X + x] = arrow.Row(fromY)[fromX];
            }
        }
        return panel;
    }

    public static PixelImage Game(int width, int height, PixelImage? panel = null, int x = 0, int y = 0, double scale = 1, string? player = null)
    {
        var frame = new PixelImage(width, height);
        for (var row = 0; row < height; row++)
        {
            var pixels = PixelsOf(frame, row);
            for (var column = 0; column < width; column++) pixels[column] = (column / 90 + row / 70) % 3 == 0 ? 0xFFC79A3E : (column / 90 + row / 70) % 3 == 1 ? 0xFF8F6A24 : 0xFFF2C254;
        }
        GameScene.Fill(frame, new(0, 0, width, (int)(45 * scale)), 0xFF2D2F45);
        if (player is not null) Paste(Scaled(Fixture(player), scale), frame, 0, (int)(72 * scale));
        if (panel is not null) Paste(Scaled(panel, scale), frame, x, y);
        return frame;
    }

    private static PixelRect Row(int line) => new(0, (int)(FirstRow + line * RowPitch - RowPitch / 2), 224, 22);

    private static PixelRect Marker(int line) => new(MarkerLeft, (int)Math.Round(FirstRow + line * RowPitch) - 9, 17, 18);

    private static uint Mix(uint front, uint back, double share)
    {
        uint Channel(int shift) => (uint)Math.Round((front >> shift & 0xFF) * share + (back >> shift & 0xFF) * (1 - share)) << shift;
        return 0xFF000000 | Channel(16) | Channel(8) | Channel(0);
    }

    private static Span<uint> PixelsOf(PixelImage image, int y) => MemoryMarshal.Cast<byte, uint>(image.Bgra.AsSpan(y * image.Stride, image.Stride));

    private static PixelImage Scaled(PixelImage image, double scale) =>
        scale == 1 ? image : ImageConversion.FromBitmap(new TransformedBitmap(ImageConversion.ToBitmap(image), new ScaleTransform(scale, scale)));

    private static void Paste(PixelImage image, PixelImage target, int x, int y) => Copy(image, image.Bounds, target, x, y);

    private static void Copy(PixelImage image, PixelRect area, PixelImage target, int x, int y)
    {
        for (var row = 0; row < area.Height; row++) image.Row(area.Y + row).Slice(area.X, area.Width).CopyTo(PixelsOf(target, y + row)[x..]);
    }
}

internal sealed class FakeHuntDb : HttpMessageHandler
{
    private static readonly string[] Clues = ["Cactus sans épines", "Fer à cheval", "Pioche plantée", "Anneau d'or", "Gravure de tofu", "Gravure de crâne", "Crâne de likrone", "Crâne de likrone dans la glace", "Clef dorée", "Menottes", "Gravure de logo Ankama", "Cairn", "Coquillage à pois", "Gravure de clef", "Rocher crâne", "Obélisque enfoui", "Arbre à épines", "Gravure d'aile", "Squelette d'Ouginak pendu", "Cadran solaire", "Bouton de couture"];

    private readonly Dictionary<(int X, int Y), string[]> maps = new()
    {
        [(12, -61)] = ["Cactus sans épines", "Pioche plantée"],
        [(13, -61)] = ["Anneau d'or", "Fer à cheval"],
        [(15, -61)] = ["Cactus sans épines"],
        [(16, -61)] = ["Pioche plantée"],
        [(20, -61)] = ["Fer à cheval", "Anneau d'or"],
        [(16, -64)] = ["Anneau d'or"],
        [(16, -62)] = ["Gravure de tofu"],
        [(15, -60)] = ["Gravure de crâne"],
    };

    public bool IsOffline { get; set; }

    public List<string> Requests { get; } = [];

    public Dictionary<(int X, int Y), string[]> Maps => maps;

    public Dictionary<(MapPosition From, HuntDirection Direction), (int X, int Y, int Distance, string[] Clues)[]> Paths { get; } = new()
    {
        [(new(13, -65), HuntDirection.Down)] =
        [
            (13, -59, 6, ["Rocher crâne", "Clef dorée", "Fer à cheval"]),
            (13, -60, 5, ["Anneau d'or", "Fer à cheval", "Obélisque enfoui"]),
            (13, -58, 7, ["Arbre à épines", "Cairn", "Clef dorée"]),
            (12, -57, 8, ["Clef dorée", "Coquillage à pois"]),
            (13, -63, 2, ["Arbre à épines", "Fer à cheval", "Gravure d'aile"]),
            (13, -61, 4, ["Anneau d'or", "Fer à cheval"]),
            (13, -64, 1, ["Squelette d'Ouginak pendu", "Fer à cheval", "Pioche plantée"]),
            (13, -62, 3, ["Anneau d'or", "Fer à cheval", "Menottes"]),
        ],
    };

    public ClueBook Book(string file, TimeProvider clock) => new(new DofusDbClient(new HttpClient(this)), new(file), clock);

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Requests.Add(request.RequestUri!.PathAndQuery);
        if (IsOffline) throw new HttpRequestException("offline");
        var query = System.Web.HttpUtility.ParseQueryString(request.RequestUri.Query);
        if (request.RequestUri.AbsolutePath == "/point-of-interest") return Reply(new { data = Clues.Select(clue => new { id = IdOf(clue), name = new { fr = clue } }), total = Clues.Length });

        var from = new MapPosition(int.Parse(query["x"]!), int.Parse(query["y"]!));
        var direction = (HuntDirection)int.Parse(query["direction"]!);
        if (Paths.TryGetValue((from, direction), out var path)) return Reply(new { data = path.Select(map => new { posX = map.X, posY = map.Y, distance = map.Distance, pois = map.Clues.Select(clue => new { id = IdOf(clue), name = new { fr = clue } }) }), total = path.Length });
        var found = maps.Select(map => (map.Key, map.Value, Distance: from.MapsTo(new(map.Key.X, map.Key.Y), direction))).Where(map => map.Distance <= 10).OrderByDescending(map => map.Distance).ToList();
        if (found.Count == 0) return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
        return Reply(new { data = found.Select(map => new { posX = map.Key.X, posY = map.Key.Y, distance = map.Distance, pois = map.Value.Select(clue => new { id = IdOf(clue), name = new { fr = clue } }) }), total = found.Count });
    }

    private static int IdOf(string clue) => 850 + Array.IndexOf(Clues, clue);

    private static Task<HttpResponseMessage> Reply<T>(T content) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(JsonSerializer.Serialize(content)) });
}
