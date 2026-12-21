namespace AtelierDofus.Core.Storage;

public sealed class SettingsStore(AtelierDatabase database)
{
    public string? Read(string name) => database.Query("SELECT value FROM settings WHERE name = $name", row => row.GetString(0), ("$name", name)).FirstOrDefault();

    public void Write(string name, string value) =>
        database.Execute("INSERT INTO settings (name, value) VALUES ($name, $value) ON CONFLICT (name) DO UPDATE SET value = excluded.value", ("$name", name), ("$value", value));

    public bool ReadFlag(string name, bool fallback) => bool.TryParse(Read(name), out var value) ? value : fallback;

    public T ReadChoice<T>(string name, T fallback) where T : struct, Enum =>
        Enum.TryParse<T>(Read(name), out var value) && Enum.IsDefined(value) ? value : fallback;
}
