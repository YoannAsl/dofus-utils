import { create } from "zustand";
import { itemName, searchEquipment, searchEquipmentByRanges, type DofusItem } from "@/lib/dofusdb";
import { smithmagicRuneById } from "@/lib/runes";
import type { FmReading } from "@/lib/smithmagic";
import {
  addRuneUses,
  bestItemForRanges,
  followReading,
  identifyingRanges,
  isExactItemName,
  isSameForgeItem,
  leaveForge,
  mergeForgeItem,
  readForgeItem,
  sameItemName,
  type ForgeItem,
  type RuneUse,
  type StockTracks,
} from "@/lib/smithmagic-log";
import { readStorage, writeStorage } from "@/lib/storage";
import type { TradeEntry } from "@/lib/trades";
import { getPrice } from "@/stores/prices";
import { watchForge, type ForgeStatus } from "@/stores/smithmagic";
import { saveTrade, useTradeStore } from "@/stores/trades";

const SESSION_STORAGE_KEY = "dofus-fm-sessions-v1";
const LAST_READING_MS = 2000;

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

interface RecordingTarget {
  item: FmSessionItem | null;
  sessionId: string | null;
}

interface SmithmagicLogState {
  recording: boolean;
  status: ForgeStatus;
  chosenItem: FmSessionItem | null;
  target: RecordingTarget | null;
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
        runes: value.runes.filter((use: Partial<RuneUse> | null) => smithmagicRuneById.has(String(use?.runeId)) && Number.isInteger(use?.count) && use!.count! >= 0),
        frozenPrices: value.frozenPrices && typeof value.frozenPrices === "object" ? value.frozenPrices : {},
      },
    ];
  });
}

export const useSmithmagicLogStore = create<SmithmagicLogState>(() => ({
  recording: false,
  status: "connecting",
  chosenItem: null,
  target: null,
  itemInForge: "",
  stocksRead: false,
  sessions: parseSessions(readStorage(SESSION_STORAGE_KEY)),
}));

const set = useSmithmagicLogStore.setState;
let stopWatching: (() => void) | null = null;
let lastReadingTimer: ReturnType<typeof setTimeout> | undefined;
let tracks: StockTracks = new Map();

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

interface TrackedForgeItem {
  forge: ForgeItem;
  item: FmSessionItem | null;
  sessionId: string | null;
  rangesTried: number;
  nameTried: boolean;
}

let forgeItems: TrackedForgeItem[] = [];
let currentForgeItem: TrackedForgeItem | null = null;

async function findItem({ name, ranges }: ForgeItem): Promise<DofusItem | null> {
  for (const subset of identifyingRanges(ranges)) {
    const found = bestItemForRanges(await searchEquipmentByRanges(subset), ranges);
    if (found) return found;
  }
  if (!name) return null;
  return (await searchEquipment(name)).find((item) => isExactItemName(itemName(item), name)) ?? null;
}

async function identify(tracked: TrackedForgeItem) {
  const { forge } = tracked;
  if (tracked.item || (forge.ranges.size <= tracked.rangesTried && (!forge.name || tracked.nameTried))) return;
  tracked.rangesTried = forge.ranges.size;
  tracked.nameTried = Boolean(forge.name);
  const craft = forge.name ? knownCraft(forge.name) : null;
  const found = craft ?? (await findItem(forge).then((item) => item && toSessionItem(item), () => null));
  if (!found || tracked.item) return;
  tracked.item = found;
  if (tracked.sessionId) updateSession(tracked.sessionId, (session) => ({ ...session, item: session.item ?? found }));
  if (tracked === currentForgeItem) set({ itemInForge: found.name });
}

function trackForgeItem(reading: FmReading): TrackedForgeItem {
  const { target } = useSmithmagicLogStore.getState();
  const read = readForgeItem(reading);
  const isRead = (tracked: TrackedForgeItem) => target !== null || isSameForgeItem(tracked.forge, read);
  let tracked = currentForgeItem && isRead(currentForgeItem) ? currentForgeItem : forgeItems.find(isRead);
  if (tracked) {
    tracked.forge = mergeForgeItem(tracked.forge, read);
  } else {
    tracked = { forge: read, item: target?.item ?? null, sessionId: target?.sessionId ?? null, rangesTried: 0, nameTried: false };
    forgeItems.push(tracked);
  }
  currentForgeItem = tracked;
  void identify(tracked);
  return tracked;
}

function recordUses(tracked: TrackedForgeItem, uses: RuneUse[]) {
  const { sessions } = useSmithmagicLogStore.getState();
  const open =
    sessions.find((session) => session.id === tracked.sessionId) ?? sessions.find((session) => tracked.item && session.item?.id === tracked.item.id);
  if (open) {
    tracked.sessionId = open.id;
    updateSession(open.id, (session) => ({ ...session, runes: addRuneUses(session.runes, uses) }));
    return;
  }
  const runes = addRuneUses([], uses).filter((use) => use.count > 0);
  if (!runes.length) return;
  const session: FmSession = {
    id: crypto.randomUUID(),
    startedAt: new Date().toISOString(),
    readName: tracked.forge.name,
    item: tracked.item,
    runes,
    frozenPrices: {},
  };
  tracked.sessionId = session.id;
  saveSessions([session, ...sessions]);
}

export function handleForgeReading(reading: FmReading) {
  if (!reading.rows.length) return;
  const tracked = trackForgeItem(reading);
  set({
    itemInForge: tracked.item?.name || tracked.forge.name,
    stocksRead: reading.rows.some((row) => row.stock?.some((stock) => stock !== null)),
  });
  const followed = followReading(tracks, reading);
  tracks = followed.tracks;
  if (followed.uses.length) recordUses(tracked, followed.uses);
}

export function chooseFmItem(item: FmSessionItem | null) {
  set({ chosenItem: item });
}

export function startFmRecording() {
  const { chosenItem } = useSmithmagicLogStore.getState();
  record(chosenItem && { item: chosenItem, sessionId: null });
}

export function resumeSession(session: FmSession) {
  record({ item: session.item, sessionId: session.id });
}

function record(target: RecordingTarget | null) {
  endWatching();
  tracks = new Map();
  forgeItems = [];
  currentForgeItem = null;
  set({ recording: true, target, status: "connecting", itemInForge: "", stocksRead: false });
  stopWatching = watchForge(({ status, reading }) => {
    set({ status });
    if (status === "no-forge") tracks = leaveForge(tracks);
    if (reading && status === "watching") handleForgeReading(reading);
  });
}

function endWatching() {
  clearTimeout(lastReadingTimer);
  stopWatching?.();
  stopWatching = null;
  set({ target: null });
}

export function stopFmRecording() {
  clearTimeout(lastReadingTimer);
  lastReadingTimer = setTimeout(endWatching, LAST_READING_MS);
  set({ recording: false });
}

export function resumeSmithmagic(entry: TradeEntry) {
  const open = useSmithmagicLogStore.getState().sessions.find((session) => session.id === entry.id);
  resumeSession(open ?? reopenSmithmagic(entry));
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
  const { recording, sessions } = useSmithmagicLogStore.getState();
  if (!recording) endWatching();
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

export function reopenSmithmagic(entry: TradeEntry): FmSession {
  const session: FmSession = {
    id: entry.id,
    startedAt: entry.date,
    readName: entry.itemName,
    item: { id: entry.itemId, name: entry.itemName, iconId: entry.iconId, level: entry.level },
    runes: (entry.runes ?? []).map(({ runeId, count }) => ({ runeId, count })),
    frozenPrices: Object.fromEntries((entry.runes ?? []).map((use) => [use.runeId, use.unitPrice])),
  };
  restoreSession(session);
  return session;
}
