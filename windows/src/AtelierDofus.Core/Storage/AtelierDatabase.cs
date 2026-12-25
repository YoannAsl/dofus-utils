using System.Globalization;
using Microsoft.Data.Sqlite;

namespace AtelierDofus.Core.Storage;

public sealed class UnsupportedDatabaseException(string message) : Exception(message);

public sealed class AtelierDatabase : IDisposable
{
    private const int BackupsKept = 30;
    private const int BusyMilliseconds = 5000;
    private const string BackupStamp = "yyyy-MM-dd_HHmmss_fff";

    private readonly TimeProvider clock;

    private AtelierDatabase(DataDirectory directory, SqliteConnection connection, TimeProvider clock)
    {
        Directory = directory;
        Connection = connection;
        this.clock = clock;
    }

    public DataDirectory Directory { get; }
    public SqliteConnection Connection { get; }

    public static AtelierDatabase Open(DataDirectory directory, TimeProvider? clock = null)
    {
        System.IO.Directory.CreateDirectory(directory.Path);
        var existed = File.Exists(directory.DatabaseFile);
        var connection = Connect(directory.DatabaseFile);
        var database = new AtelierDatabase(directory, connection, clock ?? TimeProvider.System);
        try
        {
            database.Execute("PRAGMA foreign_keys = ON");
            database.EnsureReadable();
            database.Upgrade(existed);
            if (existed && !database.HasBackupFromToday()) database.BackUp("quotidienne");
            return database;
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }

    public string BackUp(string reason)
    {
        System.IO.Directory.CreateDirectory(Directory.BackupsFolder);
        var stamp = clock.GetLocalNow().ToString(BackupStamp, CultureInfo.InvariantCulture);
        var file = Path.Combine(Directory.BackupsFolder, $"atelier_{stamp}_{reason}.db");
        var partial = file + ".partiel";
        using (var target = Connect(partial)) Connection.BackupDatabase(target);
        File.Move(partial, file, overwrite: true);
        foreach (var old in BackupsNewestFirst().Skip(BackupsKept)) File.Delete(old);
        return file;
    }

    public void InTransaction(Action write)
    {
        using var transaction = Connection.BeginTransaction();
        write();
        transaction.Commit();
    }

    public long ExternalChanges() => Query("PRAGMA data_version", row => row.GetInt64(0)).Single();

    public int Execute(string sql, params (string Name, object? Value)[] parameters)
    {
        using var command = Command(sql, parameters);
        return command.ExecuteNonQuery();
    }

    public List<T> Query<T>(string sql, Func<SqliteDataReader, T> read, params (string Name, object? Value)[] parameters)
    {
        using var command = Command(sql, parameters);
        using var reader = command.ExecuteReader();
        var rows = new List<T>();
        while (reader.Read()) rows.Add(read(reader));
        return rows;
    }

    public void Dispose() => Connection.Dispose();

    private static SqliteConnection Connect(string file)
    {
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = file, Pooling = false }.ToString());
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = $"PRAGMA busy_timeout = {BusyMilliseconds}";
        command.ExecuteNonQuery();
        return connection;
    }

    private SqliteCommand Command(string sql, (string Name, object? Value)[] parameters)
    {
        var command = Connection.CreateCommand();
        command.CommandText = sql;
        foreach (var (name, value) in parameters) command.Parameters.AddWithValue(name, value ?? DBNull.Value);
        return command;
    }

    private void EnsureReadable()
    {
        var diagnosis = Query("PRAGMA quick_check", row => row.GetString(0));
        if (diagnosis is not ["ok"]) throw new UnsupportedDatabaseException("La base de données est endommagée.");
    }

    private void Upgrade(bool existed)
    {
        var version = Query("PRAGMA user_version", row => row.GetInt32(0)).Single();
        if (version > Schema.CurrentVersion) throw new UnsupportedDatabaseException("La base de données vient d’une version plus récente d’Atelier Dofus.");
        if (version == Schema.CurrentVersion) return;
        if (existed && version > 0) BackUp("avant-mise-a-niveau");
        InTransaction(() =>
        {
            foreach (var step in Schema.Steps.Skip(version)) Execute(step);
            Execute($"PRAGMA user_version = {Schema.CurrentVersion}");
        });
    }

    private bool HasBackupFromToday()
    {
        var today = clock.GetLocalNow().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        return BackupsNewestFirst().Any(file => Path.GetFileName(file).StartsWith($"atelier_{today}", StringComparison.Ordinal));
    }

    private IEnumerable<string> BackupsNewestFirst() =>
        System.IO.Directory.Exists(Directory.BackupsFolder)
            ? System.IO.Directory.GetFiles(Directory.BackupsFolder, "atelier_*.db").OrderDescending(StringComparer.Ordinal)
            : [];
}
