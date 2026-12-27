namespace AtelierDofus.Core.Storage;

public sealed record DataDirectory(string Path)
{
    public static DataDirectory Default { get; } =
        new(System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AtelierDofus"));

    public string DatabaseFile => System.IO.Path.Combine(Path, "atelier.db");
    public string CatalogueFile => System.IO.Path.Combine(Path, "catalogue-objets.json");
    public string EquipmentFolder => System.IO.Path.Combine(Path, "equipements");
    public string ReviewsFolder => System.IO.Path.Combine(Path, "a-verifier");
    public string HuntCluesFile => System.IO.Path.Combine(Path, "indices-chasse.json");
    public string UnknownHuntsFolder => System.IO.Path.Combine(Path, "chasses-a-verifier");
    public string CharacterItemsFolder => System.IO.Path.Combine(Path, "objets-personnages");
    public string IconsFolder => System.IO.Path.Combine(Path, "icones");
    public string ClickModeLogFile => System.IO.Path.Combine(Path, "tour-de-clics.txt");
    public string BackupsFolder => System.IO.Path.Combine(Path, "sauvegardes");
}
