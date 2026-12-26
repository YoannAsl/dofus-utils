using System.Globalization;

namespace AtelierDofus.Core.Text;

public static class French
{
    private const int NamedPrices = 3;

    public static CultureInfo Culture { get; } = CultureInfo.GetCultureInfo("fr-FR");
    public static StringComparer Alphabetical { get; } = StringComparer.Create(Culture, ignoreCase: true);

    public static string Number(long value) => value.ToString("N0", Culture);

    public static string Price(long? value) => value is { } price ? Number(price) : "–";

    public static string Money(double value) => $"{Number((long)Rounding.Whole(value))} k";

    public static string Ago(TimeSpan age) => age switch
    {
        { TotalMinutes: < 1 } => "à l’instant",
        { TotalHours: < 1 } => $"il y a {age.Minutes} min",
        { TotalDays: < 1 } => $"il y a {age.Hours} h",
        { TotalDays: < 60 } => $"il y a {age.Days} j",
        { TotalDays: < 730 } => $"il y a {age.Days / 30} mois",
        _ => $"il y a {age.Days / 365} ans",
    };

    public static string AtLeast(string amount, bool isIncomplete) => isIncomplete ? $"≥ {amount}" : amount;

    public static string Gain(double value) => $"{(value > 0 ? "+" : "")}{Money(value)}";

    public static string Decimal(double value) => value.ToString("#,##0.##", Culture);

    public static string List(IReadOnlyList<string> names) => names.Count < 2 ? string.Concat(names) : $"{string.Join(", ", names.SkipLast(1))} et {names[^1]}";

    public static string Plural(long count, string singular, string? plural = null) => count == 1 ? singular : plural ?? singular + "s";

    public static string WithCurlyApostrophes(string text) => text.Replace('\'', '’');

    public static string MissingPrices(int count) => $"{Number(count)} prix {Plural(count, "manquant")}";

    public static string? MissingPrices(IReadOnlyList<string> names) => names.Count == 0 ? null : $"{MissingPrices(names.Count)} : {string.Join(", ", names.Take(NamedPrices))}{(names.Count > NamedPrices ? "…" : "")}";
}
