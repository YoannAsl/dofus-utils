namespace AtelierDofus.Core.Harebourg;

public enum LifeRange
{
    From100To90,
    From89To75,
    From74To45,
    From44To30,
    From29To0,
}

public readonly record struct SpellGuide(RoomCell Landing, RoomCell Aim)
{
    public bool IsOneCell => Landing == Aim;
}

public sealed class HarebourgFight
{
    private const int QuartersInATurn = 4;

    private RoomCell? seenOnce;
    private RoomCell? lastFound;

    public RoomCell? Player { get; private set; }
    public LifeRange Life { get; private set; }
    public int MeleeHits { get; private set; }

    private int Quarters => Life switch
    {
        LifeRange.From74To45 => 2,
        LifeRange.From89To75 or LifeRange.From44To30 => 1,
        _ => -1,
    } - MeleeHits;

    public bool MarkPlayer(RoomCell cell)
    {
        if (HarebourgRoom.GroundAt(cell) != Ground.Floor) return false;
        Player = cell;
        return true;
    }

    public bool NoteSeen(RoomCell? cell)
    {
        var isSure = cell is not null && cell == seenOnce && cell != lastFound;
        seenOnce = cell;
        if (!isSure) return false;
        lastFound = cell;
        return MarkPlayer(cell!.Value);
    }

    public void StartTurn(LifeRange life) => (Life, MeleeHits) = (life, 0);

    public void AddMeleeHit() => MeleeHits++;

    public void ClearMeleeHits() => MeleeHits = 0;

    public SpellGuide? GuideFor(RoomCell cell) =>
        Player is { } player && cell != player && HarebourgRoom.GroundAt(cell) == Ground.Floor ? new(Turn(player, cell, -Quarters), Turn(player, cell, Quarters)) : null;

    private static RoomCell Turn(RoomCell center, RoomCell cell, int quarters)
    {
        var (across, down) = (cell.Column - center.Column, cell.Row - center.Row);
        for (var left = (quarters % QuartersInATurn + QuartersInATurn) % QuartersInATurn; left > 0; left--) (across, down) = (-down, across);
        return new(center.Column + across, center.Row + down);
    }
}

public sealed class HarebourgFights
{
    private readonly Dictionary<nint, HarebourgFight> fights = [];

    public HarebourgFight In(nint window) => fights.TryGetValue(window, out var fight) ? fight : fights[window] = new();

    public void ForgetClosed(Func<nint, bool> isOpen)
    {
        foreach (var window in fights.Keys.Where(window => !isOpen(window)).ToList()) fights.Remove(window);
    }
}
