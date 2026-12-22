using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using AtelierDofus.App.ViewModels;
using CommunityToolkit.Mvvm.Input;

namespace AtelierDofus.App.Views;

public static class Names
{
    public static ICommand Copy { get; } = new RelayCommand<string>(CopyToClipboard);

    private static void CopyToClipboard(string? name)
    {
        if (string.IsNullOrEmpty(name)) return;
        Notify(TryCopy(name) ? $"Nom copié · {name}" : "Le presse-papiers est occupé, réessaie.");
    }

    public static bool TryCopy(string name)
    {
        try
        {
            Clipboard.SetText(name);
            return true;
        }
        catch (ExternalException)
        {
            return false;
        }
    }

    private static void Notify(string message) => (Application.Current?.MainWindow?.DataContext as ShellViewModel)?.Notifications.Show(message);
}
