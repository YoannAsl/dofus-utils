import { create } from "zustand";
import { normalizeGroup, parseCraftList, splitOne, type CraftListEntry } from "@/lib/craft-list";
import { itemName, type DofusItem } from "@/lib/dofusdb";
import { readStorage, writeStorage } from "@/lib/storage";

const CRAFT_LIST_STORAGE_KEY = "dofus-craft-list-v1";
const newKey = () => crypto.randomUUID();

export const useCraftListStore = create<{ entries: CraftListEntry[] }>(() => ({
  entries: parseCraftList(readStorage(CRAFT_LIST_STORAGE_KEY), newKey),
}));

function save(entries: CraftListEntry[]) {
  writeStorage(CRAFT_LIST_STORAGE_KEY, entries);
  useCraftListStore.setState({ entries });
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
  const entry = { key: newKey(), id: item.id, name: itemName(item), img: item.img, iconId: item.iconId ?? null, level: item.level ?? null, quantity };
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
