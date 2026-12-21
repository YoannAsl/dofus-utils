namespace AtelierDofus.Core.Breeding;

internal sealed record Recipe(int First, int Second, int Child);

internal sealed record Operation(int Female, int Male, int Child);

internal sealed class BreedingGraph
{
    private const int LastGeneration = 10;

    public BreedingGraph(MountFamily family)
    {
        Colours = family.Colours;
        var seen = new HashSet<(int, int)>();
        Recipes =
        [
            .. family.Colours.SelectMany(colour => colour.Recipes.Select(recipe => new Recipe(recipe.First.Index, recipe.Second.Index, colour.Index)))
                .Where(recipe => seen.Add((Math.Min(recipe.First, recipe.Second), Math.Max(recipe.First, recipe.Second)))),
        ];
        Operations = [.. Recipes.SelectMany(OperationsOf)];
        UsesOf = [.. Enumerable.Range(0, Count).Select(node => Recipes.Where(recipe => recipe.First == node || recipe.Second == node).ToArray())];
        Bases = [.. Enumerable.Range(0, Count).Where(node => Colours[node].Generation == 1)];
        IsExit = [.. Colours.Select(colour => colour.Generation >= LastGeneration)];
    }

    public IReadOnlyList<MountColour> Colours { get; }
    public int Count => Colours.Count;
    public IReadOnlyList<Recipe> Recipes { get; }
    public IReadOnlyList<Operation> Operations { get; }
    public IReadOnlyList<Recipe[]> UsesOf { get; }
    public IReadOnlyList<int> Bases { get; }
    public bool[] IsExit { get; }

    public int Generation(int node) => Colours[node].Generation;

    public string Label(int node) => Colours[node].Label;

    public double Genetons(int node) => 1 << (Generation(node) - 1);

    public double Genetons(Operation operation) => Genetons(operation.Female) + Genetons(operation.Male);

    public bool[] AncestorsOf(bool[] wanted)
    {
        var marked = (bool[])wanted.Clone();
        var parents = Recipes.ToLookup(recipe => recipe.Child);
        var pending = new Stack<int>(Enumerable.Range(0, Count).Where(node => wanted[node]));
        while (pending.TryPop(out var node))
        {
            foreach (var parent in parents[node].SelectMany(recipe => new[] { recipe.First, recipe.Second }))
            {
                if (marked[parent]) continue;
                marked[parent] = true;
                pending.Push(parent);
            }
        }
        return marked;
    }

    private static IEnumerable<Operation> OperationsOf(Recipe recipe)
    {
        yield return new(recipe.First, recipe.Second, recipe.Child);
        if (recipe.First != recipe.Second) yield return new(recipe.Second, recipe.First, recipe.Child);
    }
}
