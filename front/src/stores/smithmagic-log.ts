import { create } from "zustand";
import { itemName, searchEquipment, type DofusItem } from "@/lib/dofusdb";
import { runeById } from "@/lib/runes";
import type { FmReading } from "@/lib/smithmagic";
import { addRuneUses, followReading, isExactItemName, sameItemName, type RuneUse, type StockTracks } from "@/lib/smithmagic-log";
import { readStorage, writeStorage } from "@/lib/storage";
import type { TradeEntry } from "@/lib/trades";
import { getPrice } from "@/stores/prices";
import { watchForge, type ForgeStatus } from "@/stores/smithmagic";
import { saveTrade, useTradeStore } from "@/stores/trades";

const SESSION_STORAGE_KEY = "dofus-fm-sessions-v1";

export interface FmSessionItem {
  id: number;
  name: string;
  iconId: number | null;
  level: number | null;
}

export interface FmSession {
  id: string;
  startedAt: string;
  readName: string;
  item: FmSessionItem | null;
  runes: RuneUse[];
  frozenPrices: Record<string, number>;
}

interface SmithmagicLogState {
  recording: boolean;
  status: ForgeStatus;
  itemInForge: string;
  stocksRead: boolean;
  sessions: FmSession[];
}

function parseSessions(values: unknown): FmSession[] {
  if (!Array.isArray(values)) return [];
  return values.flatMap((value) => {
    if (typeof value?.id !== "string" || typeof value?.readName !== "string" || Number.isNaN(Date.parse(value?.startedAt)) || !Array.isArray(value?.runes)) return [];
    const item = Number.isInteger(value.item?.id) && typeof value.item?.name === "string" ? value.item : null;
    return [
      {
        id: value.id,
        startedAt: value.startedAt,
        readName: value.readName,
        item: item && {
          id: item.id,
          name: item.name,
          iconId: Number.isInteger(item.iconId) ? item.iconId : null,
          level: Number.isInteger(item.level) ? item.level : null,
        },
        runes: value.runes.filter((use: Partial<RuneUse> | null) => runeById.has(String(use?.runeId)) && Number.isInteger(use?.count) && use!.count! >= 0),
        frozenPrices: value.frozenPrices && typeof value.frozenPrices === "object" ? value.frozenPrices : {},
      },
    ];
  });
}

export const useSmithmagicLogStore = create<SmithmagicLogState>(() => ({
  recording: false,
  status: "connecting",
  itemInForge: "",
  stocksRead: false,
  sessions: parseSessions(readStorage(SESSION_STORAGE_KEY)),
}));

const set = useSmithmagicLogStore.setState;
let stopWatching: (() => void) | null = null;
let tracks: StockTracks = new Map();
let sessionsOfThisRun = new Set<string>();

function saveSessions(sessions: FmSession[]) {
  writeStorage(SESSION_STORAGE_KEY, sessions);
  set({ sessions });
}

function updateSession(id: string, change: (session: FmSession) => FmSession) {
  saveSessions(useSmithmagicLogStore.getState().sessions.map((session) => (session.id === id ? change(session) : session)));
}

function knownCraft(name: string): FmSessionItem | null {
  const entry = useTradeStore.getState().entries.find((candidate) => sameItemName(candidate.itemName, name));
  return entry ? { id: entry.itemId, name: entry.itemName, iconId: entry.iconId, level: entry.level } : null;
}

export function toSessionItem(item: DofusItem): FmSessionItem {
  return { id: Number(item.id), name: itemName(item), iconId: item.iconId ?? null, level: item.level ?? null };
}

async function findItem(session: FmSession) {
  try {
    const found = (await searchEquipment(session.readName)).find((item) => isExactItemName(itemName(item), session.readName));
    if (found) updateSession(session.id, (current) => ({ ...current, item: current.item ?? toSessionItem(found) }));
  } catch {
    return;
  }
}

function recordUses(name: string, uses: RuneUse[]) {
  const { sessions } = useSmithmagicLogStore.getState();
  const current = sessions.find((session) => sessionsOfThisRun.has(session.id) && sameItemName(session.readName, name));
  if (current) {
    updateSession(current.id, (session) => ({ ...session, runes: addRuneUses(session.runes, uses) }));
    return;
  }
  const runes = addRuneUses([], uses).filter((use) => use.count > 0);
  if (!runes.length) return;
  const session: FmSession = { id: crypto.randomUUID(), startedAt: new Date().toISOString(), readName: name, item: knownCraft(name), runes, frozenPrices: {} };
  sessionsOfThisRun.add(session.id);
  saveSessions([session, ...sessions]);
  if (!session.item) void findItem(session);
}

export function handleForgeReading(reading: FmReading) {
  const name = reading.item || useSmithmagicLogStore.getState().itemInForge;
  set({ itemInForge: name, stocksRead: reading.rows.some((row) => row.stock?.some((stock) => stock !== null)) });
  if (!name) return;
  const followed = followReading(tracks, reading);
  tracks = followed.tracks;
  if (followed.uses.length) recordUses(name, followed.uses);
}

export function startFmRecording() {
  stopFmRecording();
  tracks = new Map();
  sessionsOfThisRun = new Set();
  set({ recording: true, status: "connecting", itemInForge: "", stocksRead: false });
  stopWatching = watchForge(({ status, reading }) => {
    set({ status });
    const staleBaseline = status !== "watching" && tracks.size === 0;
    if (reading && !staleBaseline) handleForgeReading(reading);
  });
}

export function stopFmRecording() {
  stopWatching?.();
  stopWatching = null;
  set({ recording: false });
}

export function setSessionItem(id: string, item: FmSessionItem | null) {
  updateSession(id, (session) => ({ ...session, item }));
}

export function setRuneCount(id: string, runeId: number, count: number) {
  updateSession(id, (session) => ({
    ...session,
    runes: session.runes.some((use) => use.runeId === runeId)
      ? session.runes.map((use) => (use.runeId === runeId ? { runeId, count } : use))
      : [...session.runes, { runeId, count }],
  }));
}

export function deleteSession(id: string) {
  const { sessions } = useSmithmagicLogStore.getState();
  saveSessions(sessions.filter((session) => session.id !== id));
}

export function restoreSession(session: FmSession) {
  deleteSession(session.id);
  saveSessions([session, ...useSmithmagicLogStore.getState().sessions]);
}

export function saveSessionAsTrade(session: FmSession) {
  if (!session.item) return;
  const runes = session.runes
    .filter((use) => use.count > 0)
    .map((use) => ({ ...use, unitPrice: session.frozenPrices[use.runeId] ?? getPrice(use.runeId) }));
  if (!runes.length || runes.some((use) => use.unitPrice === null)) return;
  const priced = runes as { runeId: number; count: number; unitPrice: number }[];
  saveTrade({
    id: session.id,
    date: session.startedAt,
    kind: "smithmagic",
    itemId: session.item.id,
    itemName: session.item.name,
    iconId: session.item.iconId,
    level: session.item.level,
    quantity: 1,
    amount: priced.reduce((sum, use) => sum + use.count * use.unitPrice, 0),
    fees: 0,
    runes: priced,
  });
  deleteSession(session.id);
}

export function reopenSmithmagic(entry: TradeEntry) {
  restoreSession({
    id: entry.id,
    startedAt: entry.date,
    readName: entry.itemName,
    item: { id: entry.itemId, name: entry.itemName, iconId: entry.iconId, level: entry.level },
    runes: (entry.runes ?? []).map(({ runeId, count }) => ({ runeId, count })),
    frozenPrices: Object.fromEntries((entry.runes ?? []).map((use) => [use.runeId, use.unitPrice])),
  });
}
