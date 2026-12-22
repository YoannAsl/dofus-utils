using System.Security.Cryptography;
using System.Text;

namespace AtelierDofus.App.Platform;

public sealed class SingleInstance : IDisposable
{
    private readonly EventWaitHandle showRequests;
    private readonly RegisteredWaitHandle? listener;

    private SingleInstance(EventWaitHandle showRequests, Action onShowRequested)
    {
        this.showRequests = showRequests;
        listener = ThreadPool.RegisterWaitForSingleObject(showRequests, (_, _) => onShowRequested(), null, Timeout.Infinite, executeOnlyOnce: false);
    }

    public static SingleInstance? TryStart(string dataPath, Action onShowRequested)
    {
        var identity = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(System.IO.Path.GetFullPath(dataPath).ToUpperInvariant())))[..16];
        var requests = new EventWaitHandle(false, EventResetMode.AutoReset, $@"Local\AtelierDofus-{identity}", out var isFirst);
        if (isFirst) return new(requests, onShowRequested);
        requests.Set();
        requests.Dispose();
        return null;
    }

    public void Dispose()
    {
        listener?.Unregister(null);
        showRequests.Dispose();
    }
}
