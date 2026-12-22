import { describe, expect, it } from "vitest";
import { calculateCraftList, craftGroups, entriesInGroups, NO_GROUP, parseCraftList, splitOne, type CraftListEntry, type RecipeIngredient } from "@/lib/craft-list";

const entry = (id: number, quantity: number, key = `line-${id}`, position = id): CraftListEntry => ({ key, id, name: `Objet ${id}`, quantity, position });
let keys = 0;
const newKey = () => `new-${++keys}`;
const ingredient = (id: number, quantity: number): RecipeIngredient => ({ id, quantity, item: { id } });

const recipes = new Map<number, RecipeIngredient[]>([
  [1, [ingredient(10, 2), ingredient(11, 1)]],
  [2, [ingredient(10, 5)]],
]);

describe("craft list", () => {
  it("multiplies each recipe by its quantity and merges shared ingredients", () => {
    const prices = new Map([
      [10, 100],
      [11, 1000],
    ]);
    const result = calculateCraftList([entry(1, 3), entry(2, 2)], (id) => recipes.get(id), (id) => prices.get(id) ?? null);
    expect(result.lines.map((line) => [line.unitCost, line.subtotal])).toEqual([
      [1200, 3600],
      [500, 1000],
    ]);
    expect(result.shopping.map((line) => [line.id, line.quantity, line.subtotal])).toEqual([
      [10, 16, 1600],
      [11, 3, 3000],
    ]);
    expect(result.total).toBe(4600);
    expect(result).toMatchObject({ missingPrices: 0, pendingRecipes: 0 });
  });

  it("counts missing prices once per ingredient and keeps the known part of the total", () => {
    const result = calculateCraftList([entry(1, 1), entry(2, 1)], (id) => recipes.get(id), (id) => (id === 10 ? 100 : null));
    expect(result.missingPrices).toBe(1);
    expect(result.total).toBe(700);
    expect(result.lines[0]).toMatchObject({ unitCost: 200, missing: 1 });
    expect(result.shopping[1]).toMatchObject({ id: 11, subtotal: null });
  });

  it("leaves an item out of the total until its recipe loads", () => {
    const result = calculateCraftList([entry(1, 1), entry(3, 4)], (id) => recipes.get(id), () => 1);
    expect(result.pendingRecipes).toBe(1);
    expect(result.lines[1]).toMatchObject({ unitCost: null, subtotal: null });
    expect(result.total).toBe(3);
  });

  it("drops malformed stored entries and gives each line its own key", () => {
    keys = 0;
    expect(
      parseCraftList(
        [{ key: "a", id: 1, name: "Gelano", quantity: 2 }, { key: "a", id: 1, quantity: 5 }, { id: 2, quantity: 0 }, { id: "3", quantity: 1 }, null],
        newKey,
      ),
    ).toEqual([
      { key: "a", id: 1, name: "Gelano", img: undefined, iconId: null, level: null, quantity: 2, position: 1 },
      { key: "new-1", id: 1, name: "Objet n°1", img: undefined, iconId: null, level: null, quantity: 5, position: 2 },
    ]);
    expect(parseCraftList("oops", newKey)).toEqual([]);
  });

  it("counts the same item once per line in the shopping list", () => {
    const lines = [{ ...entry(1, 1, "a"), group: "Pano A" }, { ...entry(1, 2, "b"), group: "Pano B" }];
    const result = calculateCraftList(lines, (id) => recipes.get(id), () => 1);
    expect(result.shopping.map((line) => [line.id, line.quantity])).toEqual([
      [10, 6],
      [11, 3],
    ]);
  });

  it("splits one unit onto a new line right after, in the same group", () => {
    const lines = [{ ...entry(1, 2, "a"), group: "Pano A" }, entry(2, 1, "b")];
    expect(splitOne(lines, "a", "c")).toEqual([
      { ...entry(1, 1, "a"), group: "Pano A" },
      { ...entry(1, 1, "c", 1.5), group: "Pano A" },
      entry(2, 1, "b"),
    ]);
    expect(splitOne(lines, "b", "c")).toBe(lines);
  });
});

describe("craft list groups", () => {
  const entries = [
    { ...entry(1, 1), group: "Panoplie Bouftou" },
    entry(2, 1),
    { ...entry(3, 1), group: "Anneaux" },
    { ...entry(4, 1), group: "Anneaux" },
  ];

  it("lists each group once, sorted", () => {
    expect(craftGroups(entries)).toEqual(["Anneaux", "Panoplie Bouftou"]);
  });

  it("filters by one or several groups, by no group, or not at all", () => {
    expect(entriesInGroups(entries, ["Anneaux"]).map((e) => e.id)).toEqual([3, 4]);
    expect(entriesInGroups(entries, [NO_GROUP]).map((e) => e.id)).toEqual([2]);
    expect(entriesInGroups(entries, ["Panoplie Bouftou", NO_GROUP]).map((e) => e.id)).toEqual([1, 2]);
    expect(entriesInGroups(entries, [])).toHaveLength(4);
  });

  it("keeps a stored group trimmed and drops a blank one", () => {
    expect(parseCraftList([{ id: 1, quantity: 1, group: "  Anneaux   PvP " }, { id: 2, quantity: 1, group: "  " }], newKey).map((e) => e.group)).toEqual([
      "Anneaux PvP",
      undefined,
    ]);
  });
});
