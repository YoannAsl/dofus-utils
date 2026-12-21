using System.Diagnostics;
using System.IO;
using System.Net.Http;
using AtelierDofus.Core.Items;

namespace AtelierDofus.App.Capture;

public sealed class CatalogueRefresher(ItemCatalogue catalogue) : IDisposable
{
    private static readonly TimeSpan BetweenChecks = TimeSpan.FromHours(6);
    private static readonly TimeSpan AfterFailure = TimeSpan.FromMinutes(5);

    private readonly CancellationTokenSource running = new();

    public ItemCatalogue Catalogue => catalogue;

    public void Start()
    {
        catalogue.LoadFromDisk();
        var cancellation = running.Token;
        _ = Task.Run(() => KeepFreshAsync(cancellation), cancellation);
    }

    public void Dispose() => running.Cancel();

    private async Task KeepFreshAsync(CancellationToken cancellation)
    {
        while (!cancellation.IsCancellationRequested)
        {
            var pause = BetweenChecks;
            try
            {
                await catalogue.RefreshAsync(cancellation);
            }
            catch (Exception error) when (error is HttpRequestException or IOException or UnauthorizedAccessException)
            {
                Trace.TraceWarning($"Catalogue : {error.Message}");
                pause = AfterFailure;
            }
            try
            {
                await Task.Delay(pause, cancellation);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }
}
