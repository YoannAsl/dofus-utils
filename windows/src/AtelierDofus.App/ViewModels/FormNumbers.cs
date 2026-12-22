using System.Globalization;
using AtelierDofus.Core.Prices;

namespace AtelierDofus.App.ViewModels;

public static class FormNumbers
{
    public static long? Quantity(string text) =>
        long.TryParse(string.Concat(text.Where(character => !char.IsWhiteSpace(character))), NumberStyles.None, CultureInfo.InvariantCulture, out var quantity) && quantity is > 0 and <= int.MaxValue ? quantity : null;

    public static long? Amount(string text) => text.Trim() == "0" ? 0 : PriceRules.Parse(text);

    public static string CoefficientText(double coefficient) => coefficient.ToString(CultureInfo.InvariantCulture).Replace('.', ',');

    public static double? Coefficient(string text) =>
        double.TryParse(text.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var coefficient) && coefficient > 0 && double.IsFinite(coefficient) ? coefficient : null;
}
