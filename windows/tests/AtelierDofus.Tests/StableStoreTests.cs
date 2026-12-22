using System.Text.Json;
using AtelierDofus.Core.Breeding;
using AtelierDofus.Core.Storage;
using Microsoft.Data.Sqlite;

namespace AtelierDofus.Tests;

public sealed class StableStoreTests : IDisposable
{
    private static readonly MountFamily Family = MountFamily.Dragodinde;
    private static readonly string[] Names = ["MPOPOSAUVSAUV", "FORORSAUVSAUV"];

    private readonly TemporaryData data = new();
    private readonly AtelierDatabase database;
    private readonly StableStore stables;
    private int changes;

    public StableStoreTests()
    {
        database = data.Open();
        stables = new(database);
        stables.Changed += () => changes++;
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
    public void A_field_changed_on_the_site_survives_a_change_of_another_field()
    {
        stables.SetDraft(Family, "MPOPOSAUVSAUV");
        Elsewhere("UPDATE stables SET mode = 'success', obtained = '[\"roux\"]', done = '[2]' WHERE family = 'dragodinde'");

        stables.SetDraft(Family, "FORORSAUVSAUV");
        stables.SetDone(Family, 3, true);

        var stable = stables.Of(Family);
        Assert.Equal(("FORORSAUVSAUV", BreedingObjective.Success), (stable.Draft, stable.Objective));
        Assert.Equal(["roux"], stable.Obtained);
        Assert.Equal([2, 3], stable.Done);
    }

    [Fact]
    public void Names_typed_on_the_site_are_kept_when_a_capture_adds_some()
    {
        stables.SetDraft(Family, "MPOPOSAUVSAUV\r\n\r\n");
        Elsewhere("UPDATE stables SET draft = draft || 'FORORSAUVSAUV' WHERE family = 'dragodinde'");

        stables.AddNames(Family, ["FAMAMSAUVSAUV"]);

        Assert.Equal("MPOPOSAUVSAUV\nFORORSAUVSAUV\nFAMAMSAUVSAUV", stables.Of(Family).Draft);
    }

    [Fact]
    public void Picks_up_a_plan_made_on_the_site()
    {
        stables.SetPlan(Family, StablePlanner.Plan(new(Family, Names)));
        var before = stables.Of(Family).Plan;
        stables.SetDone(Family, 0, true);
        Assert.Same(before, stables.Of(Family).Plan);
        changes = 0;

        Elsewhere("""UPDATE stables SET done = '[]', plan = '{"family":"dragodinde","read":2,"rejected":[],"pairings":[{"pair":["MPOPOSAUVSAUV","FORORSAUVSAUV"],"potion":"F","final":false,"target":"roux","intended":"roux"}],"unmatched":1,"rebalance":[],"rebalanceNote":null,"impures":[]}' WHERE family = 'dragodinde'""");
        stables.PickUpExternalChanges();

        var plan = stables.Of(Family).Plan!;
        Assert.Equal((1, 1, Sex.Female), (changes, plan.Unmatched, plan.Pairings.Single().Potion));
        Assert.Empty(stables.Of(Family).Done);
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
        Elsewhere($"UPDATE stables SET plan = '{text}', obtained = 'x' WHERE family = 'dragodinde'");
        stables.PickUpExternalChanges();

        Assert.Null(stables.Of(Family).Plan);
        Assert.Empty(stables.Of(Family).Obtained);
        Assert.Equal("MPOPOSAUVSAUV", stables.Of(Family).Draft);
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

    private void Elsewhere(string sql)
    {
        using var connection = new SqliteConnection($"Data Source={data.Directory.DatabaseFile};Pooling=False");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }
}
