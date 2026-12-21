using System.Text.Json.Nodes;
using AtelierDofus.Core.Breeding;
using AtelierDofus.Core.Ocr;

namespace AtelierDofus.Tests;

public sealed class BreedingParityTests
{
    private sealed record Chance(string ColourId, bool Target, double Probability);

    private sealed record Outcome(IReadOnlyList<string> Labels, string ColourId, string NameSuffix, double Probability);

    [Fact]
    public void Families_match_the_site()
    {
        var cases = SiteParity.Cases("breeding", "families").ToList();
        Assert.Equal(MountFamily.All.Select(family => family.Id), cases.Select(entry => entry.Read<string>("family")));
        foreach (var (entry, family) in cases.Zip(MountFamily.All))
        {
            var app = new
            {
                Family = family.Id,
                family.Label,
                Colours = family.Colours.Select(colour => new { colour.Id, colour.Label, colour.Generation, Recipes = colour.Recipes.Select(recipe => new[] { recipe.First.Id, recipe.Second.Id }), Type = family.SortedType(colour), GameType = MountFamily.GameType(colour) }),
                Types = family.Types.Select(type => new { Type = type, family.ColourOfType(type)!.Id }),
                Codes = family.Codes.Select(colour => new { colour.Code, colour.Id }),
            };
            SiteParity.AssertSame(entry, app, entry);
        }
    }

    [Fact]
    public void Plans_match_the_site() => Parallel.ForEach(SiteParity.Cases("breeding", "plans").ToList(), entry =>
    {
        var family = FamilyOf(entry);
        var objective = entry.Read<string>("mode") == "success" ? BreedingObjective.Success : BreedingObjective.Genetons;
        var missing = entry.Read<List<string>>("missing").Select(id => family.Colour(id)!).ToHashSet();
        var plan = StablePlanner.Plan(new(family, entry.Read<List<string>>("names"), objective, missing, entry.Read<bool>("avoidObtained")));

        SiteParity.AssertSame(entry["plan"], plan, entry);

        var order = PlanOrder.Of(plan, family);
        SiteParity.AssertSame(entry["groups"], order.Groups.Select(group => new { group.Generation, Targets = group.Targets.Select(target => $"{target.Count} {target.Name}"), Rows = group.Steps.Select(step => step.Index) }), entry);
        SiteParity.AssertSame(entry["finalRows"], order.FinalSteps.Select(step => step.Index), entry);
        SiteParity.AssertSame(entry["order"], order.Steps.Select(step => step.Index), entry);
    });

    [Fact]
    public void Births_of_a_couple_match_the_site()
    {
        foreach (var entry in SiteParity.Cases("breeding", "couples"))
        {
            var family = FamilyOf(entry);
            var father = MountNames.Parse(entry.Read<string>("father"), family)!;
            var mother = MountNames.Parse(entry.Read<string>("mother"), family)!;

            SiteParity.AssertSame(entry["descriptions"], new[] { father.Description, mother.Description }, entry);
            SiteParity.AssertSame(entry.Read<List<Chance>>("chances"), Offspring.Chances(father, mother).Select(chance => new Chance(chance.Colour.Id, chance.IsTarget, chance.Probability)), entry);
            SiteParity.AssertSame(entry.Read<List<Outcome>>("outcomes"), Offspring.Outcomes(father, mother).Select(outcome => new Outcome(outcome.Labels, outcome.Colour.Id, outcome.NameSuffix, outcome.Probability)), entry);
        }
    }

    [Fact]
    public void Built_names_match_the_site()
    {
        foreach (var entry in SiteParity.Cases("breeding", "builtNames"))
        {
            var family = FamilyOf(entry);
            MountColour ColourOf(string role) => family.Colour(entry.Read<string>(role))!;
            var name = MountNames.GameName(entry.Read<Sex>("sex"), ColourOf("child"), entry.Read<bool>("wild") ? [] : [ColourOf("first"), ColourOf("second")]);
            Assert.Equal(entry.Read<string>("expected"), name);
        }
    }

    [Fact]
    public void Repaired_names_match_the_site()
    {
        foreach (var entry in SiteParity.Cases("breeding", "repairs")) SiteParity.AssertSame(entry["expected"], MountNameRepair.Repair(entry.Read<string>("read"), FamilyOf(entry)), entry);
    }

    [Fact]
    public void Stable_captures_match_the_site()
    {
        foreach (var entry in SiteParity.Cases("breeding", "captures")) SiteParity.AssertSame(entry["expected"], StableCapture.Read(new(entry.Read<List<OcrLine>>("lines")), FamilyOf(entry)), entry);
    }

    [Fact]
    public void Typed_names_match_the_site()
    {
        foreach (var entry in SiteParity.Cases("breeding", "drafts")) SiteParity.AssertSame(entry["expected"], MountNames.ReadDraft(entry.Read<string>("draft"), FamilyOf(entry)), entry);
    }

    private static MountFamily FamilyOf(JsonNode entry) => MountFamily.Find(entry.Read<string>("family"))!;
}
