using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using AtelierDofus.App.ViewModels;
using AtelierDofus.App.Views;

namespace AtelierDofus.Screenshots;

internal sealed partial class Screen
{
    private const string DialogClass = "#32770";
    private static readonly TimeSpan LongestWait = TimeSpan.FromSeconds(30);

    private readonly App.App app;
    private readonly PendingWork work;
    private readonly Func<TimeSpan> nextAnimation;

    public Screen(App.App app, PendingWork work)
    {
        this.app = app;
        this.work = work;
        if (FindWindow(DialogClass, null) != 0) throw new StepException("The app did not start. The reason is written above.");
        Window = app.MainWindow as MainWindow ?? throw new StepException("The app did not open its window. Another Atelier Dofus may be using this data folder.");
        Overlay = app.Windows.OfType<CaptureOverlay>().Single();
        var context = Internals.Get(typeof(Visual).Assembly.GetType("System.Windows.Media.MediaContext", throwOnError: true)!, null, "CurrentMediaContext");
        var animations = Internals.Get(context.GetType(), context, "_timeManager");
        nextAnimation = Internals.Method(animations.GetType(), "GetNextTickNeeded").CreateDelegate<Func<TimeSpan>>(animations);
        EventManager.RegisterClassHandler(typeof(TextBoxBase), Keyboard.GotKeyboardFocusEvent, new KeyboardFocusChangedEventHandler((box, _) => ((TextBoxBase)box).CaretBrush = Brushes.Transparent), handledEventsToo: true);
    }

    public MainWindow Window { get; }
    public CaptureOverlay Overlay { get; }
    public ShellViewModel Shell => (ShellViewModel)Window.DataContext;

    private IEnumerable<FrameworkElement> Popups =>
        PresentationSource.CurrentSources.OfType<HwndSource>().Select(source => source.RootVisual).OfType<FrameworkElement>().Where(root => root is not System.Windows.Window && root.IsVisible).Reverse();

    public IEnumerable<FrameworkElement> Elements => Popups.Append(Window).Append(Overlay).Where(root => root.IsVisible).SelectMany(VisibleIn);

    public async Task SettleAsync()
    {
        var waited = Stopwatch.StartNew();
        for (var quietChecks = 0; quietChecks < 2; quietChecks++)
        {
            await app.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            if (FindWindow(DialogClass, null) != 0) throw new StepException("A Windows dialog is open. This tool cannot draw or answer one.");
            if (WhatIsUnfinished() is not { } unfinished) continue;
            if (waited.Elapsed > LongestWait) throw new StepException($"The page was still not ready after {LongestWait.TotalSeconds} s: {unfinished}.");
            quietChecks = -1;
            await Task.Delay(1);
        }
    }

    public void Save(string file)
    {
        var page = (FrameworkElement)VisualTreeHelper.GetChild(Window, 0);
        var origin = page.PointToScreen(new());
        var layers = Popups.Reverse().Prepend(page).Select(root => (Picture: Draw(root), Position: root.PointToScreen(new()) - origin)).ToList();
        var area = layers.Select(layer => new Rect((Point)layer.Position, new Size(layer.Picture.PixelWidth, layer.Picture.PixelHeight))).Aggregate(Rect.Union);

        var drawing = new DrawingVisual();
        using (var context = drawing.RenderOpen())
        {
            context.PushTransform(new TranslateTransform(-area.X, -area.Y));
            context.DrawRectangle((Brush)Window.FindResource("SolidBackgroundFillColorBaseBrush"), null, new(0, 0, layers[0].Picture.PixelWidth, layers[0].Picture.PixelHeight));
            foreach (var (picture, position) in layers) context.DrawImage(picture, new((Point)position, new Size(picture.PixelWidth, picture.PixelHeight)));
        }
        var whole = new RenderTargetBitmap((int)Math.Ceiling(area.Width), (int)Math.Ceiling(area.Height), 96, 96, PixelFormats.Pbgra32);
        whole.Render(drawing);
        Write(whole, file);
    }

    public void SaveOverlay(string file)
    {
        if (!Overlay.IsVisible) throw new StepException("No message is shown over the game.");
        Write(Draw((FrameworkElement)Overlay.Content), file);
    }

    private static RenderTargetBitmap Draw(FrameworkElement root)
    {
        var scale = VisualTreeHelper.GetDpi(root).DpiScaleX;
        var picture = new RenderTargetBitmap((int)Math.Ceiling(root.ActualWidth * scale), (int)Math.Ceiling(root.ActualHeight * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        picture.Render(root);
        return picture;
    }

    private static void Write(BitmapSource picture, string file)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(picture));
        using var stream = File.Create(file);
        encoder.Save(stream);
        Console.WriteLine($"{file} {picture.PixelWidth}x{picture.PixelHeight}");
    }

    private string? WhatIsUnfinished()
    {
        if (work.Name is { } name) return $"{name} is running";
        var next = nextAnimation();
        if (next == TimeSpan.Zero || next > TimeSpan.Zero && Keyboard.FocusedElement is not TextBoxBase) return "something is moving";
        return Elements.OfType<Image>().Any(image => image.Source is BitmapSource { IsDownloading: true }) ? "a picture is loading" : null;
    }

    private static IEnumerable<FrameworkElement> VisibleIn(DependencyObject parent)
    {
        if (parent is UIElement { IsVisible: false }) yield break;
        if (parent is FrameworkElement element) yield return element;
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(parent); index++)
        {
            foreach (var inside in VisibleIn(VisualTreeHelper.GetChild(parent, index))) yield return inside;
        }
    }

    [LibraryImport("user32.dll", EntryPoint = "FindWindowW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint FindWindow(string kind, string? title);
}

internal static class Internals
{
    private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

    public static object Get(Type type, object? owner, string name) =>
        type.GetField(name, Any)?.GetValue(owner) ?? type.GetProperty(name, Any)?.GetValue(owner) ?? throw Renamed(type, name);

    public static T Get<T>(object owner, string name) => (T)Get(owner.GetType(), owner, name);

    public static void Set(object owner, string name, object value) => (owner.GetType().GetField(name, Any) ?? throw Renamed(owner.GetType(), name)).SetValue(owner, value);

    public static MethodInfo Method(Type type, string name) => type.GetMethod(name, Any) ?? throw Renamed(type, name);

    private static StepException Renamed(Type type, string name) => new($"{type.Name}.{name} no longer exists. Update windows/tools/AtelierDofus.Screenshots.");
}
