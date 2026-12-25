using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AtelierDofus.App.ViewModels;

public sealed partial class Notifications : ObservableObject
{
    private readonly DispatcherTimer expiry = new() { Interval = TimeSpan.FromSeconds(7) };
    private Action? undo;

    public Notifications() => expiry.Tick += (_, _) => Dismiss();

    [ObservableProperty]
    public partial string? Message { get; private set; }

    [ObservableProperty]
    public partial bool CanUndo { get; private set; }

    public void Show(string message, Action? undoAction = null)
    {
        undo = undoAction;
        Message = message;
        CanUndo = undoAction is not null;
        expiry.Stop();
        expiry.Start();
    }

    [RelayCommand]
    private void Undo()
    {
        var chosen = undo;
        Dismiss();
        chosen?.Invoke();
    }

    [RelayCommand]
    private void Dismiss()
    {
        expiry.Stop();
        Message = null;
        CanUndo = false;
        undo = null;
    }
}
