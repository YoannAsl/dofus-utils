using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using AtelierDofus.Core.Breeding;
using AtelierDofus.Core.Text;

namespace AtelierDofus.Core.Storage;

public sealed record Stable(string Draft, BreedingObjective Objective, bool AvoidsObtained, IReadOnlyList<string> Obtained, StablePlan? Plan, IReadOnlyList<int> Done, string? PlanRequest = null)
{
    public static Stable Empty { get; } = new("", BreedingObjective.Genetons, true, [], null, []);

    public IEnumerable<MountColour> MissingIn(MountFamily family) => family.Colours.Where(colour => colour.Generation >= 2 && !Obtained.Contains(colour.Id));

    public StableRequest RequestFor(MountFamily family) =>
        new(family, MountNames.ReadDraft(Draft, family).Codes, Objective, Objective == BreedingObjective.Success ? MissingIn(family).ToHashSet() : null, AvoidsObtained);

    public bool IsPlanOutdated(MountFamily family)
    {
        if (Plan is not { } plan) return false;
        var request = RequestFor(family);
        if (PlanRequest is { } planned) return planned != request.Fingerprint();
        var present = request.Names.CountBy(name => name).ToDictionary();
        return plan.Pairings.SelectMany(pairing => pairing.Pair).CountBy(name => name).Any(name => present.GetValueOrDefault(name.Key) < name.Value);
    }
}

public sealed class StableStore(AtelierDatabase database) : SharedTables<IReadOnlyDictionary<string, Stable>>(database)
{
    private const string Genetons = "genetons";
    private const string Success = "success";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private readonly Dictionary<string, (string Text, StablePlan? Plan)> plansRead = [];

    public Stable Of(MountFamily family) => Content.GetValueOrDefault(family.Id, Stable.Empty);

    public void SetDraft(MountFamily family, string draft) => WriteField(family, "draft", _ => draft);

    public void AddNames(MountFamily family, IReadOnlyList<string> names) =>
        WriteField(family, "draft", stable => string.Join('\n', stable.Draft.Split('\n').Select(line => line.Trim()).Where(line => line.Length > 0).Concat(names)));

    public void SetObjective(MountFamily family, BreedingObjective objective) => WriteField(family, "mode", _ => objective == BreedingObjective.Success ? Success : Genetons);

    public void SetAvoidsObtained(MountFamily family, bool avoids) => WriteField(family, "avoid_obtained", _ => avoids ? 1 : 0);

    public void SetObtained(MountFamily family, IReadOnlyCollection<MountColour> colours, bool isObtained)
    {
        var ids = colours.Select(colour => colour.Id).ToList();
        WriteField(family, "obtained", stable => JsonSerializer.Serialize(isObtained ? stable.Obtained.Union(ids) : stable.Obtained.Except(ids)));
    }

    public void SetDone(MountFamily family, int pairing, bool isDone) =>
        WriteField(family, "done", stable => JsonSerializer.Serialize(isDone ? stable.Done.Union([pairing]) : stable.Done.Except([pairing])));

    public void SetPlan(MountFamily family, StablePlan plan, StableRequest? request = null) => Write(() =>
    {
        WritePlan(family, plan, []);
        if (request is not null) new SettingsStore(Database).Write(RequestSetting(family.Id), $"{TextHash.Of(TextOf(plan))} {request.Fingerprint()}");
    });

    public void Clear(MountFamily family) => Write(() =>
    {
        Update(family, "draft", "");
        WritePlan(family, null, []);
    });

    public void PutBack(MountFamily family, Stable cleared) => Write(() =>
    {
        Update(family, "draft", cleared.Draft);
        WritePlan(family, cleared.Plan, cleared.Done);
    });

    protected override IReadOnlyDictionary<string, Stable> Read() =>
        Database.Query("SELECT family, draft, mode, avoid_obtained, obtained, plan, done FROM stables ORDER BY family", row => (Family: row.GetString(0), Stable: new Stable(
            row.GetString(1),
            row.GetString(2) == Success ? BreedingObjective.Success : BreedingObjective.Genetons,
            row.GetInt64(3) != 0,
            ListIn<string>(row.GetString(4)),
            row.IsDBNull(5) ? null : PlanIn(row.GetString(0), row.GetString(5)),
            ListIn<int>(row.GetString(6)),
            row.IsDBNull(5) ? null : RequestOf(row.GetString(0), row.GetString(5))))).ToDictionary(row => row.Family, row => row.Stable);

    private StablePlan? PlanIn(string family, string text)
    {
        if (plansRead.TryGetValue(family, out var known) && known.Text == text) return known.Plan;
        var plan = ParsePlan(text) is { Rejected: not null, Rebalance: not null, Impures: not null } read && read.Family == family ? read : null;
        plansRead[family] = (text, plan);
        return plan;
    }

    private string? RequestOf(string family, string planText) =>
        new SettingsStore(Database).Read(RequestSetting(family))?.Split(' ') is [var plan, var request] && plan == TextHash.Of(planText) ? request : null;

    private static string RequestSetting(string family) => $"plan-request-{family}";

    private static string TextOf(StablePlan plan) => JsonSerializer.Serialize(plan, Json);

    private static StablePlan? ParsePlan(string text)
    {
        try
        {
            var isCurrent = JsonNode.Parse(text)?["pairings"] is JsonArray pairings && pairings.All(pairing => pairing is JsonObject fields && fields.ContainsKey("target") && fields["pair"] is JsonArray { Count: 2 });
            return isCurrent ? JsonSerializer.Deserialize<StablePlan>(text, Json) : null;
        }
        catch (Exception error) when (error is JsonException or InvalidOperationException)
        {
            return null;
        }
    }

    private static T[] ListIn<T>(string text)
    {
        try
        {
            return JsonSerializer.Deserialize<T[]>(text) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private void WriteField(MountFamily family, string column, Func<Stable, object?> valueFrom) =>
        Write(() => Update(family, column, valueFrom(Read().GetValueOrDefault(family.Id, Stable.Empty))));

    private void WritePlan(MountFamily family, StablePlan? plan, IReadOnlyList<int> done)
    {
        Update(family, "plan", plan is null ? null : TextOf(plan));
        Update(family, "done", JsonSerializer.Serialize(done));
    }

    private void Update(MountFamily family, string column, object? value)
    {
        Database.Execute("INSERT INTO stables (family) VALUES ($family) ON CONFLICT (family) DO NOTHING", ("$family", family.Id));
        Database.Execute($"UPDATE stables SET {column} = $value WHERE family = $family", ("$value", value), ("$family", family.Id));
    }
}
