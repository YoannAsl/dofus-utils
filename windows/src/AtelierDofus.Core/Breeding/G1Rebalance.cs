using AtelierDofus.Core.Text;

namespace AtelierDofus.Core.Breeding;

internal static class G1Rebalance
{
    private const int ReasonsShown = 3;

    public static (IReadOnlyList<G1ToAdd> ToAdd, string? Note) For(StepInput input, StepDecision decision, CancellationToken cancellation)
    {
        var purchases = G1Purchases.Of(input, decision.Solution, cancellation);
        StableDiagnosis? diagnosis = null;
        try
        {
            diagnosis = StableDiagnosis.Of(input, cancellation);
        }
        catch (PlannerException)
        {
        }
        var advice = diagnosis is not null ? Merge(input.Graph, purchases, diagnosis)
            : purchases.Count > 0 ? purchases
            : [.. input.Graph.Bases.Select(node => new G1Advice(node, 0, 0, "diagnostic impossible à cette étape"))];
        IReadOnlyList<G1ToAdd> toAdd = [.. advice.Where(line => line.Count > 0).Select(line => new G1ToAdd(input.Graph.Colours[line.Node].Id, line.Females, line.Males, line.Why))];
        return (toAdd, toAdd.Count > 0 ? Summary(diagnosis) : advice[0].Why);
    }

    private static string? Summary(StableDiagnosis? diagnosis)
    {
        if (diagnosis is not { IdleNow: > 0 and var idle }) return null;
        List<string> parts = [$"{idle} {French.Plural(idle, "monture")} sans partenaire possible aujourd'hui"];
        if (diagnosis.Unlocked > 0) parts.Add($"les G1 conseillées en débloquent {diagnosis.Unlocked}");
        if (diagnosis.StillIdle.Sum(entry => entry.Count) is > 0 and var stillIdle) parts.Add($"{stillIdle} attendent d'abord la naissance de leur partenaire");
        return $"{string.Join(" ; ", parts)}.";
    }

    private static IReadOnlyList<G1Advice> Merge(BreedingGraph graph, IReadOnlyList<G1Advice> purchases, StableDiagnosis diagnosis)
    {
        List<G1Advice> lines = [.. graph.Bases.Select(node => MergeLine(graph, purchases.FirstOrDefault(line => line.Node == node) ?? new(node, 0, 0, ""), diagnosis))];
        var stillIdle = string.Join(", ", diagnosis.StillIdle.Take(ReasonsShown).Select(entry => $"{entry.Count} {graph.Label(entry.Node)} {entry.Sex.Symbol()} (il leur faut {string.Join(" ou ", entry.Needs.Take(ReasonsShown).Select(graph.Label))})"));
        if (lines.Sum(line => line.Count) == 0)
        {
            var why = stillIdle.Length > 0
                ? $"aucune G1 à ajouter : une G1 ne donnerait de partenaire à aucune monture ; restent sans partenaire, et il faut d'abord faire naître leur partenaire : {stillIdle}"
                : "étable équilibrée : chaque monture a un partenaire possible, aucune G1 ne vaut plus qu'une capture ordinaire";
            return [.. lines.Select(line => line with { Why = why })];
        }
        return lines;
    }

    private static G1Advice MergeLine(BreedingGraph graph, G1Advice purchase, StableDiagnosis diagnosis)
    {
        var forFemales = diagnosis.Needs.FirstOrDefault(need => need.Node == purchase.Node && need.Sex == Sex.Female);
        var forMales = diagnosis.Needs.FirstOrDefault(need => need.Node == purchase.Node && need.Sex == Sex.Male);
        G1Need[] needs = [.. new[] { forFemales, forMales }.OfType<G1Need>()];
        List<string> reasons = [.. needs.Select(need => DirectReason(graph, need, diagnosis)).OfType<string>()];
        foreach (var crafted in needs.SelectMany(need => need.ForCrafting.Select(entry => entry.Crafted)).Distinct())
        {
            reasons.Add(CraftingReason(graph, diagnosis.Crafted.First(gate => gate.Node == crafted), CountFor(forFemales, crafted), CountFor(forMales, crafted)));
        }
        if (purchase.Females > (forFemales?.Count ?? 0) || purchase.Males > (forMales?.Count ?? 0))
        {
            reasons.Add($"le plan en voudrait {purchase.Females} {Sex.Female.Symbol()} {purchase.Males} {Sex.Male.Symbol()} : {purchase.Why}");
        }
        return new(purchase.Node, Math.Max(purchase.Females, forFemales?.Count ?? 0), Math.Max(purchase.Males, forMales?.Count ?? 0), reasons.Count > 0 ? string.Join(" ; ", reasons) : "rien à ajouter");
    }

    private static int CountFor(G1Need? need, int crafted) => need?.ForCrafting.Where(entry => entry.Crafted == crafted).Sum(entry => entry.Count) ?? 0;

    private static string? DirectReason(BreedingGraph graph, G1Need need, StableDiagnosis diagnosis)
    {
        var direct = need.Count - need.ForCrafting.Sum(entry => entry.Count);
        if (direct <= 0) return null;
        var partners = need.Partners
            .Where(entry => diagnosis.Crafted.All(gate => gate.Node != entry.Partner))
            .Take(ReasonsShown)
            .Select(entry => $"{Rounding.Whole(entry.Count)} {graph.Label(entry.Partner)} {need.Sex.Other().Symbol()} (pour faire {graph.Label(entry.Child)})");
        return $"{direct} {need.Sex.Symbol()} {(direct > 1 ? "donnent" : "donne")} tout de suite un partenaire à des montures qui n'en ont aucun : {string.Join(", ", partners)}";
    }

    private static string CraftingReason(BreedingGraph graph, CraftedPartner crafted, int females, int males)
    {
        var partners = crafted.Partners
            .GroupBy(entry => entry.Partner)
            .Select(group => (Partner: group.Key, Count: group.Sum(entry => entry.Count)))
            .OrderByDescending(entry => entry.Count)
            .Take(ReasonsShown)
            .Select(entry => $"{Rounding.Whole(entry.Count)} {graph.Label(entry.Partner)}");
        return $"{females} {Sex.Female.Symbol()} + {males} {Sex.Male.Symbol()} pour fabriquer en 2 étapes ({crafted.Attempts} tentatives {graph.Label(crafted.Recipe.First)} × {graph.Label(crafted.Recipe.Second)}) les {crafted.Count} {graph.Label(crafted.Node)} qui manquent comme partenaires à {string.Join(", ", partners)}";
    }
}
