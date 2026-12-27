using AtelierDofus.Core.Text;
using AtelierDofus.Core.Trading;

namespace AtelierDofus.App.ViewModels;

internal static class EstimateText
{
    public static string Money(Estimate estimate) => estimate.Bound switch
    {
        Bound.AtLeast => $"≥ {French.Money(estimate.Value)}",
        Bound.AtMost => $"≤ {French.Money(estimate.Value)}",
        _ => French.Money(estimate.Value),
    };

    public static string Spoken(Estimate estimate, Func<double, string> format) => estimate.Bound switch
    {
        Bound.AtLeast => $"au moins {format(estimate.Value)}",
        Bound.AtMost => $"au mieux {format(estimate.Value)}",
        _ => format(estimate.Value),
    };
}
