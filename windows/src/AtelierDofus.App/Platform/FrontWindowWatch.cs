using System.Runtime.InteropServices;

namespace AtelierDofus.App.Platform;

public sealed class FrontWindowWatch : IDisposable
{
    private delegate void EventProcedure(nint hook, uint kind, nint window, int item, int child, uint thread, uint time);

    private readonly EventProcedure procedure;
    private readonly nint hook;

    public FrontWindowWatch()
    {
        procedure = (_, _, _, _, _, _, _) => Changed?.Invoke();
        hook = NativeMethods.SetWinEventHook(NativeMethods.EventSystemForeground, NativeMethods.EventSystemForeground, 0, Marshal.GetFunctionPointerForDelegate(procedure), 0, 0, 0);
    }

    public event Action? Changed;

    public void Dispose()
    {
        if (hook != 0) NativeMethods.UnhookWinEvent(hook);
    }
}
