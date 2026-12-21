import { load } from "./site.mjs";

const GROUPS = ["Mode", "  Mode ", "épées", "Zoo", "Abri", "", "un groupe   avec des espaces et un nom vraiment beaucoup trop long"];

export async function crafts(random, scale) {
  const { integer, pick, chance, many } = random;
  const { calculateCraftList, craftGroups, entriesInGroups } = await load("lib/craft-list.ts");
  const { calculateRecipeCost } = await load("lib/pricing.ts");
  const store = await load("stores/craft-list.ts");
  const shown = (entries) => entries.map(({ id, name, quantity, group, position }) => ({ id, name, quantity, group: group ?? "", position }));

  const lists = many(30 * scale, () => {
    store.useCraftListStore.setState({ entries: [] });
    const steps = many(integer(1, 14), () => {
      const { entries } = store.useCraftListStore.getState();
      const line = integer(0, Math.max(0, entries.length - 1));
      const kind = entries.length ? pick(["add", "add", "quantity", "group", "split", "split", "remove"]) : "add";
      const step = { kind, line, item: integer(1, 6), quantity: integer(1, 40), group: pick(GROUPS) };
      const key = entries[line]?.key;
      if (kind === "add") store.addToCraftList({ id: step.item, name: { fr: `Objet ${step.item}` } }, { group: step.group });
      else if (kind === "quantity") store.setCraftQuantity(key, step.quantity);
      else if (kind === "group") store.setCraftGroup(key, step.group);
      else if (kind === "split") store.splitCraftLine(key);
      else store.removeFromCraftList([key]);
      return { ...step, expected: shown(store.useCraftListStore.getState().entries) };
    });
    const { entries } = store.useCraftListStore.getState();
    const recipes = Object.fromEntries(many(6, (index) => [index + 1, many(integer(1, 5), (slot) => ({ id: 100 + slot * 3 + integer(0, 2), quantity: integer(1, 20) }))]).filter(() => chance(0.9)));
    const prices = Object.fromEntries(many(12, () => [100 + integer(0, 15), integer(1, 90_000)]));
    const selected = [...craftGroups(entries), ""].filter(() => chance(0.4));
    const kept = entriesInGroups(entries, selected);
    const cost = calculateCraftList(kept, (id) => recipes[id]?.map((line) => ({ ...line, item: { id: line.id } })), (id) => prices[id] ?? null);
    return {
      steps,
      recipes,
      prices,
      selected,
      groups: craftGroups(entries),
      kept: shown(kept),
      costs: Object.values(recipes).map((recipe) => calculateRecipeCost(recipe, (id) => prices[id] ?? null)),
      expected: {
        lines: cost.lines.map(({ unitCost, missing, subtotal }) => ({ unitCost, missing, subtotal })),
        shopping: cost.shopping.map(({ id, quantity, unitPrice, subtotal }) => ({ id, quantity, unitPrice, subtotal })),
        total: cost.total,
        missingPrices: cost.missingPrices,
        pendingRecipes: cost.pendingRecipes,
      },
    };
  });
  return { lists };
}
