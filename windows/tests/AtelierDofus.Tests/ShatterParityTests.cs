using System.Text.Json.Nodes;
using AtelierDofus.App.ViewModels;
using AtelierDofus.Core.Items;
using AtelierDofus.Core.Trading;

namespace AtelierDofus.Tests;

public sealed class ShatterParityTests
{
    private sealed record SiteLine(double Jet, double Weight, double RuneValue, bool Negative, bool Exo, long? Price);

    private sealed record SiteRow(double? RunesWithoutFocus, double? KamasWithoutFocus, double? RunesWithFocus, double? KamasWithFocus);

    private sealed record SiteOption(int? Index, double Value);

    private sealed record ShownLine(int Rune, string Label, long? From, long? To, long Jet, bool IsMalus, bool IsExo)
    {
        public static ShownLine Of(ShatterLine line) => new(line.Rune!.Id, line.Label, line.From, line.To, line.Jet, line.IsMalus, line.IsExo);
    }

    [Fact]
    public void Forecasts_match_the_site()
    {
        foreach (var entry in SiteParity.Cases("shatter", "forecasts"))
        {
            var lines = entry.Read<List<SiteLine>>("lines").Select(line => new ShatterInput(line.Jet, line.Weight, line.RuneValue, line.Negative, line.Exo, line.Price)).ToList();
            var forecast = ShatterForecast.Of(entry.Read<int>("level"), entry.Read<double>("coefficient"), lines);
            var expected = entry["expected"]!;
            SiteParity.AssertSame(expected.Read<List<SiteRow>>("rows"), forecast.Rows.Select(row => new SiteRow(row.WithoutFocus.Runes, row.WithoutFocus.Kamas, row.WithFocus.Runes, row.WithFocus.Kamas)), entry);
            SiteParity.AssertSame(expected.Read<List<SiteOption>>("options"), forecast.Options.Select(option => new SiteOption(option.FocusedLine, option.Value)), entry);
            SiteParity.AssertSame((expected.Read<int>("missing"), expected.Read<double?>("totalWithoutFocus")).ToString(), (forecast.Missing, forecast.TotalWithoutFocus).ToString(), entry);
        }
    }

    [Fact]
    public void Break_even_coefficients_match_the_site()
    {
        foreach (var entry in SiteParity.Cases("shatter", "breakEvens"))
        {
            SiteParity.AssertSame(entry.Read<double?>("expected"), ShatterForecast.BreakEvenCoefficient(entry.Read<long>("cost"), entry.Read<double>("coefficient"), entry.Read<double>("best")), entry);
        }
    }

    [Fact]
    public void Item_captures_are_read_like_the_site()
    {
        foreach (var entry in SiteParity.Cases("shatter", "captures"))
        {
            var capture = ItemCapture.Read(entry.Read<List<string>>("texts"));
            SiteParity.AssertSame(entry["expected"]!.Read<ItemCapture>(), capture, entry);
        }
    }

    [Fact]
    public void Lines_and_read_jets_match_the_site()
    {
        foreach (var entry in SiteParity.Cases("shatter", "items"))
        {
            var built = ShatterLine.Of(new(new(1, "Objet"), entry.Read<List<ItemEffect>>("effects")));
            SiteParity.AssertSame(entry.Read<List<ShownLine>>("built"), built.Select(ShownLine.Of), entry);
            var applied = ShatterLine.Apply(built, entry.Read<List<ReadEffect>>("read"));
            SiteParity.AssertSame(entry.Read<List<ShownLine>>("applied"), applied.Lines.Select(ShownLine.Of), entry);
            SiteParity.AssertSame(entry.Read<List<int>>("unread"), applied.Unread.Order(), entry);
            SiteParity.AssertSame(entry.Read<List<List<long>>>("clamped"), applied.Lines.Select(line => entry.Read<List<long>>("jets").Select(jet => line.Clamp(jet))), entry);
        }
    }

    [Fact]
    public void Typed_coefficients_match_the_site()
    {
        foreach (var entry in SiteParity.Cases("shatter", "coefficients")) SiteParity.AssertSame(entry.Read<double?>("expected"), FormNumbers.Coefficient(entry.Read<string>("text")), entry);
    }
}
