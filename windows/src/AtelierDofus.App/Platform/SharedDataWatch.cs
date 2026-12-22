using System.Diagnostics;
using System.Windows.Threading;
using AtelierDofus.Core.Storage;
using Microsoft.Data.Sqlite;

namespace AtelierDofus.App.Platform;

public sealed class SharedDataWatch : IDisposable
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(2);

    private readonly DispatcherTimer timer;

    public SharedDataWatch(params ISharedStore[] stores)
    {
        timer = new(Interval, DispatcherPriority.Background, (_, _) => PickUp(stores), Dispatcher.CurrentDispatcher);
    }

    public void Dispose() => timer.Stop();

    private static void PickUp(ISharedStore[] stores)
    {
        try
        {
            foreach (var store in stores) store.PickUpExternalChanges();
        }
        catch (SqliteException error)
        {
            Trace.TraceError(error.ToString());
        }
    }
}
