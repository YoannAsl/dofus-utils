using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using AtelierDofus.App.Capture;
using AtelierDofus.App.Platform;
using AtelierDofus.App.ViewModels;

namespace AtelierDofus.App.Views;

public partial class MainWindow : Window
{
    private readonly CaptureCoordinator coordinator;

    public MainWindow(ShellViewModel shell, CaptureCoordinator coordinator)
    {
        this.coordinator = coordinator;
        InitializeComponent();
        DataContext = shell;
    }

    public event Action? HiddenToTray;

    public void BringToFront()
    {
        Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
    }

    public Task ReadImageFileAsync(string path)
    {
        try
        {
            return coordinator.ReadImageAsync(ImageConversion.FromFile(path));
        }
        catch (Exception error) when (error is System.IO.IOException or System.IO.FileFormatException or NotSupportedException or UnauthorizedAccessException)
        {
            ((ShellViewModel)DataContext).Notifications.Show("Image requise pour lire une capture HDV.");
            return Task.CompletedTask;
        }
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
        var pastesImage = e.Key == Key.V && Keyboard.Modifiers == ModifierKeys.Control && Clipboard.ContainsImage() && !Clipboard.ContainsText();
        if (!pastesImage || Clipboard.GetImage() is not { } image) return;
        e.Handled = true;
        _ = coordinator.ReadImageAsync(ImageConversion.FromBitmap(image));
    }
}
