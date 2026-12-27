using System.ComponentModel;
using System.Diagnostics;
using AtelierDofus.Core.Imaging;
using AtelierDofus.Core.MultiAccount;

namespace AtelierDofus.App.Platform;

public sealed record DofusWindow(nint Handle, PixelRect ClientArea)
{
    private static (uint Id, bool IsDofus) lastProcess;

    public static DofusWindow? InForeground() =>
        Of(NativeMethods.GetForegroundWindow()) is { } front && !GameWindows.IsCoveredByAnother(front.Handle, front.ClientArea) ? front : null;

    public static DofusWindow? Of(nint window)
    {
        if (window == 0 || NativeMethods.IsIconic(window)) return null;
        NativeMethods.GetWindowThreadProcessId(window, out var processId);
        if (!IsDofus(processId)) return null;
        var area = ClientAreaOf(window);
        return area.IsEmpty ? null : new(window, area);
    }

    internal static PixelRect ClientAreaOf(nint window)
    {
        if (!NativeMethods.GetClientRect(window, out var client)) return default;
        var origin = new NativeMethods.Point();
        NativeMethods.ClientToScreen(window, ref origin);
        return new(origin.X, origin.Y, client.Right, client.Bottom);
    }

    public string? Character => Account.CharacterIn(GameWindows.TitleOf(Handle));

    internal static bool IsDofusProcess(string name) =>
        name.StartsWith("dofus", StringComparison.OrdinalIgnoreCase) && !name.Contains("launcher", StringComparison.OrdinalIgnoreCase);

    private static bool IsDofus(uint processId)
    {
        if (lastProcess.Id == processId) return lastProcess.IsDofus;
        if (RunsDofus(processId) is not { } isDofus) return false;
        lastProcess = (processId, isDofus);
        return isDofus;
    }

    internal static bool? RunsDofus(uint processId)
    {
        try
        {
            using var process = Process.GetProcessById((int)processId);
            return IsDofusProcess(process.ProcessName);
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or Win32Exception)
        {
            return null;
        }
    }
}
