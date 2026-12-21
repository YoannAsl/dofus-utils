using System.IO;
using AtelierDofus.Core.Storage;

namespace AtelierDofus.Tests;

internal sealed class TemporaryData : IDisposable
{
    public DataDirectory Directory { get; } = new(Path.Combine(Path.GetTempPath(), "atelier-dofus-tests", Guid.NewGuid().ToString("N")));

    public string[] Backups => System.IO.Directory.Exists(Directory.BackupsFolder) ? System.IO.Directory.GetFiles(Directory.BackupsFolder) : [];

    public AtelierDatabase Open(TimeProvider? clock = null) => AtelierDatabase.Open(Directory, clock);

    public void Dispose()
    {
        if (System.IO.Directory.Exists(Directory.Path)) System.IO.Directory.Delete(Directory.Path, recursive: true);
    }
}

internal sealed class ManualClock(DateTimeOffset now) : TimeProvider
{
    private DateTimeOffset now = now;

    public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;

    public override DateTimeOffset GetUtcNow() => now;

    public void Advance(TimeSpan elapsed) => now += elapsed;
}
