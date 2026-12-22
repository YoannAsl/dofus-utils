namespace AtelierDofus.Core.Breeding;

public enum NameRole
{
    Male,
    Female,
    Baby,
}

public sealed record QueuedName(NameRole Role, string Name, int? Pairing);

public sealed class NameQueue(StablePlan plan, MountFamily family)
{
    private readonly IReadOnlyList<PlanStep> steps = [.. PlanOrder.Of(plan, family).Steps];

    public StablePlan Plan => plan;

    public QueuedName? Step(QueuedName? current, IReadOnlySet<int> done, int direction)
    {
        var slots = Open(done).SelectMany(step => new QueuedName[] { new(NameRole.Male, step.Pairing.Male, step.Index), new(NameRole.Female, step.Pairing.Female, step.Index) }).ToList();
        if (slots.Count == 0) return null;
        var position = current is null or { Role: NameRole.Baby } ? -1 : slots.FindIndex(slot => slot.Role == current.Role && slot.Pairing == current.Pairing);
        if (position < 0) return direction > 0 ? slots[0] : slots[^1];
        return slots[(position + direction + slots.Count) % slots.Count];
    }

    public QueuedName? AfterPaste(QueuedName? current, IReadOnlySet<int> done, string pasted) =>
        current is null or { Role: NameRole.Female } || current.Name != pasted ? null : Step(current, done, 1);

    public QueuedName Find(string name, IReadOnlySet<int> done)
    {
        var step = Open(done).FirstOrDefault(step => step.Pairing.Pair.Contains(name));
        return step is null ? new(NameRole.Baby, name, null) : new(step.Pairing.Male == name ? NameRole.Male : NameRole.Female, name, step.Index);
    }

    private IEnumerable<PlanStep> Open(IReadOnlySet<int> done) => steps.Where(step => !done.Contains(step.Index));
}
