namespace AtelierDofus.Core.MultiAccount;

public sealed class ClickGesture
{
    private const int LargestMove = 8;

    private (nint Window, int X, int Y)? pressed;

    public bool IsPressed => pressed is not null;

    public void Press(nint window, int x, int y) => pressed = window == 0 ? null : (window, x, y);

    public nint Release(int x, int y)
    {
        var press = pressed;
        pressed = null;
        return press is { } from && Math.Abs(x - from.X) <= LargestMove && Math.Abs(y - from.Y) <= LargestMove ? from.Window : 0;
    }
}
