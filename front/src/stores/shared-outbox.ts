import type { MountFamilyId } from "@/lib/mounts/types";
import { applyChanges, changeTarget, type SharedChange, type SharedData } from "@/lib/shared-data";
import { writeStorage } from "@/lib/storage";

const LINK_KEY = "dofus-shared-link-v1";
const OUTBOX_KEY = "dofus-shared-outbox-v1";
const SNAPSHOT_KEY = "dofus-shared-snapshot-v1";

export interface SharedLink {
  browser: string;
  merging: boolean;
  linked: boolean;
  hasMoreToOffer: boolean;
  workMerging?: boolean;
  workLinked?: boolean;
  stablesToOffer?: MountFamilyId[];
}

export interface PendingChange {
  key: string;
  change: SharedChange;
}

const unsaved = new Map<string, unknown>();
let onRecorded = () => {};

function read<T>(key: string): T | null {
  if (unsaved.has(key)) return unsaved.get(key) as T;
  try {
    return JSON.parse(localStorage.getItem(key) ?? "null") as T | null;
  } catch {
    return null;
  }
}

function write(key: string, value: unknown) {
  try {
    localStorage.setItem(key, JSON.stringify(value));
    unsaved.delete(key);
  } catch {
    unsaved.set(key, value);
  }
}

export function readLink(): SharedLink {
  return read<SharedLink>(LINK_KEY) ?? { browser: "", merging: false, linked: false, hasMoreToOffer: false };
}

export function updateLink(changes: Partial<SharedLink>) {
  const link = { ...readLink(), ...changes };
  link.browser ||= crypto.randomUUID();
  write(LINK_KEY, link);
  return link;
}

export function pendingChanges() {
  return read<PendingChange[]>(OUTBOX_KEY) ?? [];
}

export function acknowledgeChanges(sent: PendingChange[]) {
  const keys = new Set(sent.map((pending) => pending.key));
  write(OUTBOX_KEY, pendingChanges().filter((pending) => !keys.has(pending.key)));
}

export function recordChanges(changes: SharedChange[]) {
  const targets = new Set(changes.map(changeTarget).filter((target) => target !== null));
  const kept = pendingChanges().filter(({ change }) => !targets.has(changeTarget(change) ?? ""));
  write(OUTBOX_KEY, [...kept, ...changes.map((change) => ({ key: crypto.randomUUID(), change }))]);
  onRecorded();
}

export function whenRecorded(listener: () => void) {
  onRecorded = listener;
  return () => {
    if (onRecorded === listener) onRecorded = () => {};
  };
}

export function saveSharedSnapshot(data: SharedData) {
  write(SNAPSHOT_KEY, data);
}

export function sharedSnapshot(): SharedData | null {
  if (!readLink().linked) return null;
  const snapshot = read<SharedData>(SNAPSHOT_KEY);
  if (!snapshot) return null;
  return applyChanges(snapshot, pendingChanges().map(({ change }) => change));
}

export function persist(storageKey: string, value: unknown, changes: SharedChange[]) {
  const { linked, merging } = readLink();
  if (!linked) writeStorage(storageKey, value);
  if (!changes.length || !(linked || merging)) return;
  recordChanges(changes);
}

export function entryChanges<T extends { id: string }>(before: T[], after: T[], saved: (entry: T) => SharedChange, deleted: (id: string) => SharedChange) {
  const known = new Set(before);
  const ids = new Set(after.map((entry) => entry.id));
  return [...before.filter((entry) => !ids.has(entry.id)).map((entry) => deleted(entry.id)), ...after.filter((entry) => !known.has(entry)).map(saved)];
}
