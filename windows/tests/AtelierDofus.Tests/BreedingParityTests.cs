using System.Text.Json.Nodes;
using AtelierDofus.Core.Breeding;
using AtelierDofus.Core.Items;
using AtelierDofus.Core.Ocr;
using AtelierDofus.Core.Storage;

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

    [Fact]
    public void Births_read_on_screen_match_the_site()
    {
        foreach (var entry in SiteParity.Cases("breeding", "births"))
        {
            object? actual;
            try
            {
                actual = Described(BirthReading.Of(BirthIn(entry), FamilyOf(entry), entry.Read<List<Pairing>>("pairings"), entry.Read<HashSet<int>>("done"), entry.Read<int?>("active")));
            }
            catch (UnreadableBirthException unreadable)
            {
                actual = new { Error = unreadable.Message };
            }
            SiteParity.AssertSame(entry["expected"], actual, entry);
        }
    }

    [Fact]
    public void Names_to_paste_match_the_site()
    {
        foreach (var entry in SiteParity.Cases("breeding", "names"))
        {
            using var data = new TemporaryData();
            using var database = data.Open();
            var family = FamilyOf(entry);
            var stables = new StableStore(database);
            stables.SetPlan(family, entry.Read<StablePlan>("plan"));
            foreach (var pairing in entry.Read<List<int>>("ticked")) stables.SetDone(family, pairing, true);
            List<string> copied = [];
            var isBusy = false;
            var names = new BirthNames(stables, name =>
            {
                if (!isBusy) copied.Add(name);
                return !isBusy;
            });

            foreach (var step in entry["steps"]!.AsArray().Select(step => step!))
            {
                isBusy = step["busy"]?.GetValue<bool>() ?? false;
                switch (step.Read<string>("op"))
                {
                    case "start": names.Listen(family); break;
                    case "birth": names.Note(BirthIn(step)); break;
                    case "paste": names.NotePaste(step.Read<string>("text")); break;
                    case "next": names.Step(1); break;
                    case "previous": names.Step(-1); break;
                    case "copy": names.Follow(step.Read<string>("name"), step["pairing"]?.GetValue<int>(), step["role"]?.GetValue<string>() switch { "male" => Sex.Male, "female" => Sex.Female, _ => null }); break;
                    case "tick": stables.SetDone(family, step.Read<int>("pairing"), step.Read<bool>("isDone")); break;
                    default: throw new NotSupportedException();
                }
                var actual = new
                {
                    Queued = names.Queued is { } queued ? new { Role = queued.Role.ToString().ToLowerInvariant(), queued.Name, PairingIndex = queued.Pairing } : null,
                    stables.Of(family).Done,
                    Copied = copied.ToList(),
                    Log = names.Log.Select(birth => new { Reading = Described(birth.Reading), Error = birth.Remark, birth.Copied }),
                };
                SiteParity.AssertSame(step["expected"], actual, step);
                copied.Clear();
            }
        }
    }

    [Fact]
    public void Fuel_costs_match_the_site()
    {
        foreach (var entry in SiteParity.Cases("breeding", "fuels"))
        {
            var prices = entry.Read<Dictionary<long, long>>("prices");
            var costs = FuelCost.Compare([.. GameData.BreedingFuels.Where(fuel => fuel.Gauge == entry.Read<string>("gauge"))], id => prices.TryGetValue(id, out var price) ? price : null);
            SiteParity.AssertSame(entry["expected"], costs.Select(cost => new { cost.Fuel.Id, cost.PerTenThousand, cost.Tier, cost.IsBestOfTier }), entry);
        }
    }

    private static object? Described(BirthReading? reading) => reading is null ? null : new
    {
        ChildId = reading.Child.Id,
        reading.Sex,
        FatherId = reading.Father.Id,
        MotherId = reading.Mother.Id,
        Names = new { M = reading.NameOf(Sex.Male), F = reading.NameOf(Sex.Female) },
        PairingIndex = reading.Pairing,
    };

    private static BirthSighting BirthIn(JsonNode entry)
    {
        var birth = entry["birth"]!;
        ParentSide? father = birth.Read<string?>("father") switch { "left" => ParentSide.Left, "right" => ParentSide.Right, _ => null };
        return new(birth.Read<string>("child"), birth.Read<int?>("generation"), birth.Read<string>("left_parent"), birth.Read<string>("right_parent"), birth.Read<Sex?>("sex"), father, int.Parse(birth["card"]?.GetValue<string>() ?? "0"), int.Parse(birth["litter"]?.GetValue<string>() ?? "0"));
    }

    private static MountFamily FamilyOf(JsonNode entry) => MountFamily.Find(entry.Read<string>("family"))!;
}
