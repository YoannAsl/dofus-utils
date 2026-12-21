using System.Globalization;
using AtelierDofus.Core.Text;

namespace AtelierDofus.Core.Breeding;

internal sealed record G1Advice(int Node, int Females, int Males, string Why)
{
    public int Count => Females + Males;
}

internal static class G1Purchases
{
    private const double Margin = 0.15;

    public static IReadOnlyList<G1Advice> Of(StepInput input, HorizonSolution current, CancellationToken cancellation)
    {
        var graph = input.Graph;
        var captureValue = Math.Max(0, graph.Bases.Max(node => Sexes.Both.Max(sex => current.ValueOfOneMore(node, sex, from: 1))));
        var price = captureValue / HorizonModel.Discount * (1 + Margin) + 1e-6;
        var most = Math.Max(10, input.MountCount);
        List<(int Node, Sex Sex)> offers = [.. graph.Bases.SelectMany(node => Sexes.Both.Select(sex => (node, sex)))];
        var improved = current.With([.. offers.Select(offer => current.PurchaseOf(offer.Node, offer.Sex, price, most))], cancellation);
        if (improved.Solution.Status != LpStatus.Optimal) return [];

        var firstPurchase = improved.Solution.X.Length - offers.Count;
        var bought = offers.Index().Where(offer => improved.Solution.X[firstPurchase + offer.Index] > 0.5).ToDictionary(offer => offer.Item, offer => improved.Solution.X[firstPurchase + offer.Index]);
        if (bought.Count == 0) return [.. graph.Bases.Select(node => new G1Advice(node, 0, 0, "étable équilibrée : aucune G1 ne vaut plus qu'une capture ordinaire"))];

        var comparison = new Comparison(input, current, improved, bought, captureValue);
        return [.. graph.Bases.Select(comparison.AdviceFor)];
    }

    private sealed class Comparison(StepInput input, HorizonSolution before, HorizonSolution after, Dictionary<(int Node, Sex Sex), double> bought, double captureValue)
    {
        private readonly BreedingGraph graph = input.Graph;
        private readonly Dictionary<(int, Sex), double> usedBefore = Used(before);
        private readonly Dictionary<(int, Sex), double> usedAfter = Used(after);
        private readonly double[] bornBefore = Births(input, before);
        private readonly double[] bornAfter = Births(input, after);

        public G1Advice AdviceFor(int node)
        {
            var females = (int)Rounding.Whole(bought.GetValueOrDefault((node, Sex.Female)));
            var males = (int)Rounding.Whole(bought.GetValueOrDefault((node, Sex.Male)));
            if (females + males == 0) return new(node, 0, 0, "rien à ajouter");
            List<string> reasons = [];
            if (females > 0 && Unlocked(node, Sex.Female) is { } forMales) reasons.Add(forMales);
            if (males > 0 && Unlocked(node, Sex.Male) is { } forFemales) reasons.Add(forFemales);
            if (reasons.Count == 0 && MoreBirths() is { } births) reasons.Add(births);
            var valueNow = Math.Max(before.ValueOfOneMore(node, Sex.Female, from: 0), before.ValueOfOneMore(node, Sex.Male, from: 0));
            var unit = input.Missing is null ? "génétons" : "cibles·étapes";
            reasons.Add($"valeur d'une {graph.Label(node)} de plus maintenant : {Tenths(valueNow)} {unit}, contre {Tenths(captureValue)} pour une capture ordinaire (seuil d'achat {Tenths(captureValue / HorizonModel.Discount * (1 + Margin))})");
            return new(node, females, males, string.Join(" ; ", reasons));
        }

        private string? Unlocked(int node, Sex sex)
        {
            var other = sex.Other();
            var best = PartnersOf(node, sex)
                .Select(entry => (entry.Partner, entry.Child, Gain: usedAfter.GetValueOrDefault((entry.Partner, other)) - usedBefore.GetValueOrDefault((entry.Partner, other))))
                .Where(entry => entry.Gain > 0.5 && !bought.ContainsKey((entry.Partner, other)))
                .OrderByDescending(entry => entry.Gain)
                .Cast<(int Partner, int Child, double Gain)?>()
                .FirstOrDefault();
            if (best is not var (partner, child, gain)) return null;
            return $"débloque {Rounding.Whole(gain)} {graph.Label(partner)} {other.Symbol()} sans {(sex == Sex.Female ? "femelle" : "mâle")} disponible (pour faire {graph.Label(child)})";
        }

        private IEnumerable<(int Partner, int Child, double Amount)> PartnersOf(int node, Sex sex) => after.Model.PlannedAt(0)
            .Select(planned => (planned.Operation, Amount: after.Amount(planned)))
            .Where(entry => entry.Amount >= 1e-6 && (sex == Sex.Female ? entry.Operation.Female : entry.Operation.Male) == node)
            .Select(entry => (sex == Sex.Female ? entry.Operation.Male : entry.Operation.Female, entry.Operation.Child, entry.Amount))
            .OrderByDescending(entry => entry.Amount);

        private string? MoreBirths()
        {
            var best = -1;
            var bestScore = 0.0;
            for (var node = 0; node < graph.Count; node++)
            {
                var score = (bornAfter[node] - bornBefore[node]) * graph.Generation(node);
                if (graph.Generation(node) >= 2 && score > bestScore) (best, bestScore) = (node, score);
            }
            return best < 0 ? null : $"fait naître {Tenths(bornAfter[best] - bornBefore[best])} {graph.Label(best)} de plus sur l'horizon du plan";
        }

        private static Dictionary<(int, Sex), double> Used(HorizonSolution solution)
        {
            var used = new Dictionary<(int, Sex), double>();
            foreach (var planned in solution.Model.PlannedAt(0))
            {
                var amount = solution.Amount(planned);
                if (amount < 1e-9) continue;
                foreach (var key in new[] { (planned.Operation.Female, Sex.Female), (planned.Operation.Male, Sex.Male) }) used[key] = used.GetValueOrDefault(key) + amount;
            }
            return used;
        }

        private static double[] Births(StepInput input, HorizonSolution solution)
        {
            var born = new double[input.Graph.Count];
            for (var step = 0; step < solution.Model.Steps; step++)
            {
                foreach (var planned in solution.Model.PlannedAt(step)) born[planned.Operation.Child] += input.Chance * solution.Amount(planned);
            }
            return born;
        }

        private static string Tenths(double value) => (Rounding.Whole(value * 10) / 10 + 0).ToString(CultureInfo.InvariantCulture);
    }
}
