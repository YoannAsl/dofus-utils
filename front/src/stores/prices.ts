import { create } from "zustand";
import { parsePriceMap, type PriceMap } from "@/lib/prices";
import { runeById } from "@/lib/runes";
import type { SharedChange } from "@/lib/shared-data";
import { readStorage } from "@/lib/storage";
import { persist, sharedSnapshot } from "@/stores/shared-outbox";

const PRICE_STORAGE_KEYS = {
  prices: "dofus-rune-prices-v1",
  itemPrices: "dofus-fm-item-prices-v1",
} as const;

export type PriceGroup = keyof typeof PRICE_STORAGE_KEYS;
const GROUPS = Object.keys(PRICE_STORAGE_KEYS) as PriceGroup[];

export function groupForItem(id: string | number): PriceGroup {
  if (runeById.has(String(id))) return "prices";
  return "itemPrices";
}

type PriceValues = Record<PriceGroup, PriceMap>;

interface PriceState {
  values: PriceValues;
  savedAt: Partial<Record<PriceGroup, Date>>;
}

function load(group: PriceGroup) {
  const saved = readStorage(PRICE_STORAGE_KEYS[group]);
  return saved && typeof saved === "object" && !Array.isArray(saved) ? parsePriceMap(saved) : {};
}

function byGroup(prices: PriceMap): PriceValues {
  const values: PriceValues = { prices: {}, itemPrices: {} };
  for (const [id, price] of Object.entries(prices)) values[groupForItem(id)][id] = price;
  return values;
}

export function loadStoredPrices(): PriceMap {
  return Object.fromEntries(GROUPS.flatMap((group) => Object.entries(load(group)).filter(([id]) => groupForItem(id) === group)));
}

function initialValues() {
  const shared = sharedSnapshot();
  return shared ? byGroup(parsePriceMap(shared.prices)) : (Object.fromEntries(GROUPS.map((group) => [group, load(group)])) as PriceValues);
}

export const usePriceStore = create<PriceState>(() => ({ values: initialValues(), savedAt: {} }));

export function replacePrices(prices: PriceMap) {
  const values = byGroup(parsePriceMap(prices));
  const current = usePriceStore.getState().values;
  if (GROUPS.some((group) => !samePrices(values[group], current[group]))) usePriceStore.setState({ values });
}

function samePrices(left: PriceMap, right: PriceMap) {
  const ids = Object.keys(left);
  return ids.length === Object.keys(right).length && ids.every((id) => left[id] === right[id]);
}

function replace(changes: Partial<PriceValues>, shared: SharedChange[]) {
  const now = new Date();
  usePriceStore.setState((state) => {
    const values = { ...state.values };
    const savedAt = { ...state.savedAt };
    for (const [group, next] of Object.entries(changes) as [PriceGroup, PriceMap][]) {
      values[group] = next;
      savedAt[group] = now;
    }
    return { values, savedAt };
  });
  const groups = Object.entries(changes) as [PriceGroup, PriceMap][];
  for (const [index, [group, next]] of groups.entries()) persist(PRICE_STORAGE_KEYS[group], next, index === 0 ? shared : []);
}

export function readPrice(values: PriceValues, id: string | number) {
  const price = Number(values[groupForItem(id)][String(id)]);
  return Number.isFinite(price) && price > 0 ? price : null;
}

export function usePrice(id: string | number | null | undefined) {
  return usePriceStore((state) => (id == null ? null : readPrice(state.values, id)));
}

export function usePriceReader() {
  const values = usePriceStore((state) => state.values);
  return (id: string | number) => readPrice(values, id);
}

export function getPrice(id: string | number) {
  return readPrice(usePriceStore.getState().values, id);
}

export function setPrice(id: string | number, price: number | null) {
  const group = groupForItem(id);
  const next = { ...usePriceStore.getState().values[group] };
  if (price === null) delete next[String(id)];
  else next[String(id)] = price;
  replace({ [group]: next }, [{ kind: "price", id: String(id), price, at: new Date().toISOString() }]);
}

export function setMissingPrice(id: string | number, price: number) {
  if (getPrice(id) !== null) return;
  const group = groupForItem(id);
  replace({ [group]: { ...usePriceStore.getState().values[group], [String(id)]: price } }, [
    { kind: "price", id: String(id), price, at: new Date().toISOString(), onlyIfMissing: true },
  ]);
}

export function mergePrices(payload: Record<string, unknown>) {
  const { values } = usePriceStore.getState();
  const incoming: PriceValues = {
    prices: parsePriceMap(payload.prices || payload),
    itemPrices: parsePriceMap(payload.itemPrices),
  };
  const at = new Date().toISOString();
  const prices = GROUPS.flatMap((group) => Object.entries(incoming[group]).filter(([id]) => groupForItem(id) === group));
  replace(Object.fromEntries(GROUPS.map((group) => [group, { ...values[group], ...incoming[group] }])), [
    { kind: "backup" },
    ...prices.map(([id, price]): SharedChange => ({ kind: "price", id, price, at })),
  ]);
}

export function clearPrices() {
  replace(Object.fromEntries(GROUPS.map((group) => [group, {}])), [{ kind: "clear-prices", at: new Date().toISOString() }]);
}

export function priceSnapshot() {
  const { values } = usePriceStore.getState();
  return Object.fromEntries(GROUPS.map((group) => [group, { ...values[group] }])) as PriceValues;
}
