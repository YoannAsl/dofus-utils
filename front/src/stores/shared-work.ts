import { parseCraftList, type CraftListEntry } from "@/lib/craft-list";
import { parseSessions, type FmSession } from "@/lib/fm-sessions";
import { isUnusedStable, parseStables, type FamilyStable } from "@/lib/mounts/stored-stable";
import type { MountFamilyId } from "@/lib/mounts/types";
import type { SharedChange, SharedWork } from "@/lib/shared-data";
import { readStorage, writeStorage } from "@/lib/storage";
import { readLink, recordChanges, sharedSnapshot } from "@/stores/shared-outbox";

export const CRAFT_LIST_STORAGE_KEY = "dofus-craft-list-v1";
export const SESSION_STORAGE_KEY = "dofus-fm-sessions-v1";
export const STABLE_STORAGE_KEY = "dofus-elevage";

export const newCraftKey = () => crypto.randomUUID();

const listeners = new Set<(work: SharedWork) => void>();

export function onSharedWork(listener: (work: SharedWork) => void) {
  listeners.add(listener);
}

export function publishWork(work: SharedWork) {
  for (const listener of listeners) listener(work);
}

function sharedWork() {
  return readLink().workLinked ? (sharedSnapshot()?.work ?? null) : null;
}

export function loadCraftList(): CraftListEntry[] {
  return parseCraftList(sharedWork()?.crafts ?? readStorage(CRAFT_LIST_STORAGE_KEY), newCraftKey);
}

export function loadSessions(): FmSession[] {
  return parseSessions(sharedWork()?.sessions ?? readStorage(SESSION_STORAGE_KEY));
}

export function loadStables() {
  return parseStables(sharedWork()?.stables ?? readStorage(STABLE_STORAGE_KEY));
}

export function browserWork(): SharedWork {
  const stables = Object.entries(parseStables(readStorage(STABLE_STORAGE_KEY))).filter(([, stable]) => !isUnusedStable(stable));
  return {
    crafts: parseCraftList(readStorage(CRAFT_LIST_STORAGE_KEY), newCraftKey),
    sessions: parseSessions(readStorage(SESSION_STORAGE_KEY)),
    stables: Object.fromEntries(stables),
  };
}

export function persistWork(storageKey: string, value: unknown, changes: SharedChange[]) {
  const { workLinked, workMerging } = readLink();
  if (!workLinked) writeStorage(storageKey, value);
  if (changes.length && (workLinked || workMerging)) recordChanges(changes);
}

export function stableChanges(family: MountFamilyId, values: Partial<FamilyStable>): SharedChange[] {
  return Object.entries(values).map(([field, value]): SharedChange => ({ kind: "stable", family, field: field as keyof FamilyStable, value }));
}

export function shareStableOfThisBrowser(family: MountFamilyId) {
  const { draft, plan, done, mode, avoidObtained } = parseStables(readStorage(STABLE_STORAGE_KEY))[family];
  recordChanges(stableChanges(family, { draft, plan, done, mode, avoidObtained }));
}
