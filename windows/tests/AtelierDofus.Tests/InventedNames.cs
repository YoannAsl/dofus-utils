namespace AtelierDofus.Tests;

internal static class InventedNames
{
    private static readonly string[] Creatures =
        ["Vorbak", "Vorbax", "Torbak", "Mirlune", "Mirlume", "Mirluneau", "Drœlin", "Drôlin", "Drolain", "Zéphirelle", "Zéphirette", "Karnoü", "Carnoü", "Ïldrane", "Îldrame", "Pœlix", "Félix-le-Gris"];

    private static readonly string[] SizedThings = ["Potion", "Potiron", "Sève", "Fève", "Écaille", "Écharde"];
    private static readonly string[] Sizes = ["Minuscule", "Petite", "Grande", "Géante"];
    private static readonly string[] LongNames = ["Bouclier cérémoniel de la garde", "Fragment d'étoile filante", "Clef rouillée du sanctuaire"];

    public static IReadOnlyList<string> All { get; } =
    [
        .. Creatures,
        .. Creatures.SelectMany(creature => new[] { $"Cape du {creature}", $"Cape du {creature} Royal", $"Dent de {creature}", $"Gant de {creature}", $"Cœur d'{creature}", $"Peau de {creature} âgé" }),
        .. SizedThings.SelectMany(thing => Sizes.Select(size => $"{size} {thing} d'Ombre")),
        .. SizedThings.SelectMany(thing => Enumerable.Range(1, 12).Select(number => $"{thing} de rang {number}")),
        .. LongNames.SelectMany(start => Creatures.Select(creature => $"{start} de {creature}")),
        .. LongNames,
    ];
}
