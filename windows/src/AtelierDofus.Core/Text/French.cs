using System.Globalization;

namespace AtelierDofus.Core.Text;

public static class French
{
    public static CultureInfo Culture { get; } = CultureInfo.GetCultureInfo("fr-FR");

    public static string Number(long value) => value.ToString("N0", Culture);

    public static string Price(long? value) => value is { } price ? Number(price) : "–";

    public static string Plural(int count, string singular, string? plural = null) => count == 1 ? singular : plural ?? singular + "s";
}
