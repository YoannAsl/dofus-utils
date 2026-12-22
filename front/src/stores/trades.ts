import { create } from "zustand";
import { readStorage } from "@/lib/storage";
import { parseTradeEntries, type TradeEntry } from "@/lib/trades";
import { entryChanges, persist, sharedSnapshot } from "@/stores/shared-outbox";

const TRADE_STORAGE_KEY = "dofus-trade-log-v1";

export function loadStoredTrades() {
  return parseTradeEntries(readStorage(TRADE_STORAGE_KEY));
}

function byDate(entries: TradeEntry[]) {
  return [...entries].sort((a, b) => b.date.localeCompare(a.date));
}

function initialEntries() {
  const shared = sharedSnapshot();
  return shared ? byDate(parseTradeEntries(shared.trades)) : loadStoredTrades();
}

export const useTradeStore = create<{ entries: TradeEntry[] }>(() => ({ entries: initialEntries() }));

export function replaceTrades(trades: TradeEntry[]) {
  const entries = byDate(parseTradeEntries(trades));
  if (JSON.stringify(entries) !== JSON.stringify(useTradeStore.getState().entries)) useTradeStore.setState({ entries });
}

function save(entries: TradeEntry[]) {
  const before = useTradeStore.getState().entries;
  const sorted = byDate(entries);
  useTradeStore.setState({ entries: sorted });
  persist(TRADE_STORAGE_KEY, sorted, entryChanges(before, entries, (entry) => ({ kind: "trade", entry }), (id) => ({ kind: "trade-deleted", id })));
}

export function saveTrade(entry: TradeEntry) {
  const { entries } = useTradeStore.getState();
  save([entry, ...entries.filter((candidate) => candidate.id !== entry.id)]);
}

export function deleteTrade(id: string) {
  save(useTradeStore.getState().entries.filter((entry) => entry.id !== id));
}

export function mergeTradeEntries(incoming: unknown) {
  const byId = new Map(useTradeStore.getState().entries.map((entry) => [entry.id, entry]));
  for (const entry of parseTradeEntries(incoming)) byId.set(entry.id, entry);
  save([...byId.values()]);
}
