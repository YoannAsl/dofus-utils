using AtelierDofus.Core.Imaging;
using AtelierDofus.Core.Items;
using AtelierDofus.Core.Text;

namespace AtelierDofus.Core.TreasureHunts;

public enum HuntProblem
{
    StepUnread,
    StartUnread,
    AttemptsUnread,
    LinesUnread,
    MarkersDisagree,
}

public enum HuntMarker
{
    White,
    Yellow,
    Blue,
    OtherColour,
}

public enum HuntStatus
{
    Unknown,
    Validated,
    UnderWay,
}

public sealed record HuntLine(IReadOnlyList<string> Readings, HuntDirection? Direction, HuntMarker Marker, HuntStatus? Status = null)
{
    private const int LettersThatMayDiffer = 1;

    public string Text => Readings[0];

    public bool IsFound => Marker != HuntMarker.White;

    public bool IsValidated => (Marker, Status) == (HuntMarker.Blue, HuntStatus.Validated);

    public bool IsUnusual => !IsValidated && (Status is HuntStatus.Unknown or HuntStatus.Validated || Marker is HuntMarker.Blue or HuntMarker.OtherColour);

    public bool HasSameNameAs(HuntLine other) =>
        Readings.Any(mine => other.Readings.Any(theirs => EditDistance.Between(ItemNameIndex.KeyOf(mine), ItemNameIndex.KeyOf(theirs)) <= LettersThatMayDiffer));
}

public sealed record HuntPanel(int Step, int Steps, MapPosition Start, IReadOnlyList<HuntLine> Lines, int? AttemptsLeft, bool HasHiddenClues = false)
{
    public bool IsFight => Lines.Count == 0;

    public int? CurrentLine => Lines.Index().Where(line => !line.Item.IsFound).Select(line => (int?)line.Index).FirstOrDefault();

    public bool MarkersAgreeWithClues => CurrentLine is { } current ? current == Lines.Count - 1 : !HasHiddenClues;

    public bool HasSameLayoutAs(HuntPanel other) =>
        (Step, Steps, Start, AttemptsLeft, HasHiddenClues) == (other.Step, other.Steps, other.Start, other.AttemptsLeft, other.HasHiddenClues)
        && Lines.Select(line => (line.Direction, line.Marker)).SequenceEqual(other.Lines.Select(line => (line.Direction, line.Marker)));

    public bool ShowsTheSameAs(HuntPanel other) => HasSameLayoutAs(other) && Lines.Zip(other.Lines).All(pair => pair.First.HasSameNameAs(pair.Second) && pair.First.IsUnusual == pair.Second.IsUnusual);
}

public sealed record HuntReading(PixelRect Region, HuntPanel? Panel, HuntProblem? Problem, bool ShowsOnlyThePanel = true);
