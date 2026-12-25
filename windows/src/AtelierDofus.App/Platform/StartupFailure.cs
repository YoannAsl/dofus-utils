using System.IO;
using AtelierDofus.Core.Storage;
using Microsoft.Data.Sqlite;

namespace AtelierDofus.App.Platform;

internal static class StartupFailure
{
    public static string Message(Exception error, DataDirectory directory)
    {
        var reason = error is UnsupportedDatabaseException or SqliteException or IOException or UnauthorizedAccessException
            ? error.Message
            : "Une erreur inattendue s’est produite. Une donnée enregistrée est peut-être illisible.";
        return $"{reason}\n\nTes données sont dans {directory.Path}.\nLes sauvegardes automatiques sont dans {directory.BackupsFolder}.";
    }
}
