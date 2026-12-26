using AtelierDofus.Core.Text;
using AtelierDofus.Core.Trading;

namespace AtelierDofus.App.ViewModels;

public sealed record ShatterConclusion(string Case, string Lead, string Amount, string Rest, bool IsGain, bool IsLoss)
{
    public string Text => Lead + Amount + Rest;

    public static ShatterConclusion Missing(string text) => new("", text, "", "", false, false);

    public static ShatterConclusion OfPurchase(Estimate gain, bool isCoefficientKnown) => Of(gain, isCoefficientKnown, "Si tu l’achètes", "Achète-le pour le briser : ", "Ne l’achète pas pour le briser : ");

    public static ShatterConclusion OfCraft(Estimate gain, bool isCoefficientKnown) => Of(gain, isCoefficientKnown, "Si tu le craftes", "Crafte-le pour le briser : ", "Ne le crafte pas pour le briser : ");

    private static ShatterConclusion Of(Estimate gain, bool isCoefficientKnown, string when, string advice, string warning)
    {
        var dependsOnPrices = gain is { Bound: not Bound.Exact, IsSurelyPositive: false, IsSurelyNegative: false };
        var isGain = isCoefficientKnown && gain.IsSurelyPositive;
        var isLoss = isCoefficientKnown && gain.IsSurelyNegative;
        var lead = isGain ? advice
            : isLoss ? warning
            : (dependsOnPrices, isCoefficientKnown) switch
            {
                (true, true) => "À confirmer avec les prix manquants : ",
                (true, false) => "À confirmer avec les prix manquants et le coefficient affiché en jeu : ",
                (false, false) => "À confirmer avec le coefficient affiché en jeu : ",
                _ => "Ni gain ni perte : ",
            };
        return new(when, lead, EstimateText.Spoken(gain, French.Gain), " en le brisant.", isGain, isLoss);
    }
}
