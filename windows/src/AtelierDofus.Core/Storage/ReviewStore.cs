using System.Globalization;
using System.Text.Json;
using AtelierDofus.Core.Capture;
using AtelierDofus.Core.Imaging;
using AtelierDofus.Core.Items;
using AtelierDofus.Core.Ocr;
using Microsoft.Data.Sqlite;

namespace AtelierDofus.Core.Storage;

public sealed class ReviewStore
{
    public const int MostReviews = 50;
    private const long MostImageBytes = 20_000_000;

    private readonly AtelierDatabase database;
    private readonly IImageFiles images;
    private readonly List<CaptureReview> reviews;

    public ReviewStore(AtelierDatabase database, IImageFiles images)
    {
        this.database = database;
        this.images = images;
        reviews = database.Query("SELECT item_name, level, average_price, lots, warnings, raw_text, problem, seen_at, times, image FROM capture_reviews ORDER BY seen_at DESC", Read);
        DeleteImagesNoReviewUses();
    }

    public IReadOnlyList<CaptureReview> All => reviews;

    public CaptureReview Add(AuctionReading reading, CaptureProblem problem, PixelImage preview, DateTimeOffset seenAt)
    {
        var repeated = reviews.Where(older => IsSameItem(older.Reading, reading)).ToList();
        var review = new CaptureReview(reading, problem, seenAt, repeated.Sum(older => older.Times) + 1, SaveImage(preview));
        database.InTransaction(() =>
        {
            foreach (var older in repeated) DeleteRow(older);
            Insert(review);
        });
        reviews.RemoveAll(repeated.Contains);
        reviews.Insert(0, review);
        foreach (var older in repeated) DeleteImage(older);
        RemoveBeyondLimits();
        return review;
    }

    public PixelImage? LoadImage(CaptureReview review)
    {
        if (review.ImageName is not { } name) return null;
        try
        {
            return images.Read(ImagePath(name));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or NotSupportedException or FormatException)
        {
            return null;
        }
    }

    public bool RemoveSameItem(AuctionReading reading)
    {
        var resolved = reviews.Where(review => IsSameItem(review.Reading, reading)).ToList();
        foreach (var review in resolved) Remove(review);
        return resolved.Count > 0;
    }

    public bool Remove(CaptureReview review)
    {
        if (!reviews.Remove(review)) return false;
        DeleteRow(review);
        DeleteImage(review);
        return true;
    }

    public bool PutBack(CaptureReview review, PixelImage? image)
    {
        if (reviews.Any(other => IsSameItem(other.Reading, review.Reading))) return false;
        var restored = review with { ImageName = image is null ? null : SaveImage(image) };
        Insert(restored);
        reviews.Insert(reviews.TakeWhile(other => other.SeenAt > restored.SeenAt).Count(), restored);
        return true;
    }

    private static bool IsSameItem(AuctionReading one, AuctionReading other)
    {
        var name = ItemNameIndex.KeyOf(one.ItemName ?? "");
        return name == ItemNameIndex.KeyOf(other.ItemName ?? "") && (name.Length > 0 || one.Lots.SequenceEqual(other.Lots));
    }

    private void RemoveBeyondLimits()
    {
        var bytes = 0L;
        var kept = 0;
        foreach (var review in reviews.ToList())
        {
            bytes += review.ImageName is { } name && new FileInfo(ImagePath(name)) is { Exists: true } file ? file.Length : 0;
            if (kept > 0 && (kept >= MostReviews || bytes > MostImageBytes)) Remove(review);
            else kept++;
        }
    }

    private string? SaveImage(PixelImage preview)
    {
        var name = $"{Guid.NewGuid():N}{images.Extension}";
        try
        {
            Directory.CreateDirectory(database.Directory.ReviewsFolder);
            images.Write(preview, ImagePath(name));
            return name;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private void DeleteImage(CaptureReview review)
    {
        if (review.ImageName is { } name) DeleteFile(ImagePath(name));
    }

    private void DeleteImagesNoReviewUses()
    {
        if (!Directory.Exists(database.Directory.ReviewsFolder)) return;
        var used = reviews.Select(review => review.ImageName).ToHashSet();
        foreach (var file in Directory.GetFiles(database.Directory.ReviewsFolder, $"*{images.Extension}").Where(file => !used.Contains(Path.GetFileName(file)))) DeleteFile(file);
    }

    private static void DeleteFile(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
        }
    }

    private string ImagePath(string name) => Path.Combine(database.Directory.ReviewsFolder, name);

    private void DeleteRow(CaptureReview review) =>
        database.Execute("DELETE FROM capture_reviews WHERE seen_at = $seenAt AND item_name IS $name", ("$seenAt", Stamp(review.SeenAt)), ("$name", review.Reading.ItemName));

    private void Insert(CaptureReview review) =>
        database.Execute(
            """
            INSERT INTO capture_reviews (item_name, level, average_price, lots, warnings, raw_text, problem, seen_at, times, image)
            VALUES ($name, $level, $average, $lots, $warnings, $rawText, $problem, $seenAt, $times, $image)
            """,
            ("$name", review.Reading.ItemName), ("$level", review.Reading.Level), ("$average", review.Reading.DisplayedAveragePrice),
            ("$lots", JsonSerializer.Serialize(review.Reading.Lots.Select(lot => new SavedLot(lot.Quantity, lot.TotalPrice)))),
            ("$warnings", JsonSerializer.Serialize(review.Reading.Warnings.Select(warning => warning.ToString()))),
            ("$rawText", review.Reading.RawText), ("$problem", review.Problem.ToString()), ("$seenAt", Stamp(review.SeenAt)), ("$times", review.Times), ("$image", review.ImageName));

    private static string Stamp(DateTimeOffset date) => date.ToString("O", CultureInfo.InvariantCulture);

    private static CaptureReview Read(SqliteDataReader row)
    {
        var lots = JsonSerializer.Deserialize<List<SavedLot>>(row.GetString(3))!.ConvertAll(lot => new LotOffer(lot.Quantity, lot.TotalPrice));
        var warnings = JsonSerializer.Deserialize<List<string>>(row.GetString(4))!.ConvertAll(Enum.Parse<AuctionWarning>);
        var reading = new AuctionReading(row.IsDBNull(0) ? null : row.GetString(0), row.IsDBNull(2) ? null : row.GetInt64(2), lots, warnings, null)
        {
            Level = row.IsDBNull(1) ? null : row.GetInt32(1),
            RawText = row.GetString(5),
        };
        return new(reading, Enum.Parse<CaptureProblem>(row.GetString(6)), DateTimeOffset.Parse(row.GetString(7), CultureInfo.InvariantCulture), row.GetInt32(8), row.IsDBNull(9) ? null : row.GetString(9));
    }

    private sealed record SavedLot(int Quantity, long TotalPrice);
}
