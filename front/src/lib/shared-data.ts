import type { CraftListEntry } from "@/lib/craft-list";
import type { FmSession } from "@/lib/fm-sessions";
import type { FamilyStable } from "@/lib/mounts/stored-stable";
import type { MountFamilyId } from "@/lib/mounts/types";
import type { PriceMap } from "@/lib/prices";
import type { TradeEntry } from "@/lib/trades";
import type { BrisageEntry } from "@/stores/brisage";

export interface SharedWork {
  crafts: CraftListEntry[];
  sessions: FmSession[];
  stables: Partial<Record<MountFamilyId, FamilyStable>>;
}

export interface SharedData {
  prices: PriceMap;
  coefficients: Record<string, number>;
  shatters: BrisageEntry[];
  trades: TradeEntry[];
  work?: SharedWork;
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
  | { kind: "trade-deleted"; id: string }
  | { kind: "craft"; entry: CraftListEntry }
  | { kind: "craft-deleted"; id: string }
  | { kind: "session"; entry: FmSession }
  | { kind: "session-deleted"; id: string }
  | { kind: "stable"; family: MountFamilyId; field: keyof FamilyStable; value: unknown };

export type EntryCounts = Record<Exclude<keyof SharedData, "work">, number>;
export type WorkCounts = Record<keyof SharedWork, number>;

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
    case "craft":
      return `craft:${change.entry.key}`;
    case "craft-deleted":
      return `craft:${change.id}`;
    case "session":
      return `session:${change.entry.id}`;
    case "session-deleted":
      return `session:${change.id}`;
    case "stable":
      return `stable:${change.family}:${change.field}`;
    default:
      return null;
  }
}

function withEntry<T extends { id: string }>(entries: T[], entry: T) {
  return [entry, ...entries.filter((candidate) => candidate.id !== entry.id)];
}

const EMPTY_STABLE: FamilyStable = { draft: "", plan: null, done: [], mode: "genetons", avoidObtained: true, obtained: [] };

function applyToWork(work: SharedWork, change: SharedChange): SharedWork {
  switch (change.kind) {
    case "craft": {
      const others = work.crafts.filter((entry) => entry.key !== change.entry.key);
      return { ...work, crafts: [...others, change.entry].sort((a, b) => a.position - b.position) };
    }
    case "craft-deleted":
      return { ...work, crafts: work.crafts.filter((entry) => entry.key !== change.id) };
    case "session":
      return {
        ...work,
        sessions: work.sessions.some((entry) => entry.id === change.entry.id)
          ? work.sessions.map((entry) => (entry.id === change.entry.id ? change.entry : entry))
          : [change.entry, ...work.sessions],
      };
    case "session-deleted":
      return { ...work, sessions: work.sessions.filter((entry) => entry.id !== change.id) };
    case "stable":
      return { ...work, stables: { ...work.stables, [change.family]: { ...EMPTY_STABLE, ...work.stables[change.family], [change.field]: change.value } } };
    default:
      return work;
  }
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
    default:
      return data.work ? { ...data, work: applyToWork(data.work, change) } : data;
  }
}

export function applyChanges(data: SharedData, changes: SharedChange[]) {
  return changes.reduce(applyChange, data);
}

export function countWork({ crafts, sessions, stables }: SharedWork): WorkCounts {
  return { crafts: crafts.length, sessions: sessions.length, stables: Object.keys(stables).length };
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

export function describeCounts({ prices = 0, coefficients = 0, shatters = 0, trades = 0, crafts = 0, sessions = 0, stables = 0 }: Partial<EntryCounts & WorkCounts>) {
  return [
    ...plural(prices, "prix", "prix"),
    ...plural(shatters, "brisage", "brisages"),
    ...plural(trades, "opération de suivi", "opérations de suivi"),
    ...plural(coefficients, "coefficient", "coefficients"),
    ...plural(crafts, "ligne de la liste de craft", "lignes de la liste de craft"),
    ...plural(sessions, "session de forgemagie", "sessions de forgemagie"),
    ...plural(stables, "étable", "étables"),
  ].join(", ");
}
