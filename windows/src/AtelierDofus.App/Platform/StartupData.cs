using System.IO;
using System.Reflection;
using AtelierDofus.Core.Storage;

namespace AtelierDofus.App.Platform;

public static class StartupData
{
    public const string BuildKey = "AtelierDofus.Build";
    public const string PublishedBuild = "Published";
    private const string Option = "--data-dir";

    public static DataDirectory DirectoryFrom(string[] arguments)
    {
        var app = typeof(StartupData).Assembly;
        return DirectoryFrom(arguments, Assembly.GetEntryAssembly() == app, IsPublished(app));
    }

    internal static DataDirectory DirectoryFrom(string[] arguments, bool startedAsApp, bool published)
    {
        var option = Array.FindIndex(arguments, LooksLikeTheOption);
        if (option >= 0 && FolderIn(arguments, option) is { } folder) return new(Path.GetFullPath(folder));
        if (!startedAsApp) throw new InvalidOperationException($"Only the app itself may open the default data folder. Pass {Option}.");
        if (option >= 0) throw new DataDirectoryRequiredException($"Option {Option} incorrecte. Donne un dossier, par exemple : AtelierDofus.exe {Option} C:\\Temp\\atelier-test");
        if (!published) throw new DataDirectoryRequiredException($"This is a development build of Atelier Dofus, so it does not open the real data in {DataDirectory.Default.Path}. Start it with {Option} <folder>, for example: dotnet run --project windows/src/AtelierDofus.App -- {Option} C:\\Temp\\atelier-test");
        return DataDirectory.Default;
    }

    private static bool LooksLikeTheOption(string argument) =>
        string.Concat(argument.Where(char.IsAsciiLetter)).StartsWith("data", StringComparison.OrdinalIgnoreCase);

    private static string? FolderIn(string[] arguments, int option)
    {
        var value = arguments[option] == Option ? arguments.ElementAtOrDefault(option + 1)
            : arguments[option].StartsWith($"{Option}=", StringComparison.Ordinal) ? arguments[option][(Option.Length + 1)..]
            : null;
        return string.IsNullOrWhiteSpace(value) || value.StartsWith('-') ? null : value;
    }

    internal static bool IsPublished(Assembly assembly) =>
        assembly.GetCustomAttributes<AssemblyMetadataAttribute>().Any(attribute => attribute.Key == BuildKey && attribute.Value == PublishedBuild);
}

public sealed class DataDirectoryRequiredException(string message) : Exception(message);
