using System.Text.Json;

namespace AtelierDofus.Core.Storage;

public abstract class SharedTables<T> : ISharedStore where T : class
{
    private long externalChanges;
    private string fingerprint;

    protected SharedTables(AtelierDatabase database)
    {
        Database = database;
        externalChanges = database.ExternalChanges();
        Content = Read();
        fingerprint = JsonSerializer.Serialize(Content);
    }

    public event Action? Changed;

    protected AtelierDatabase Database { get; }
    protected T Content { get; private set; }

    public void PickUpExternalChanges()
    {
        if (Database.ExternalChanges() != externalChanges) Reload();
    }

    protected abstract T Read();

    protected void Write(Action write)
    {
        Database.InTransaction(write);
        Reload();
    }

    protected internal void Reload()
    {
        externalChanges = Database.ExternalChanges();
        Content = Read();
        var latest = JsonSerializer.Serialize(Content);
        if (latest == fingerprint) return;
        fingerprint = latest;
        Changed?.Invoke();
    }
}
