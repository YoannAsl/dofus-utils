using System.Text.Json;

namespace AtelierDofus.Core.Storage;

public abstract class SharedTables<T> where T : class
{
    private string fingerprint;

    protected SharedTables(AtelierDatabase database)
    {
        Database = database;
        Content = Read();
        fingerprint = JsonSerializer.Serialize(Content);
    }

    public event Action? Changed;

    protected AtelierDatabase Database { get; }
    protected T Content { get; private set; }

    protected abstract T Read();

    protected void Write(Action write)
    {
        Database.InTransaction(write);
        Reload();
    }

    protected internal void Reload()
    {
        Content = Read();
        var latest = JsonSerializer.Serialize(Content);
        if (latest == fingerprint) return;
        fingerprint = latest;
        Changed?.Invoke();
    }
}
