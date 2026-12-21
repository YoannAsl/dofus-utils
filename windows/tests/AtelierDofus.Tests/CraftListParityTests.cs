using System.Text.Json.Nodes;
using AtelierDofus.App.ViewModels;
using AtelierDofus.Core.Items;
using AtelierDofus.Core.Prices;
using AtelierDofus.Core.Storage;

namespace AtelierDofus.Tests;

public sealed class CraftListParityTests
{
    private sealed record Step(string Kind, int Line, int Item, long Quantity, string Group);

    private sealed record Shown(long Id, string Name, long Quantity, string Group, double Position)
    {
        public static Shown Of(CraftEntry entry) => new(entry.ItemId, entry.Name, entry.Quantity, entry.Group, entry.Position);
    }

    private sealed record Ingredient(int Id, int Quantity);

    private sealed record ShownCost(long?[] Subtotals, long Total, int Missing);

    [Fact]
    public void Edits_and_costs_match_the_site()
    {
        using var data = new TemporaryData();
        using var database = data.Open();
        var store = new CraftListStore(database);
        foreach (var entry in SiteParity.Cases("crafts", "lists"))
        {
            store.Remove([.. store.Entries.Select(line => line.Key)]);
            foreach (var step in entry["steps"]!.AsArray())
            {
                Apply(store, step!.Read<Step>());
                SiteParity.AssertSame(step!.Read<List<Shown>>("expected"), store.Entries.Select(Shown.Of), step!);
            }

            var recipes = entry.Read<Dictionary<long, List<Ingredient>>>("recipes").ToDictionary(recipe => recipe.Key, recipe => recipe.Value.Select(line => new RecipeIngredient(new(line.Id, ""), line.Quantity)).ToList());
            var prices = entry.Read<Dictionary<int, long>>("prices");
            long? PriceOf(int id) => prices.TryGetValue(id, out var price) ? price : null;
            var kept = CraftListViewModel.InGroups(store.Entries, entry.Read<List<string>>("selected"));
            SiteParity.AssertSame(entry.Read<List<string>>("groups"), CraftEntry.GroupsOf(store.Entries), entry);
            SiteParity.AssertSame(entry.Read<List<Shown>>("kept"), kept.Select(Shown.Of), entry);
            SiteParity.AssertSame(entry.Read<List<ShownCost>>("costs"), recipes.Values.Select(recipe => CraftCost.Of(recipe, PriceOf)).Select(cost => new ShownCost([.. cost.Subtotals], cost.Total, cost.Missing)), entry);

            var cost = CraftListCost.Of(kept, id => recipes.GetValueOrDefault(id), PriceOf);
            var app = new JsonObject
            {
                ["lines"] = new JsonArray([.. cost.Lines.Select(line => new JsonObject { ["unitCost"] = line.UnitCost, ["missing"] = line.Missing, ["subtotal"] = line.Subtotal })]),
                ["shopping"] = new JsonArray([.. cost.Shopping.Select(line => new JsonObject { ["id"] = line.Item.Id, ["quantity"] = line.Quantity, ["unitPrice"] = line.UnitPrice, ["subtotal"] = line.Subtotal })]),
                ["total"] = cost.Total,
                ["missingPrices"] = cost.MissingPrices,
                ["pendingRecipes"] = cost.PendingRecipes,
            };
            SiteParity.AssertSame(entry["expected"], JsonNode.Parse(app.ToJsonString()), entry);
        }
    }

    private static void Apply(CraftListStore store, Step step)
    {
        var key = step.Kind == "add" ? "" : store.Entries[step.Line].Key;
        switch (step.Kind)
        {
            case "add": store.Add(new(step.Item, $"Objet {step.Item}"), step.Group); break;
            case "quantity": store.SetQuantity(key, step.Quantity); break;
            case "group": store.SetGroup(key, step.Group); break;
            case "split": store.SplitOne(key); break;
            default: store.Remove([key]); break;
        }
    }
}
