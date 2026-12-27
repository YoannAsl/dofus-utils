using AtelierDofus.Core.Imaging;
using AtelierDofus.Core.MultiAccount;

namespace AtelierDofus.Tests;

public sealed class WindowChangeTests : IDisposable
{
    private const int Clicked = 1;
    private const int Next = 2;
    private const int Other = 3;
    private static readonly PixelRect Left = new(0, 0, 1000, 700);
    private static readonly PixelRect Right = new(1000, 0, 1000, 700);

    private readonly TemporaryData data = new();
    private readonly MadeUpStack stack = new();
    private readonly WindowChange change;

    public WindowChangeTests() => change = new(stack, new(data.Directory.ClickModeLogFile, TimeProvider.System));

    public void Dispose() => data.Dispose();

    [Fact]
    public void An_accepted_call_does_not_raise_anything()
    {
        stack.AcceptsCall = true;
        stack.Delay = WindowChange.LongestWait - 1;
        Assert.True(Show());
        Assert.Equal((Next, 0), (stack.Front, stack.Orders.Count));
    }

    [Fact]
    public void Outside_a_round_a_refused_window_is_not_raised()
    {
        Assert.False(change.BringForward(Next));
        Assert.Empty(stack.Orders);
    }

    [Fact]
    public void A_refused_window_is_raised_without_becoming_active_or_staying_topmost()
    {
        Assert.True(Show());
        Assert.Equal((Next, Clicked, false), (stack.Top, stack.Front, stack.IsTopmost(Next)));
    }

    [Fact]
    public void An_active_window_covered_by_another_is_raised()
    {
        stack.Order.Remove(Other);
        stack.Order.Insert(0, Other);
        Assert.True(change.Show(Clicked, [Clicked, Next, Other], 100, 100));
        Assert.Equal((Clicked, Clicked), (stack.Top, stack.Front));
    }

    [Fact]
    public void A_window_the_player_keeps_topmost_stays_topmost()
    {
        stack.Topmost.UnionWith([Clicked, Next]);
        Assert.True(Show());
        Assert.True(stack.IsTopmost(Next));
        Assert.DoesNotContain(StackPlace.NotTopmost, stack.Orders);
    }

    [Fact]
    public void An_error_does_not_leave_the_window_topmost()
    {
        stack.FailsAfterTopmost = true;
        Assert.Throws<InvalidOperationException>(() => Show());
        Assert.False(stack.IsTopmost(Next));
    }

    [Fact]
    public void A_window_still_covered_under_the_pointer_is_a_refusal()
    {
        stack.Topmost.Add(Other);
        stack.Order.Remove(Other);
        stack.Order.Insert(0, Other);
        Assert.False(Show());
        Assert.False(stack.IsTopmost(Next));
        Assert.InRange(stack.Waits, 1, 2 * WindowChange.LongestWait);
    }

    [Fact]
    public void A_window_that_is_on_top_only_for_a_moment_is_a_refusal()
    {
        stack.LooksOnTop = 2;
        Assert.False(Show());
    }

    [Fact]
    public void A_window_beside_the_others_is_visible()
    {
        stack.Areas[Next] = Right;
        stack.Topmost.Add(Clicked);
        Assert.True(Show());
    }

    [Fact]
    public void A_minimized_window_is_restored_without_asking_for_the_front()
    {
        stack.Minimized.Add(Next);
        Assert.True(Show());
        Assert.Equal((false, 0, Next), (stack.IsMinimized(Next), stack.Asked, stack.Top));
    }

    private bool Show() => change.Show(Next, [Clicked, Next, Other], 500, 300);

    private sealed class MadeUpStack : IWindowStack
    {
        private nint front = Clicked;

        public List<nint> Order { get; } = [Clicked, Other, Next];
        public Dictionary<nint, PixelRect> Areas { get; } = new() { [Clicked] = Left, [Next] = Left, [Other] = Left };
        public HashSet<nint> Topmost { get; } = [];
        public HashSet<nint> Minimized { get; } = [];
        public List<StackPlace> Orders { get; } = [];
        public nint Front => Waits >= Delay ? front : Clicked;
        public nint Top => Order[0];
        public int Delay { get; set; }
        public int Waits { get; private set; }
        public int Asked { get; private set; }
        public bool AcceptsCall { get; set; }
        public int LooksOnTop { get; set; } = int.MaxValue;
        public bool FailsAfterTopmost { get; set; }

        public bool Ask(nint window)
        {
            Asked++;
            if (AcceptsCall) front = window;
            return AcceptsCall;
        }

        public bool IsMinimized(nint window) => Minimized.Contains(window);

        public bool IsTopmost(nint window) => Topmost.Contains(window);

        public void RestoreWithoutActivating(nint window) => Minimized.Remove(window);

        public void PlaceWithoutActivating(nint window, StackPlace place)
        {
            Orders.Add(place);
            if (place == StackPlace.Topmost) Topmost.Add(window);
            if (place == StackPlace.NotTopmost) Topmost.Remove(window);
            Order.Remove(window);
            Order.Insert(Topmost.Contains(window) ? 0 : Order.FindLastIndex(Topmost.Contains) + 1, window);
            if (place == StackPlace.Topmost && FailsAfterTopmost) throw new InvalidOperationException();
        }

        public IReadOnlyList<StackedWindow> FromTop(IReadOnlyList<nint> windows) =>
            [.. (LooksOnTop-- > 0 ? Order : Order.AsEnumerable().Reverse()).Where(window => windows.Contains(window) && !IsMinimized(window)).Select(window => new StackedWindow(window, Areas[window]))];

        public void WaitABit() => Waits++;
    }
}
