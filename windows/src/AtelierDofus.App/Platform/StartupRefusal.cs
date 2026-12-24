using System.IO;
using System.Windows;

namespace AtelierDofus.App.Platform;

internal static class StartupRefusal
{
    public const int ExitCode = 2;

    public static void Explain(string message)
    {
        if (NativeMethods.GetStdHandle(NativeMethods.StdErrorHandle) is 0 or -1 && !NativeMethods.AttachConsole(NativeMethods.AttachParentProcess))
        {
            MessageBox.Show(message, "Atelier Dofus ne démarre pas", MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }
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
