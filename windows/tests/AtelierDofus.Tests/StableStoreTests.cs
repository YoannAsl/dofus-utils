using System.Text.Json;
using AtelierDofus.Core.Breeding;
using AtelierDofus.Core.Storage;

namespace AtelierDofus.Tests;

public sealed class StableStoreTests : IDisposable
{
    private static readonly MountFamily Family = MountFamily.Dragodinde;
    private static readonly string[] Names = ["MPOPOSAUVSAUV", "FORORSAUVSAUV"];

    private readonly TemporaryData data = new();
    private readonly AtelierDatabase database;
    private readonly StableStore stables;

    public StableStoreTests()
    {
        database = data.Open();
        stables = new(database);
    }

    public void Dispose()
    {
        database.Dispose();
        data.Dispose();
    }

    [Fact]
    public void A_stable_never_written_has_the_defaults_of_the_site()
    {
        Assert.Equal(("", BreedingObjective.Genetons, true, null), (stables.Of(Family).Draft, stables.Of(Family).Objective, stables.Of(Family).AvoidsObtained, stables.Of(Family).Plan));
    }

    [Fact]
    public void Everything_comes_back_after_a_restart()
    {
        var plan = StablePlanner.Plan(new(Family, Names));
        stables.SetDraft(Family, "MPOPOSAUVSAUV");
        stables.SetObjective(Family, BreedingObjective.Success);
        stables.SetAvoidsObtained(Family, false);
        stables.SetObtained(Family, [Family.Colours[30]], true);
        stables.SetPlan(Family, plan);
        stables.SetDone(Family, 0, true);

        var stable = new StableStore(database).Of(Family);

        Assert.Equal(("MPOPOSAUVSAUV", BreedingObjective.Success, false), (stable.Draft, stable.Objective, stable.AvoidsObtained));
        Assert.Equal([Family.Colours[30].Id], stable.Obtained);
        Assert.Equal([0], stable.Done);
        Assert.Equal(JsonSerializer.Serialize(plan), JsonSerializer.Serialize(stable.Plan));
        Assert.Equal(JsonSerializer.Serialize(Stable.Empty), JsonSerializer.Serialize(new StableStore(database).Of(MountFamily.Muldo)));
    }

    [Fact]
    public void Names_already_typed_are_kept_when_a_capture_adds_some()
    {
        stables.SetDraft(Family, "MPOPOSAUVSAUV\r\n\r\nFORORSAUVSAUV");

        stables.AddNames(Family, ["FAMAMSAUVSAUV"]);

        Assert.Equal("MPOPOSAUVSAUV\nFORORSAUVSAUV\nFAMAMSAUVSAUV", stables.Of(Family).Draft);
    }

    [Fact]
    public void Changing_another_field_does_not_read_the_plan_again()
    {
        stables.SetPlan(Family, StablePlanner.Plan(new(Family, Names)));
        var before = stables.Of(Family).Plan;
        stables.SetDone(Family, 0, true);
        Assert.Same(before, stables.Of(Family).Plan);
    }

    [Fact]
    public void Reads_a_plan_made_on_the_site()
    {
        stables.SetPlan(Family, StablePlanner.Plan(new(Family, Names)));
        database.Execute("""UPDATE stables SET done = '[]', plan = '{"family":"dragodinde","read":2,"rejected":[],"pairings":[{"pair":["MPOPOSAUVSAUV","FORORSAUVSAUV"],"potion":"F","final":false,"target":"roux","intended":"roux"}],"unmatched":1,"rebalance":[],"rebalanceNote":null,"impures":[]}' WHERE family = 'dragodinde'""");

        var stable = new StableStore(database).Of(Family);
        Assert.Equal((1, Sex.Female), (stable.Plan!.Unmatched, stable.Plan.Pairings.Single().Potion));
        Assert.Empty(stable.Done);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("null")]
    [InlineData("""{"pairings":[{"pair":["A"],"target":null}]}""")]
    [InlineData("""{"family":"muldo","read":0,"rejected":[],"pairings":[],"unmatched":0,"rebalance":[],"rebalanceNote":null,"impures":[]}""")]
    public void An_unreadable_plan_is_no_plan(string text)
    {
        stables.SetDraft(Family, "MPOPOSAUVSAUV");
        database.Execute($"UPDATE stables SET plan = '{text}', obtained = 'x' WHERE family = 'dragodinde'");

        var stable = new StableStore(database).Of(Family);
        Assert.Null(stable.Plan);
        Assert.Empty(stable.Obtained);
        Assert.Equal("MPOPOSAUVSAUV", stable.Draft);
    }

    [Fact]
    public void Clearing_can_be_undone_and_keeps_the_births_obtained()
    {
        stables.SetDraft(Family, "MPOPOSAUVSAUV");
        stables.SetObtained(Family, [Family.Colours[30]], true);
        stables.SetPlan(Family, StablePlanner.Plan(new(Family, Names)));
        stables.SetDone(Family, 0, true);
        var before = stables.Of(Family);

        stables.Clear(Family);
        Assert.Equal(("", null, 0, 1), (stables.Of(Family).Draft, stables.Of(Family).Plan, stables.Of(Family).Done.Count, stables.Of(Family).Obtained.Count));

        stables.PutBack(Family, before);
        Assert.Equal(JsonSerializer.Serialize(before), JsonSerializer.Serialize(stables.Of(Family)));
    }
}
