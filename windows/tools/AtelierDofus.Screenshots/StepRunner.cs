using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AtelierDofus.App.Capture;
using AtelierDofus.App.Platform;
using AtelierDofus.App.ViewModels;
using AtelierDofus.Core.Capture;
using AtelierDofus.Core.Imaging;
using AtelierDofus.Core.MultiAccount;

namespace AtelierDofus.Screenshots;

internal sealed partial class StepRunner(Screen screen, string pictures)
{
    private const int LooksAtAnEmptyGame = 4;
    private const int LooksAtTheGame = 8;

    private readonly List<UIElement> hovered = [];
    private readonly StepClock clock = new();
    private AuctionWatcher? watcher;

    public static string? Problem(Step step) => step.Action switch
    {
        "page" or "press" or "hover" or "accounts" when step.Argument.Length > 0 => null,
        "type" => step.Argument.IndexOf('=') > 0 ? null : "write it like \"type Objet = gelano\".",
        "key" => Enum.TryParse<Key>(step.Argument, ignoreCase: true, out _) ? null : "this key is unknown. Examples: Enter, Escape, Tab, Down.",
        "row" => int.TryParse(step.Argument, out var row) && row > 0 ? null : "write it like \"row 2\".",
        "scroll" => double.TryParse(step.Argument, CultureInfo.InvariantCulture, out var percent) && percent is >= 0 and <= 100 ? null : "write a number from 0 to 100.",
        "size" => Size().IsMatch(step.Argument) ? null : "write it like \"size 1240x800\".",
        "theme" => step.Argument is "light" or "dark" ? null : "the theme is light or dark.",
        "game" => File.Exists(step.Argument) ? null : "this picture does not exist.",
        "focus" when step.Argument.Length == 0 => null,
        "shot" or "overlay" => step.Argument.Length > 0 && step.Argument.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 ? null : "write a name for the picture.",
        "page" or "press" or "hover" or "accounts" => "a name is missing.",
        _ => "this step is unknown. Run the tool without arguments to list them.",
    };

    public async Task RunAsync(Step step)
    {
        if (step.Action is not ("shot" or "overlay")) StopHovering();
        if (step.Action is "page" && OpenMenu is { } menu) menu.IsOpen = false;
        switch (step.Action)
        {
            case "page": OpenPage(step.Argument); break;
            case "press": Press(step.Argument); break;
            case "type": Type(step.Argument); break;
            case "key": PressKey(Enum.Parse<Key>(step.Argument, ignoreCase: true)); break;
            case "row": SelectRow(int.Parse(step.Argument)); break;
            case "hover": Hover(step.Argument); break;
            case "scroll": Scroll(double.Parse(step.Argument, CultureInfo.InvariantCulture)); break;
            case "size": Resize(Size().Match(step.Argument)); break;
            case "theme": screen.Shell.Sections.Select(section => section.Page).OfType<SettingsViewModel>().Single().Theme = Enum.Parse<ThemePreference>(step.Argument, ignoreCase: true); break;
            case "game": await ShowGameAsync(step.Argument); break;
            case "accounts": ShowAccounts(step.Argument.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)); break;
            case "focus": Console.WriteLine($"focus: {(Keyboard.FocusedElement is FrameworkElement focused ? Describe(focused) : "nothing")}"); break;
            case "shot": screen.Save(Path.Combine(pictures, $"{step.Argument}.png")); break;
            case "overlay": screen.SaveOverlay(Path.Combine(pictures, $"{step.Argument}.png")); break;
        }
        await screen.SettleAsync();
    }

    private ContextMenu? OpenMenu => screen.Elements.OfType<ContextMenu>().FirstOrDefault();

    private void OpenPage(string label) =>
        screen.Shell.Current = screen.Shell.Sections.FirstOrDefault(section => IsSame(section.Label, label))
            ?? throw new StepException($"No page has this name. Pages: {string.Join(", ", screen.Shell.Sections.Select(section => section.Label))}.");

    private void Press(string name)
    {
        var control = Find(name, screen.Elements.Where(IsPressable));
        if (!control.IsEnabled) throw new StepException("This control is disabled.");
        if (control is ButtonBase { Command: { } command } && screen.Shell.Sections.Any(section => section.Page is SettingsViewModel settings && settings.OpenDataFolderCommand == command)) throw new StepException("This button opens a window on the real desktop.");
        if (OpenMenu is { } menu && !menu.IsAncestorOf(control)) menu.IsOpen = false;
        control.Focus();
        var peer = UIElementAutomationPeer.CreatePeerForElement(control);
        if (control is ComboBoxItem { IsSelected: false } choice && ItemsControl.ItemsControlFromItemContainer(choice) is ComboBox list)
        {
            list.SelectedItem = list.ItemContainerGenerator.ItemFromContainer(choice);
            list.IsDropDownOpen = false;
        }
        else if (control is ListBoxItem item) item.IsSelected = true;
        else if (peer.GetPattern(PatternInterface.SelectionItem) is ISelectionItemProvider selectable) selectable.Select();
        else if (peer.GetPattern(PatternInterface.Invoke) is IInvokeProvider button) button.Invoke();
        else if (peer.GetPattern(PatternInterface.Toggle) is IToggleProvider box) box.Toggle();
        else if (peer.GetPattern(PatternInterface.ExpandCollapse) is IExpandCollapseProvider { ExpandCollapseState: ExpandCollapseState.Collapsed } closed) closed.Expand();
        else if (peer.GetPattern(PatternInterface.ExpandCollapse) is IExpandCollapseProvider open) open.Collapse();
        else if (control is ButtonBase title) Internals.Method(typeof(ButtonBase), "OnClick").Invoke(title, null);
        else throw new StepException("This control cannot be pressed.");
    }

    private void Type(string argument)
    {
        var parts = argument.Split('=', 2, StringSplitOptions.TrimEntries);
        var field = Find(parts[0], screen.Elements.OfType<TextBox>());
        if (!field.IsEnabled || field.IsReadOnly) throw new StepException("This field cannot be edited.");
        if (OpenMenu is { } menu) menu.IsOpen = false;
        field.Focus();
        field.Text = parts[1];
        field.CaretIndex = field.Text.Length;
    }

    private void PressKey(Key key)
    {
        if (OpenMenu is { } menu && key == Key.Escape)
        {
            menu.IsOpen = false;
            return;
        }
        if (Keyboard.FocusedElement is not Visual focused) throw new StepException("Nothing has the focus.");
        foreach (var moment in new[] { Keyboard.PreviewKeyDownEvent, Keyboard.PreviewKeyUpEvent })
        {
            InputManager.Current.ProcessInput(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(focused)!, Environment.TickCount, key) { RoutedEvent = moment });
        }
    }

    private void SelectRow(int number)
    {
        var table = screen.Elements.OfType<DataGrid>().FirstOrDefault() ?? throw new StepException("No table is on screen.");
        if (number > table.Items.Count) throw new StepException($"The table has {table.Items.Count} rows.");
        table.SelectedIndex = number - 1;
        table.ScrollIntoView(table.SelectedItem);
    }

    private void Hover(string name)
    {
        for (DependencyObject? element = Find(name, screen.Elements); element is not null; element = VisualTreeHelper.GetParent(element))
        {
            if (element is not UIElement under) continue;
            under.SetValue(PointerIsOver, true);
            hovered.Add(under);
        }
    }

    private void StopHovering()
    {
        foreach (var element in hovered) element.SetValue(PointerIsOver, false);
        hovered.Clear();
    }

    private void Scroll(double percent)
    {
        var area = screen.Elements.OfType<ScrollViewer>().Where(viewer => viewer.ScrollableHeight > 0).MaxBy(viewer => viewer.ActualHeight) ?? throw new StepException("Nothing scrolls here.");
        area.ScrollToVerticalOffset(area.ScrollableHeight * percent / 100);
    }

    private void Resize(Match size)
    {
        screen.Window.Width = int.Parse(size.Groups[1].Value);
        screen.Window.Height = int.Parse(size.Groups[2].Value);
    }

    private async Task ShowGameAsync(string file)
    {
        var coordinator = Internals.Get<CaptureCoordinator>(screen.Window, "coordinator");
        var handle = Internals.Method(typeof(CaptureCoordinator), "HandleWatchEventAsync").CreateDelegate<Func<WatchEvent, DofusWindow, Task>>(coordinator);
        Internals.Set(screen.Shell.Sections.Select(section => section.Page).OfType<TreasureHuntViewModel>().Single(), "isGameInFront", () => true);
        watcher ??= new(Internals.Get<IScreenTextReader>(coordinator, "reader"), clock);

        var bitmap = new FormatConvertedBitmap(BitmapFrame.Create(new Uri(Path.GetFullPath(file)), BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad), PixelFormats.Bgr32, null, 0);
        var game = new PixelImage(bitmap.PixelWidth, bitmap.PixelHeight);
        bitmap.CopyPixels(game.Bgra, game.Stride, 0);
        var empty = new PixelImage(game.Width, game.Height);

        var wasRead = false;
        for (var look = 0; look < LooksAtAnEmptyGame + LooksAtTheGame; look++)
        {
            clock.Advance();
            if (await watcher.ObserveAsync(look < LooksAtAnEmptyGame ? empty : game) is not { } seen) continue;
            wasRead |= look >= LooksAtAnEmptyGame;
            await handle(seen, new(0, game.Bounds));
        }
        if (!wasRead) throw new StepException("The app read nothing in this picture.");
    }

    private void ShowAccounts(string[] characters)
    {
        var page = screen.Shell.Sections.Select(section => section.Page).OfType<MultiAccountViewModel>().Single();
        Internals.Set(Internals.Get<AccountSwitcher>(page, "switcher"), "windows", new MadeUpWindows(characters));
        page.Refresh();
    }

    private static T Find<T>(string wanted, IEnumerable<T> among) where T : FrameworkElement
    {
        var numbered = Numbered().Match(wanted);
        var (name, position) = numbered.Success ? (numbered.Groups[1].Value, int.Parse(numbered.Groups[2].Value)) : (wanted, 1);
        var candidates = among.ToList();
        var matches = candidates.Where(element => NamesOf(element).Any(known => IsSame(known, name))).ToList();
        if (matches.Count >= position && position > 0) return matches[position - 1];
        throw new StepException(matches.Count > 0 ? $"Only {matches.Count} controls have this name."
            : $"No control has this name. On screen: {string.Join(" | ", candidates.Select(element => NamesOf(element).FirstOrDefault()).OfType<string>().Distinct())}");
    }

    private static bool IsPressable(FrameworkElement element) => element is ButtonBase or ListBoxItem or MenuItem or ComboBox or Expander;

    private static IEnumerable<string> NamesOf(FrameworkElement element)
    {
        if (AutomationProperties.GetName(element) is { Length: > 0 } name) yield return name;
        if (element is TextBox && element.TemplatedParent is { } owner && AutomationProperties.GetName(owner) is { Length: > 0 } ownerName) yield return ownerName;
        if (element is TextBlock { Text.Length: > 0 } text) yield return text.Text;
        if (!IsPressable(element)) yield break;
        foreach (var inside in TextsIn(element)) yield return inside;
    }

    private static IEnumerable<string> TextsIn(DependencyObject parent)
    {
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(parent); index++)
        {
            var child = VisualTreeHelper.GetChild(parent, index);
            if (child is TextBlock { IsVisible: true, Text: { Length: > 1 } text }) yield return text;
            else if (child is AccessText { IsVisible: true, Text: { Length: > 1 } access }) yield return access;
            foreach (var inside in TextsIn(child)) yield return inside;
        }
    }

    private static string Describe(FrameworkElement element) => $"{element.GetType().Name} {NamesOf(element).FirstOrDefault()}".TrimEnd();

    private static bool IsSame(string known, string wanted) => string.Equals(Plain(known), Plain(wanted), StringComparison.OrdinalIgnoreCase);

    private static string Plain(string text) => text.Replace('’', '\'').Replace('\u00a0', ' ').Replace('\u202f', ' ').Trim();

    private static DependencyPropertyKey PointerIsOver { get; } = (DependencyPropertyKey)Internals.Get(typeof(UIElement), null, "IsMouseOverPropertyKey");

    [GeneratedRegex(@"^(\d{2,5})x(\d{2,5})$")]
    private static partial Regex Size();

    [GeneratedRegex(@"^(.+) #(\d{1,4})$")]
    private static partial Regex Numbered();

    private sealed class MadeUpWindows(string[] characters) : IGameWindows
    {
        public nint Front => 0;

        public IReadOnlyList<GameWindow> Open() => [.. characters.Select((name, place) => new GameWindow(place + 1, $"{name} - Cra - 3.0 - Release"))];

        public nint GameAreaAt(int x, int y) => 0;

        public bool BringForward(nint window) => false;

        public bool WaitForFront(nint window) => false;

        public bool Show(nint window, IReadOnlyList<nint> games, int x, int y) => false;
    }

    private sealed class StepClock : TimeProvider
    {
        private static readonly TimeSpan BetweenLooks = TimeSpan.FromSeconds(5);
        private DateTimeOffset now = DateTimeOffset.UtcNow;

        public override DateTimeOffset GetUtcNow() => now;

        public void Advance() => now += BetweenLooks;
    }
}
