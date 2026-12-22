import { create } from "zustand";
import { normalizeGroup, parseCraftList, splitOne, type CraftListEntry } from "@/lib/craft-list";
import { itemName, type DofusItem } from "@/lib/dofusdb";
import type { SharedChange } from "@/lib/shared-data";
import { CRAFT_LIST_STORAGE_KEY, loadCraftList, newCraftKey as newKey, onSharedWork, persistWork } from "@/stores/shared-work";

export const useCraftListStore = create<{ entries: CraftListEntry[] }>(() => ({
  entries: loadCraftList(),
}));

onSharedWork(({ crafts }) => {
  const entries = parseCraftList(crafts, newKey);
  if (JSON.stringify(entries) !== JSON.stringify(useCraftListStore.getState().entries)) useCraftListStore.setState({ entries });
});

function save(entries: CraftListEntry[]) {
  const before = useCraftListStore.getState().entries;
  const known = new Set(before);
  const keys = new Set(entries.map((entry) => entry.key));
  useCraftListStore.setState({ entries });
  persistWork(CRAFT_LIST_STORAGE_KEY, entries, [
    ...before.filter((entry) => !keys.has(entry.key)).map((entry): SharedChange => ({ kind: "craft-deleted", id: entry.key })),
    ...entries.filter((entry) => !known.has(entry)).map((entry): SharedChange => ({ kind: "craft", entry })),
  ]);
}

function update(key: string, change: (entry: CraftListEntry) => CraftListEntry) {
  save(useCraftListStore.getState().entries.map((entry) => (entry.key === key ? change(entry) : entry)));
}

function withGroup(entry: CraftListEntry, group: string): CraftListEntry {
  const { group: _previous, ...rest } = entry;
  return group ? { ...rest, group } : rest;
}

export function addToCraftList(item: DofusItem, { quantity = 1, group }: { quantity?: number; group?: string } = {}) {
  const { entries } = useCraftListStore.getState();
  const name = normalizeGroup(group);
  const existing = entries.find((entry) => entry.id === item.id && (entry.group ?? "") === name);
  if (existing) {
    update(existing.key, (entry) => ({ ...entry, quantity: entry.quantity + quantity }));
    return;
  }
  const entry = { key: newKey(), id: item.id, name: itemName(item), img: item.img, iconId: item.iconId ?? null, level: item.level ?? null, quantity, position: (entries.at(-1)?.position ?? 0) + 1 };
  save([...entries, withGroup(entry, name)]);
}

export function setCraftQuantity(key: string, quantity: number) {
  update(key, (entry) => ({ ...entry, quantity }));
}

export function setCraftGroup(key: string, group: string) {
  update(key, (entry) => withGroup(entry, normalizeGroup(group)));
}

export function splitCraftLine(key: string) {
  save(splitOne(useCraftListStore.getState().entries, key, newKey()));
}

export function removeFromCraftList(keys: string[]) {
  const removed = new Set(keys);
  save(useCraftListStore.getState().entries.filter((entry) => !removed.has(entry.key)));
}
