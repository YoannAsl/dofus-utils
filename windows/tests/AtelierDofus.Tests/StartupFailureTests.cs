using AtelierDofus.App.Platform;
using AtelierDofus.Core.Storage;

namespace AtelierDofus.Tests;

public sealed class StartupFailureTests : IDisposable
{
    private readonly TemporaryData data = new();

    public void Dispose() => data.Dispose();

    [Theory]
    [InlineData("INSERT INTO settings (name, value) VALUES ('vente-du-jeu:x', '{')")]
    [InlineData("INSERT INTO capture_reviews (item_name, lots, warnings, raw_text, problem, seen_at, times) VALUES ('x', '[]', '[]', '', 'Unknown', '2026-12-01T12:00:00.0000000+00:00', 1)")]
    [InlineData("INSERT INTO prices VALUES (289, 1, 'hier')")]
    public void An_unreadable_entry_is_explained_in_French_and_kept(string write)
    {
        using var database = data.Open();
        database.Execute(write);
        var rows = Rows(database);

        var error = Record.Exception(() => OpenStores(database));

        Assert.NotNull(error);
        Assert.Equal(
            $"Une erreur inattendue s’est produite. Une donnée enregistrée est peut-être illisible.\n\nTes données sont dans {data.Directory.Path}.\nLes sauvegardes automatiques sont dans {data.Directory.BackupsFolder}.",
            StartupFailure.Message(error, data.Directory));
        Assert.Equal(rows, Rows(database));
    }

    [Fact]
    public void A_known_failure_keeps_its_own_explanation()
    {
        using (var database = data.Open()) database.Execute("PRAGMA user_version = 99");

        var error = Assert.Throws<UnsupportedDatabaseException>(() => data.Open());

        Assert.StartsWith("La base de données vient d’une version plus récente d’Atelier Dofus.\n\n", StartupFailure.Message(error, data.Directory));
    }

    private static void OpenStores(AtelierDatabase database)
    {
        var log = new TradeLog(database, new PriceStore(database));
        _ = new GameSaleStore(database, log);
        _ = new ReviewStore(database, new PngFiles());
    }

    private static long Rows(AtelierDatabase database) =>
        database.Query("SELECT (SELECT COUNT(*) FROM settings) + (SELECT COUNT(*) FROM capture_reviews) + (SELECT COUNT(*) FROM prices)", row => row.GetInt64(0)).Single();
}
