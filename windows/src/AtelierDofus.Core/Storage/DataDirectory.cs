namespace AtelierDofus.Core.Storage;

public sealed record DataDirectory(string Path)
{
    public static DataDirectory Default { get; } =
        new(System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AtelierDofus"));

    public string DatabaseFile => System.IO.Path.Combine(Path, "atelier.db");
    public string BackupsFolder => System.IO.Path.Combine(Path, "sauvegardes");
}
