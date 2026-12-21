import type { PriceMap } from "@/lib/prices";
import type { TradeEntry } from "@/lib/trades";
import type { BrisageEntry } from "@/stores/brisage";

export interface SharedData {
  prices: PriceMap;
  coefficients: Record<string, number>;
  shatters: BrisageEntry[];
  trades: TradeEntry[];
}

export type SharedChange =
  | { kind: "backup" }
  | { kind: "price"; id: string; price: number | null; at: string; onlyIfMissing?: true }
  | { kind: "clear-prices"; at: string }
  | { kind: "coefficient"; id: string; coefficient: number }
  | { kind: "shatter"; entry: BrisageEntry }
  | { kind: "shatter-prices"; id: string; prices: Record<string, number> }
  | { kind: "shatter-deleted"; id: string }
  | { kind: "trade"; entry: TradeEntry }
  | { kind: "trade-deleted"; id: string };

export type EntryCounts = Record<keyof SharedData, number>;

export function changeTarget(change: SharedChange) {
  switch (change.kind) {
    case "price":
      return change.onlyIfMissing ? null : `price:${change.id}`;
    case "coefficient":
      return `coefficient:${change.id}`;
    case "shatter":
      return `shatter:${change.entry.id}`;
    case "shatter-deleted":
      return `shatter:${change.id}`;
    case "trade":
      return `trade:${change.entry.id}`;
    case "trade-deleted":
      return `trade:${change.id}`;
    default:
      return null;
  }
}

function withEntry<T extends { id: string }>(entries: T[], entry: T) {
  return [entry, ...entries.filter((candidate) => candidate.id !== entry.id)];
}

function applyChange(data: SharedData, change: SharedChange): SharedData {
  switch (change.kind) {
    case "backup":
      return data;
    case "price": {
      if (change.onlyIfMissing && data.prices[change.id] !== undefined) return data;
      const { [change.id]: _, ...prices } = data.prices;
      return { ...data, prices: change.price === null ? prices : { ...prices, [change.id]: change.price } };
    }
    case "clear-prices":
      return { ...data, prices: {} };
    case "coefficient":
      return { ...data, coefficients: { ...data.coefficients, [change.id]: change.coefficient } };
    case "shatter":
      return { ...data, shatters: withEntry(data.shatters, change.entry) };
    case "shatter-prices":
      return {
        ...data,
        shatters: data.shatters.map((entry) =>
          entry.id === change.id ? { ...entry, runes: entry.runes.map((rune) => ({ ...rune, price: rune.price ?? change.prices[rune.id] ?? null })) } : entry,
        ),
      };
    case "shatter-deleted":
      return { ...data, shatters: data.shatters.filter((entry) => entry.id !== change.id) };
    case "trade":
      return { ...data, trades: withEntry(data.trades, change.entry) };
    case "trade-deleted":
      return { ...data, trades: data.trades.filter((entry) => entry.id !== change.id) };
  }
}

export function applyChanges(data: SharedData, changes: SharedChange[]) {
  return changes.reduce(applyChange, data);
}

export function countEntries(data: SharedData): EntryCounts {
  return {
    prices: Object.keys(data.prices).length,
    coefficients: Object.keys(data.coefficients).length,
    shatters: data.shatters.length,
    trades: data.trades.length,
  };
}

function plural(count: number, one: string, many: string) {
  return count ? [`${count.toLocaleString("fr-FR")} ${count > 1 ? many : one}`] : [];
}

export function describeCounts({ prices, coefficients, shatters, trades }: EntryCounts) {
  return [
    ...plural(prices, "prix", "prix"),
    ...plural(shatters, "brisage", "brisages"),
    ...plural(trades, "opération de suivi", "opérations de suivi"),
    ...plural(coefficients, "coefficient", "coefficients"),
  ].join(", ");
}
