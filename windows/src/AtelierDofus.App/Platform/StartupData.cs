using System.IO;
using System.Reflection;
using AtelierDofus.Core.Storage;

namespace AtelierDofus.App.Platform;

public static class StartupData
{
    private const string Option = "--data-dir";

    public static DataDirectory DirectoryFrom(string[] arguments)
    {
        var option = Array.IndexOf(arguments, Option);
        if (option >= 0 && option + 1 < arguments.Length) return new(Path.GetFullPath(arguments[option + 1]));
        return Assembly.GetEntryAssembly() == typeof(StartupData).Assembly ? DataDirectory.Default : throw new InvalidOperationException($"Only the app itself may open the default data folder. Pass {Option}.");
    }
}
