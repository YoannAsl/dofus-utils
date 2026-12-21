namespace AtelierDofus.Core.Items;

public sealed record GameItem(int Id, string Name, int? Level = null, int? TypeId = null, string? TypeName = null, bool HasRecipe = false, string? IconUrl = null)
{
    public int? IconId => IconUrl is { } url && int.TryParse(Path.GetFileNameWithoutExtension(url), out var id) ? id : null;

    public static string FallbackName(long id) => $"Objet n°{id}";
}

public sealed record ItemType(int Id, int CategoryId, string Name);

public sealed record RecipeIngredient(GameItem Item, int Quantity);

public sealed record ItemPage(IReadOnlyList<GameItem> Items, int Total);
