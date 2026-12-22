using AtelierDofus.Core.Text;

namespace AtelierDofus.App.ViewModels;

internal static class BreedingText
{
    public static string Chance(double probability) => $"{Rounding.Whole(probability * 100)} %";

    public static string Counted(int count, string singular, string? plural = null) => $"{count} {(count > 1 ? plural ?? singular + "s" : singular)}";
}
