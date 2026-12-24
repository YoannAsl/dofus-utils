using System.IO;
using System.Windows;

namespace AtelierDofus.App.Platform;

internal static class StartupRefusal
{
    public const int ExitCode = 2;
    public static readonly TimeSpan ReadingTime = TimeSpan.FromSeconds(60);

    public static void Refuse(string message)
    {
        if (NativeMethods.GetStdHandle(NativeMethods.StdErrorHandle) is 0 or -1 && !NativeMethods.AttachConsole(NativeMethods.AttachParentProcess))
        {
            _ = Task.Delay(ReadingTime).ContinueWith(_ => Environment.Exit(ExitCode), TaskScheduler.Default);
            MessageBox.Show(message, "Atelier Dofus ne démarre pas", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        else
        {
            Write(message);
        }
        Environment.Exit(ExitCode);
    }

    private static void Write(string message)
    {
        try
        {
            using var error = new StreamWriter(Console.OpenStandardError());
            error.WriteLine();
            error.WriteLine(message);
        }
        catch (IOException)
        {
        }
    }
}
