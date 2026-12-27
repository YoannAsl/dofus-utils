using System.ComponentModel;
using AtelierDofus.App.Platform;
using AtelierDofus.Core.Harebourg;

namespace AtelierDofus.App.Capture;

public sealed class TurnMarkerWatch : IDisposable
{
    private readonly Lock access = new();
    private readonly ScreenGrabber grabber = new();

    public Task<RoomCell?> LookAsync(RoomView view) => Task.Run(() => Look(view));

    public void Rest()
    {
        lock (access) grabber.Release();
    }

    public void Dispose() => Rest();

    private RoomCell? Look(RoomView view)
    {
        var bounds = view.Bounds;
        lock (access)
        {
            try
            {
                return TurnMarker.Find(grabber.Grab(bounds), bounds.X, bounds.Y, view);
            }
            catch (Exception error) when (error is Win32Exception or InvalidOperationException)
            {
                return null;
            }
        }
    }
}
