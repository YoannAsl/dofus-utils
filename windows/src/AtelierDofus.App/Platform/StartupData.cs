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
        var option = Array.IndexOf(arguments, Option);
        if (option >= 0 && option + 1 < arguments.Length) return new(Path.GetFullPath(arguments[option + 1]));
        if (!startedAsApp) throw new InvalidOperationException($"Only the app itself may open the default data folder. Pass {Option}.");
        if (!published) throw new DataDirectoryRequiredException($"This is a development build of Atelier Dofus, so it does not open the real data in {DataDirectory.Default.Path}. Start it with {Option} <folder>, for example: dotnet run --project windows/src/AtelierDofus.App -- {Option} C:\\Temp\\atelier-test");
        return DataDirectory.Default;
    }

    internal static bool IsPublished(Assembly assembly) =>
        assembly.GetCustomAttributes<AssemblyMetadataAttribute>().Any(attribute => attribute.Key == BuildKey && attribute.Value == PublishedBuild);
}

public sealed class DataDirectoryRequiredException(string message) : Exception(message);
