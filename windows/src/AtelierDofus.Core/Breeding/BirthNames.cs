using AtelierDofus.Core.Storage;

namespace AtelierDofus.Core.Breeding;

public sealed record LoggedBirth(int Id, MountFamily Family, BirthReading? Reading, string? Remark, string? Copied);

public sealed class BirthNames
{
    private const int LogSize = 8;
    private const string CopyFailed = "Copie impossible : presse-papiers occupé.";

    private readonly StableStore stables;
    private readonly Func<string, bool> copy;
    private readonly Dictionary<int, SeenCard> seenCards = [];
    private Litter litter = new(0);
    private NameQueue? queue;
    private int lastEntry;

    public BirthNames(StableStore stables, Func<string, bool> copy)
    {
        this.stables = stables;
        this.copy = copy;
        stables.Changed += FollowPlan;
    }

    public event Action? Changed;
    public event Action<string>? Announced;

    public MountFamily Family { get; private set; } = MountFamily.Dragodinde;
    public bool IsListening { get; private set; }
    public QueuedName? Queued { get; private set; }
    public IReadOnlyList<LoggedBirth> Log { get; private set; } = [];

    private HashSet<int> Done => [.. stables.Of(Family).Done];

    public void Listen(MountFamily family)
    {
        IsListening = true;
        Family = family;
        queue = QueueOf(stables.Of(family).Plan);
        StartOver();
    }

    public void Stop()
    {
        IsListening = false;
        Queued = null;
        Changed?.Invoke();
    }

    public void Step(int direction)
    {
        if (!IsListening || queue is null) return;
        if (queue.Step(Queued, Done, direction) is { } next) Put(next);
        else Announced?.Invoke("Tous les accouplements du plan sont faits.");
    }

    public void NotePaste(string text)
    {
        if (!IsListening) return;
        if (Queued is { Role: NameRole.Baby } baby && baby.Name == text && litter.Waiting.TryPeek(out var twin))
        {
            if (!Put(baby with { Name = twin })) return;
            litter.Waiting.Dequeue();
            litter.Copied = twin;
            Announced?.Invoke($"Nom du jumeau copié · {twin}");
            return;
        }
        if (queue?.AfterPaste(Queued, Done, text) is { } next) Put(next);
    }

    public void Follow(string name, int? pairing = null, Sex? sex = null)
    {
        if (!IsListening) return;
        var done = Done;
        if (pairing is { } index && sex is { } parent && queue is not null && !done.Contains(index)) Queued = new(parent == Sex.Male ? NameRole.Male : NameRole.Female, name, index);
        else if (Queued?.Name != name) Queued = queue?.Find(name, done) ?? new(NameRole.Baby, name, null);
        Changed?.Invoke();
    }

    public void Note(BirthSighting birth)
    {
        if (!IsListening) return;
        if (birth.Litter != litter.Id) litter = new(birth.Litter);
        var seen = seenCards.GetValueOrDefault(birth.Card);
        var entry = Enter(birth, seen);
        Log = [.. Log.Where(logged => logged.Id != entry.Id).Prepend(entry).Take(LogSize)];
        Announced?.Invoke(entry.Copied is { } name ? $"Nom copié · {name}" : entry.Remark!);
        Changed?.Invoke();
    }

    private LoggedBirth Enter(BirthSighting birth, SeenCard? seen)
    {
        var entry = new LoggedBirth(seen?.Entry ?? ++lastEntry, Family, null, null, null);
        var before = Done;
        var tickedBySibling = seen?.Pairing ?? litter.Pairing;
        var done = tickedBySibling is { } ticked ? [.. before.Except([ticked])] : before;
        BirthReading reading;
        try
        {
            reading = BirthReading.Of(birth, Family, queue?.Plan.Pairings ?? [], done, tickedBySibling ?? Queued?.Pairing);
        }
        catch (UnreadableBirthException error)
        {
            return entry with { Remark = $"Naissance vue, mais {error.Message}." };
        }

        entry = entry with { Reading = reading };
        Tick(birth.Card, entry.Id, reading.Pairing, seen, before);
        litter.Pairing ??= reading.Pairing;
        if (reading.Sex is not { } sex) return entry with { Remark = "Sexe du petit illisible : choisis le nom ci-dessous." };

        var name = reading.NameOf(sex);
        if (litter.Copied is { } sibling && litter.CopiedCard != birth.Card)
        {
            litter.Waiting.Enqueue(name);
            return entry with { Remark = $"Jumeau : {name} sera copié quand tu auras collé {sibling}." };
        }
        if (!copy(name)) return entry with { Remark = CopyFailed };
        (litter.Copied, litter.CopiedCard) = (name, birth.Card);
        Queued = new(NameRole.Baby, name, reading.Pairing);
        return entry with { Copied = name };
    }

    private void Tick(int card, int entry, int? pairing, SeenCard? seen, HashSet<int> done)
    {
        if (seen is { IsTicked: true, Pairing: { } other } && other != pairing) stables.SetDone(Family, other, false);
        var isTicked = pairing is { } index && (seen is not null && seen.Pairing == index ? seen.IsTicked : !done.Contains(index));
        seenCards[card] = new(entry, pairing, isTicked);
        if (pairing is { } current) stables.SetDone(Family, current, true);
    }

    private bool Put(QueuedName next)
    {
        var isCopied = copy(next.Name);
        if (isCopied) Queued = next;
        else Announced?.Invoke(CopyFailed);
        Changed?.Invoke();
        return isCopied;
    }

    private void FollowPlan()
    {
        if (!IsListening || ReferenceEquals(stables.Of(Family).Plan, queue?.Plan)) return;
        queue = QueueOf(stables.Of(Family).Plan);
        StartOver();
    }

    private void StartOver()
    {
        seenCards.Clear();
        litter = new(0);
        Queued = queue?.Step(null, Done, 1) is { } first && copy(first.Name) ? first : null;
        Changed?.Invoke();
    }

    private NameQueue? QueueOf(StablePlan? plan) => plan is null ? null : new(plan, Family);

    private sealed record SeenCard(int Entry, int? Pairing, bool IsTicked);

    private sealed class Litter(int id)
    {
        public int Id => id;
        public int? Pairing { get; set; }
        public string? Copied { get; set; }
        public int CopiedCard { get; set; }
        public Queue<string> Waiting { get; } = [];
    }
}
