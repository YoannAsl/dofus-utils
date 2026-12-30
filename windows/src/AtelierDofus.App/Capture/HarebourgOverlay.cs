using System.Diagnostics;
using System.Windows.Threading;
using AtelierDofus.App.Platform;
using AtelierDofus.App.ViewModels;
using AtelierDofus.App.Views;
using AtelierDofus.Core.Harebourg;

namespace AtelierDofus.App.Capture;

public sealed class HarebourgOverlay : IDisposable
{
    private static readonly TimeSpan PaceInGame = TimeSpan.FromMilliseconds(30);
    private static readonly TimeSpan PaceElsewhere = TimeSpan.FromMilliseconds(250);
    private static readonly TimeSpan BetweenSearches = TimeSpan.FromMilliseconds(250);

    private readonly GlobalHotkey hotkey = new();
    private readonly DispatcherTimer timer = new(DispatcherPriority.Input);
    private readonly HarebourgFights fights = new();
    private readonly HarebourgPanelViewModel controls = new();
    private readonly TurnMarkerWatch marker = new();
    private readonly Stopwatch sinceSearch = Stopwatch.StartNew();
    private bool isSearching;
    private HarebourgFloor? floor;
    private HarebourgPanel? panel;
    private DofusWindow? shown;
    private (nint Front, nint Pointed) seen;
    private bool isCovered;
    private RoomCell? hovered;
    private bool wasRefused;

    public HarebourgOverlay()
    {
        hotkey.Pressed += MarkPlayer;
        timer.Tick += (_, _) =>
        {
            Look();
            _ = FindPlayerAsync();
        };
        controls.Changed += Draw;
    }

    public static Shortcut MarkShortcut { get; } = new("Ctrl+Alt+P", NativeMethods.ModControl | NativeMethods.ModAlt, 0x50);

    public bool Start()
    {
        timer.Interval = PaceElsewhere;
        timer.Start();
        return hotkey.Use(MarkShortcut);
    }

    public void Stop()
    {
        timer.Stop();
        hotkey.Use(null);
        Hide();
        marker.Rest();
    }

    public void Dispose()
    {
        Stop();
        hotkey.Dispose();
        marker.Dispose();
        floor?.Close();
        panel?.Close();
    }

    private void Look()
    {
        var front = DofusWindow.Of(NativeMethods.GetForegroundWindow());
        Pace(front is null ? PaceElsewhere : PaceInGame);
        if (front is null || !NativeMethods.GetCursorPos(out var pointer))
        {
            seen = default;
            Hide();
            return;
        }
        var pointed = NativeMethods.GetAncestor(NativeMethods.WindowFromPoint(pointer), NativeMethods.GetRoot);
        if (seen != (front.Handle, pointed)) isCovered = GameWindows.IsCoveredByAnother(front.Handle, front.ClientArea);
        seen = (front.Handle, pointed);
        if (isCovered)
        {
            Hide();
            return;
        }
        if (front != shown) Show(front);
        RoomCell? cell = pointed == front.Handle && front.ClientArea.Contains(pointer.X, pointer.Y) ? new RoomView(front.ClientArea).CellAt(pointer.X, pointer.Y) : null;
        if (cell == hovered) return;
        (hovered, wasRefused) = (cell, false);
        Draw();
    }

    private async Task FindPlayerAsync()
    {
        if (shown is not { } window || floor is not { IsLeftOutOfCaptures: true } || isSearching || sinceSearch.Elapsed < BetweenSearches) return;
        isSearching = true;
        sinceSearch.Restart();
        var cell = await marker.LookAsync(new(window.ClientArea));
        isSearching = false;
        if (shown == window && NativeMethods.GetForegroundWindow() == window.Handle && fights.In(window.Handle).NoteSeen(cell)) ShowFoundPlayer();
    }

    private void ShowFoundPlayer()
    {
        wasRefused = false;
        Draw();
    }

    private void MarkPlayer()
    {
        Look();
        if (shown is null) return;
        wasRefused = hovered is not { } cell || !fights.In(shown.Handle).MarkPlayer(cell);
        Draw();
    }

    private void Show(DofusWindow window)
    {
        if (window.Handle != shown?.Handle)
        {
            fights.ForgetClosed(NativeMethods.IsWindow);
            controls.Follow(fights.In(window.Handle));
            (hovered, wasRefused) = (null, false);
        }
        shown = window;
        floor ??= new();
        panel ??= new() { DataContext = controls };
        Draw();
        floor.PlaceOver(new RoomView(window.ClientArea));
        panel.PlaceIn(window.ClientArea);
    }

    private void Draw()
    {
        if (shown is null) return;
        var fight = fights.In(shown.Handle);
        var guide = hovered is { } cell ? fight.GuideFor(cell) : null;
        controls.Explain(MarkShortcut.Label, !hotkey.IsHeld, floor!.IsLeftOutOfCaptures, wasRefused, guide);
        floor.Draw(new(shown.ClientArea), fight.Player, guide);
    }

    private void Hide()
    {
        if (shown is null) return;
        (shown, hovered, wasRefused) = (null, null, false);
        floor!.Hide();
        panel!.Hide();
    }

    private void Pace(TimeSpan pace)
    {
        if (timer.Interval != pace) timer.Interval = pace;
    }
}
