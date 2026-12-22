import type { DofusItem } from "@/lib/dofusdb";

export interface CraftListEntry {
  key: string;
  id: number;
  name: string;
  img?: string;
  iconId?: number | null;
  level?: number | null;
  quantity: number;
  group?: string;
  position: number;
}

export const NO_GROUP = "";
const GROUP_MAX_LENGTH = 40;

export function normalizeGroup(value: unknown) {
  return typeof value === "string" ? value.trim().replace(/\s+/g, " ").slice(0, GROUP_MAX_LENGTH) : NO_GROUP;
}

export function craftGroups(entries: CraftListEntry[]) {
  return [...new Set(entries.map((entry) => entry.group ?? NO_GROUP).filter(Boolean))].sort((a, b) => a.localeCompare(b, "fr"));
}

export function entriesInGroups(entries: CraftListEntry[], groups: readonly string[]) {
  if (!groups.length) return entries;
  return entries.filter((entry) => groups.includes(entry.group ?? NO_GROUP));
}

export function splitOne(entries: CraftListEntry[], key: string, newKey: string) {
  const index = entries.findIndex((entry) => entry.key === key);
  const entry = entries[index];
  if (!entry || entry.quantity < 2) return entries;
  const next = entries[index + 1]?.position ?? entry.position + 2;
  const split = { ...entry, key: newKey, quantity: 1, position: (entry.position + next) / 2 };
  return [...entries.slice(0, index), { ...entry, quantity: entry.quantity - 1 }, split, ...entries.slice(index + 1)];
}

export interface RecipeIngredient {
  id: number;
  quantity: number;
  item: DofusItem;
}

export interface ShoppingLine {
  id: number;
  item: DofusItem;
  quantity: number;
  unitPrice: number | null;
  subtotal: number | null;
}

export interface CraftLine {
  entry: CraftListEntry;
  unitCost: number | null;
  missing: number;
  subtotal: number | null;
}

export interface CraftListCost {
  lines: CraftLine[];
  shopping: ShoppingLine[];
  total: number;
  missingPrices: number;
  pendingRecipes: number;
}

export function parseCraftList(value: unknown, newKey: () => string): CraftListEntry[] {
  if (!Array.isArray(value)) return [];
  const seen = new Set<string>();
  const entries: CraftListEntry[] = [];
  for (const raw of value) {
    if (!raw || typeof raw !== "object") continue;
    const { key, id, name, img, iconId, level, quantity, group, position } = raw as Record<string, unknown>;
    if (!Number.isInteger(id) || (id as number) <= 0) continue;
    if (!Number.isInteger(quantity) || (quantity as number) <= 0) continue;
    const lineKey = typeof key === "string" && key && !seen.has(key) ? key : newKey();
    seen.add(lineKey);
    entries.push({
      key: lineKey,
      id: id as number,
      name: typeof name === "string" && name ? name : `Objet n°${id}`,
      img: typeof img === "string" ? img : undefined,
      iconId: typeof iconId === "number" ? iconId : null,
      level: typeof level === "number" ? level : null,
      quantity: quantity as number,
      position: typeof position === "number" && position >= 0 ? position : (entries.at(-1)?.position ?? 0) + 1,
      ...(normalizeGroup(group) ? { group: normalizeGroup(group) } : {}),
    });
  }
  return entries;
}

export function calculateCraftList(
  entries: CraftListEntry[],
  recipeFor: (id: number) => RecipeIngredient[] | undefined,
  readPrice: (id: number) => number | null,
): CraftListCost {
  const needed = new Map<number, { item: DofusItem; quantity: number }>();
  let pendingRecipes = 0;
  const lines = entries.map((entry) => {
    const recipe = recipeFor(entry.id);
    if (!recipe) {
      pendingRecipes++;
      return { entry, unitCost: null, missing: 0, subtotal: null };
    }
    let unitCost = 0;
    let missing = 0;
    for (const ingredient of recipe) {
      const current = needed.get(ingredient.id);
      needed.set(ingredient.id, { item: current?.item ?? ingredient.item, quantity: (current?.quantity ?? 0) + ingredient.quantity * entry.quantity });
      const price = readPrice(ingredient.id);
      if (price === null) missing++;
      else unitCost += price * ingredient.quantity;
    }
    return { entry, unitCost, missing, subtotal: unitCost * entry.quantity };
  });

  let total = 0;
  let missingPrices = 0;
  const shopping = [...needed].map(([id, { item, quantity }]) => {
    const unitPrice = readPrice(id);
    if (unitPrice === null) missingPrices++;
    const subtotal = unitPrice === null ? null : unitPrice * quantity;
    total += subtotal ?? 0;
    return { id, item, quantity, unitPrice, subtotal };
  });

  return { lines, shopping, total, missingPrices, pendingRecipes };
}
