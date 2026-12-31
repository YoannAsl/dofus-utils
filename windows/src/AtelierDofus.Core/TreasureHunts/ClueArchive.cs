using System.Text.Json;

namespace AtelierDofus.Core.TreasureHunts;

public sealed record KeptAnswer<T>(T Value, DateTimeOffset AnsweredAt);

public sealed class ClueArchive(string file)
{
    private const int CurrentFormat = 1;

    private readonly Dictionary<(MapPosition From, HuntDirection Direction), KeptAnswer<IReadOnlyList<HuntMap>>> maps = [];
    private bool isLoaded;

    public KeptAnswer<IReadOnlyList<HuntClue>>? Clues { get; private set; }

    public KeptAnswer<IReadOnlyList<HuntMap>>? MapsFrom(MapPosition from, HuntDirection direction) => maps.GetValueOrDefault((from, direction));

    public async Task LoadAsync()
    {
        if (isLoaded) return;
        isLoaded = true;
        try
        {
            if (JsonSerializer.Deserialize<SavedAnswers>(await File.ReadAllBytesAsync(file).ConfigureAwait(false)) is not { Format: CurrentFormat } saved) return;
            if (saved.Clues is { Count: > 0 } clues && clues.TrueForAll(clue => clue?.Name is not null)) Clues = new(clues, saved.CluesAnsweredAt);
            foreach (var line in saved.Lines ?? [])
            {
                if (line?.Maps?.TrueForAll(map => map?.Clues is not null) != true) continue;
                var known = line.Maps.Select(map => HuntMap.On(line.From, line.Direction, map.Position, map.Distance, map.Clues!)).OfType<HuntMap>().ToList();
                if (known.Count < line.Maps.Count || known.Count > 0 && !HuntMap.AreTowards(known, line.From, line.Direction)) continue;
                maps[(line.From, line.Direction)] = new(known, line.AnsweredAt);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
        }
    }

    public Task KeepAsync(KeptAnswer<IReadOnlyList<HuntClue>> answer)
    {
        Clues = answer;
        return SaveAsync();
    }

    public Task KeepAsync(MapPosition from, HuntDirection direction, KeptAnswer<IReadOnlyList<HuntMap>> answer)
    {
        maps[(from, direction)] = answer;
        return SaveAsync();
    }

    private async Task SaveAsync()
    {
        try
        {
            var lines = maps.Select(line => new SavedLine(line.Key.From.X, line.Key.From.Y, line.Key.Direction, line.Value.AnsweredAt, [.. line.Value.Value.Select(map => new SavedMap(map.Position.X, map.Position.Y, map.Distance, map.Clues))])).ToList();
            var content = JsonSerializer.SerializeToUtf8Bytes(new SavedAnswers(CurrentFormat, Clues?.AnsweredAt ?? default, Clues?.Value.ToList(), lines));
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            var partial = file + ".partiel";
            await File.WriteAllBytesAsync(partial, content).ConfigureAwait(false);
            File.Move(partial, file, overwrite: true);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            System.Diagnostics.Trace.TraceWarning($"Indices de chasse : {error.Message}");
        }
    }

    private sealed record SavedAnswers(int Format, DateTimeOffset CluesAnsweredAt, List<HuntClue>? Clues, List<SavedLine>? Lines);

    private sealed record SavedLine(int X, int Y, HuntDirection Direction, DateTimeOffset AnsweredAt, List<SavedMap>? Maps)
    {
        [System.Text.Json.Serialization.JsonIgnore]
        public MapPosition From => new(X, Y);
    }

    private sealed record SavedMap(int X, int Y, int? Distance, IReadOnlyList<int>? Clues)
    {
        [System.Text.Json.Serialization.JsonIgnore]
        public MapPosition Position => new(X, Y);
    }
}
