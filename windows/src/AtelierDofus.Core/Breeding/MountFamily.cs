using AtelierDofus.Core.Items;
using AtelierDofus.Core.Text;

namespace AtelierDofus.Core.Breeding;

public sealed class MountColour(int index, string id, string label, int generation, string? code)
{
    public int Index { get; } = index;
    public string Id { get; } = id;
    public string Label { get; } = label;
    public int Generation { get; } = generation;
    public string? Code { get; } = code;
    public IReadOnlyList<MountRecipe> Recipes { get; internal set; } = [];
    public bool IsSolid => Generation % 2 == 1;

    public override string ToString() => Id;
}

public sealed record MountRecipe(MountColour First, MountColour Second);

public sealed class MountFamily
{
    private readonly Dictionary<string, MountColour> byId;
    private readonly Dictionary<string, MountColour> byType = [];
    private readonly Dictionary<MountColour, string> typeOf = [];
    private readonly Dictionary<(int, int), MountColour> childOf = [];
    private readonly List<string> types = [];

    private MountFamily(string id, string label, IReadOnlyList<ColourRow> rows)
    {
        Id = id;
        Label = label;
        Colours = [.. rows.Select((row, index) => new MountColour(index, row.Id, row.Label, row.Generation, row.Code))];
        byId = Colours.ToDictionary(colour => colour.Id);
        foreach (var (colour, row) in Colours.Zip(rows))
        {
            colour.Recipes = [.. row.Recipes.Select(recipe => new MountRecipe(byId[recipe[0]], byId[recipe[1]]))];
            foreach (var recipe in colour.Recipes) childOf[PairOf(recipe.First, recipe.Second)] = colour;
        }
        foreach (var colour in Colours)
        {
            typeOf[colour] = string.Concat(CodesOf(colour).Order(StringComparer.Ordinal));
            byType.Add(typeOf[colour], colour);
            types.Add(typeOf[colour]);
        }
        foreach (var type in types.ToList())
        {
            var swapped = type[2..] + type[..2];
            if (byType.TryAdd(swapped, byType[type])) types.Add(swapped);
        }
        Codes = [.. Colours.Where(colour => colour.IsSolid).OrderBy(colour => colour.Generation).ThenBy(colour => colour.Label, French.Alphabetical)];
        Generations = [.. Colours.GroupBy(colour => colour.Generation).OrderBy(group => group.Key)];
        Graph = new(this);
    }

    public static IReadOnlyList<MountFamily> All { get; } = Load();
    public static MountFamily Dragodinde => All[0];
    public static MountFamily Muldo => All[1];
    public static MountFamily Volkorne => All[2];

    public string Id { get; }
    public string Label { get; }
    public IReadOnlyList<MountColour> Colours { get; }
    public IReadOnlyList<MountColour> Codes { get; }
    public IReadOnlyList<IGrouping<int, MountColour>> Generations { get; }
    public IReadOnlyList<string> Types => types;
    internal BreedingGraph Graph { get; }

    public static MountFamily? Find(string id) => All.FirstOrDefault(family => family.Id == id);

    public MountColour? Colour(string id) => byId.GetValueOrDefault(id);

    public MountColour? ColourOfType(string type) => byType.GetValueOrDefault(type);

    public MountColour? ChildOf(MountColour first, MountColour second) => childOf.GetValueOrDefault(PairOf(first, second));

    public string SortedType(MountColour colour) => typeOf[colour];

    public static string GameType(MountColour colour) => string.Concat(CodesOf(colour));

    private static string[] CodesOf(MountColour colour) => colour.IsSolid
        ? [colour.Code!, colour.Code!]
        : [colour.Recipes[0].First.Code!, colour.Recipes[0].Second.Code!];

    private static (int, int) PairOf(MountColour first, MountColour second) => (Math.Min(first.Index, second.Index), Math.Max(first.Index, second.Index));

    private static MountFamily[] Load()
    {
        var rows = GameData.Load<ColourRow>("mount-colours.json").ToLookup(row => row.Family);
        return [new("dragodinde", "Dragodinde", [.. rows["dragodinde"]]), new("muldo", "Muldo", [.. rows["muldo"]]), new("volkorne", "Volkorne", [.. rows["volkorne"]])];
    }

    private sealed record ColourRow(string Family, string Id, string Label, int Generation, string? Code, string[][] Recipes);
}
