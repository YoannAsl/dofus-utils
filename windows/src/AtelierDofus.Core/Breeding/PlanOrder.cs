using AtelierDofus.Core.Text;

namespace AtelierDofus.Core.Breeding;

public sealed record PlanStep(Pairing Pairing, int Index);

public sealed record PlanTarget(string Name, int Count);

public sealed record PlanGroup(int Generation, IReadOnlyList<PlanStep> Steps, IReadOnlyList<PlanTarget> Targets);

public sealed record PlanOrder(IReadOnlyList<PlanGroup> Groups, IReadOnlyList<PlanStep> FinalSteps)
{
    private const string UnknownTarget = "?";

    public IEnumerable<PlanStep> Steps => Groups.SelectMany(group => group.Steps).Concat(FinalSteps);

    public static PlanOrder Of(StablePlan plan, MountFamily family)
    {
        PlanStep[] steps = [.. plan.Pairings.Select((pairing, index) => new PlanStep(pairing, index))];
        var groups = steps
            .Where(step => !step.Pairing.Final)
            .GroupBy(step => GenerationOf(step.Pairing.Target, family))
            .OrderByDescending(group => group.Key)
            .Select(group => GroupOf(group, family));
        return new([.. groups], [.. steps.Where(step => step.Pairing.Final)]);
    }

    private static PlanGroup GroupOf(IGrouping<int, PlanStep> steps, MountFamily family)
    {
        var targets = steps
            .GroupBy(step => step.Pairing.Target ?? "")
            .Select(target => (Steps: target.ToList(), Name: family.Colour(target.Key)?.Label ?? UnknownTarget))
            .OrderByDescending(target => target.Steps.Count)
            .ThenBy(target => target.Name, French.Alphabetical)
            .ToList();
        return new(steps.Key, [.. targets.SelectMany(target => target.Steps)], [.. targets.Select(target => new PlanTarget(target.Name, target.Steps.Count))]);
    }

    private static int GenerationOf(string? colour, MountFamily family) => colour is null ? 0 : family.Colour(colour)?.Generation ?? 0;
}
