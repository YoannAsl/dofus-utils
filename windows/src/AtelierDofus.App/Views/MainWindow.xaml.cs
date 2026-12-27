using System.ComponentModel;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using AtelierDofus.App.Capture;
using AtelierDofus.App.Platform;
using AtelierDofus.App.ViewModels;
using AtelierDofus.Core.Imaging;

namespace AtelierDofus.App.Views;

public partial class MainWindow : Window
{
    private const double WidthForFullMenu = 1100;
    private const double WidthForPanelBesidePage = 1500;

    public static readonly DependencyProperty HasShortMenuProperty = DependencyProperty.Register(nameof(HasShortMenu), typeof(bool), typeof(MainWindow));

    private readonly CaptureCoordinator coordinator;
    private PagePlace? left;

    public MainWindow(ShellViewModel shell, CaptureCoordinator coordinator)
    {
        this.coordinator = coordinator;
        InitializeComponent();
        DataContext = shell;
        shell.LeavingForItem += item => left = PagePlace.Of(PageHost, item);
        shell.CameBack += () => FormFocus.WhenReady(this, () => left?.ReturnTo(PageHost));
        AllowDrop = true;
        Arrange(Width);
        SizeChanged += (_, change) => Arrange(change.NewSize.Width);
    }

    public bool HasShortMenu
    {
        get => (bool)GetValue(HasShortMenuProperty);
        private set => SetValue(HasShortMenuProperty, value);
    }

    public event Action? HiddenToTray;

    public void BringToFront()
    {
        Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
    }

    public Task ReadImageFilesAsync(IReadOnlyList<string> paths) => ReadImagesAsync(paths.Select(ImageIn).OfType<PixelImage>());

    private void Arrange(double width)
    {
        HasShortMenu = width < WidthForFullMenu;
        ((ShellViewModel)DataContext).Reviews.CoversPage = width < WidthForPanelBesidePage;
    }

    private PixelImage? ImageIn(string path)
    {
        try
        {
            return ImageConversion.FromFile(path);
        }
        catch (Exception error) when (error is System.IO.IOException or System.IO.FileFormatException or NotSupportedException or UnauthorizedAccessException)
        {
            ((ShellViewModel)DataContext).Notifications.Show("Image requise pour lire une capture.");
            return null;
        }
    }

    private Task ReadImagesAsync(IEnumerable<PixelImage> images)
    {
        var page = ((ShellViewModel)DataContext).Current.Page;
        if (page is BreedingViewModel { ReadsImagesNow: true } breeding) return breeding.ReadImagesAsync(images);
        if (images.FirstOrDefault() is not { } image) return Task.CompletedTask;
        return page is ShatterCalculatorViewModel calculator ? calculator.ReadImageAsync(image) : coordinator.ReadImageAsync(image);
    }

    protected override void OnPreviewDragOver(DragEventArgs e)
    {
        base.OnPreviewDragOver(e);
        if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
        e.Effects = DragDropEffects.Copy;
        e.Handled = true;
    }

    protected override void OnPreviewDrop(DragEventArgs e)
    {
        base.OnPreviewDrop(e);
        if (e.Data.GetData(DataFormats.FileDrop) is not string[] { Length: > 0 } files) return;
        e.Handled = true;
        _ = ReadImageFilesAsync(files);
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (Application.Current.Dispatcher.HasShutdownStarted) return;
        e.Cancel = true;
        Hide();
        HiddenToTray?.Invoke();
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (e.Key != Key.V || Keyboard.Modifiers != ModifierKeys.Control) return;
        if (ClipboardImage.Paste(ClipboardImage.Read, Keyboard.FocusedElement is TextBoxBase, ((ShellViewModel)DataContext).Notifications) is not { } image) return;
        e.Handled = true;
        _ = ReadImagesAsync([ImageConversion.FromBitmap(image)]);
    }
}
