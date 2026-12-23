import type { DofusItem, EffectRange } from "@/lib/dofusdb";
import { runes, type Rune } from "@/lib/runes";
import { editDistance, matchEffect, type FmReading } from "@/lib/smithmagic";
import { normalizeText } from "@/lib/text";

const MAX_UNSEEN_DROP_TO_INFERRED_STOCK = 3;
const LARGEST_INFERRED_STOCK = 1;
const MAX_USES_BETWEEN_READINGS = 20;
const MAX_NAME_DIFFERENCE = 0.15;
const MIN_SHARED_RANGES = 0.6;
const MIN_IDENTIFYING_RANGES = 3;
const MIN_ITEM_MATCH = 0.7;

interface SettledStock {
  base: number;
  stock: number;
}

export interface StockTrack extends SettledStock {
  pending: number | null;
  otherLevel: SettledStock | null;
  reopened: boolean;
}

export interface RuneUse {
  runeId: number;
  count: number;
}

function isJump(from: number, to: number) {
  return Math.abs(from - to) > MAX_USES_BETWEEN_READINGS || (to <= LARGEST_INFERRED_STOCK && from - to > MAX_UNSEEN_DROP_TO_INFERRED_STOCK);
}

function moveStock(track: StockTrack, stock: number): StockTrack {
  const settled = { stock, pending: null, reopened: false };
  const { base, otherLevel } = track;
  const current = { base, stock: track.stock };
  const backToOtherLevel = otherLevel && !track.reopened && isJump(track.stock, stock) && stock <= otherLevel.stock && !isJump(otherLevel.stock, stock);
  if (backToOtherLevel) return { ...settled, base: otherLevel.base, otherLevel: current };
  const bought = stock > track.stock && (track.reopened || stock > base);
  if (!bought) return { ...settled, base, otherLevel };
  return { ...settled, base: base + stock - track.stock, otherLevel: current };
}

export function followStock(track: StockTrack | undefined, stock: number, settled = false): { track: StockTrack; used: number } {
  if (!track) return { track: { base: stock, stock, pending: null, otherLevel: null, reopened: false }, used: 0 };
  let next = track;
  if (next.pending !== null && stock <= next.pending && !isJump(next.pending, stock)) next = moveStock(next, next.pending);
  next = isJump(next.stock, stock) && !settled ? { ...next, pending: stock } : moveStock(next, stock);
  return { track: next, used: next.base - next.stock - (track.base - track.stock) };
}

const runeByColumn = new Map<string, Rune>();
for (const rune of runes) {
  if (rune.characteristic === null || rune.characteristic <= 0) continue;
  runeByColumn.set(`${rune.characteristic}:${rune.tierRank - 1}`, rune);
}

export type StockTracks = ReadonlyMap<number, StockTrack>;

export function followReading(tracks: StockTracks, reading: FmReading): { tracks: StockTracks; uses: RuneUse[] } {
  const next = new Map(tracks);
  const uses: RuneUse[] = [];
  const seen = new Set<number>();
  for (const row of reading.rows) {
    const effect = matchEffect(row.label, row.percent);
    if (!effect) continue;
    for (const [column, stock] of (row.stock ?? []).entries()) {
      const rune = runeByColumn.get(`${effect.characteristic}:${column}`);
      if (!rune || stock === null || seen.has(rune.id)) continue;
      seen.add(rune.id);
      const { track, used } = followStock(next.get(rune.id), stock, reading.settled);
      next.set(rune.id, track);
      if (used) uses.push({ runeId: rune.id, count: used });
    }
  }
  return { tracks: next, uses };
}

export function leaveForge(tracks: StockTracks): StockTracks {
  return new Map([...tracks].map(([runeId, track]) => [runeId, { ...track, pending: null, reopened: true }]));
}

export function addRuneUses(current: RuneUse[], uses: RuneUse[]): RuneUse[] {
  const counts = new Map(current.map((use) => [use.runeId, use.count]));
  for (const { runeId, count } of uses) counts.set(runeId, Math.max(0, (counts.get(runeId) ?? 0) + count));
  return [...counts].filter(([, count]) => count > 0).map(([runeId, count]) => ({ runeId, count }));
}

function itemKey(name: string) {
  return normalizeText(name).replace(/[^a-z0-9œæ]+/g, " ").trim();
}

export function sameItemName(a: string, b: string) {
  const [left, right] = [itemKey(a), itemKey(b)];
  if (!left || !right) return false;
  return editDistance(left, right) / Math.max(left.length, right.length) <= MAX_NAME_DIFFERENCE;
}

export function isExactItemName(a: string, b: string) {
  return itemKey(a) === itemKey(b);
}

export interface ForgeItem {
  name: string;
  ranges: ReadonlyMap<number, EffectRange>;
}

export function readForgeItem(reading: FmReading): ForgeItem {
  const ranges = new Map<number, EffectRange>();
  for (const row of reading.rows) {
    const effect = matchEffect(row.label, row.percent);
    if (!effect || row.min === null || row.max === null || ranges.has(effect.characteristic)) continue;
    ranges.set(effect.characteristic, { characteristic: effect.characteristic, min: row.min, max: row.max });
  }
  return { name: reading.item, ranges };
}

export function isSameForgeItem(a: ForgeItem, b: ForgeItem) {
  if (a.name && b.name) return sameItemName(a.name, b.name);
  const shared = [...a.ranges.values()].filter((range) => b.ranges.has(range.characteristic));
  if (!shared.length) return true;
  const equal = shared.filter((range) => {
    const other = b.ranges.get(range.characteristic)!;
    return range.min === other.min && range.max === other.max;
  });
  return equal.length / shared.length >= MIN_SHARED_RANGES;
}

export function mergeForgeItem(known: ForgeItem, read: ForgeItem): ForgeItem {
  return { name: known.name || read.name, ranges: new Map([...read.ranges, ...known.ranges]) };
}

export function identifyingRanges(ranges: ForgeItem["ranges"]): EffectRange[][] {
  const distinctive = [...ranges.values()].filter((range) => range.min > 0 && range.max > range.min).sort((a, b) => b.max - a.max);
  if (distinctive.length < MIN_IDENTIFYING_RANGES) return [];
  const starts = [0, 3, 1].filter((start) => start + MIN_IDENTIFYING_RANGES <= distinctive.length);
  return starts.map((start) => distinctive.slice(start, start + MIN_IDENTIFYING_RANGES));
}

export function bestItemForRanges(items: DofusItem[], ranges: ForgeItem["ranges"]): DofusItem | null {
  const scored = items
    .map((item) => {
      const matched = [...ranges.values()].filter((range) =>
        item.effects?.some(
          (effect) =>
            effect.characteristic === range.characteristic &&
            Math.abs(effect.from) === Math.abs(range.min) &&
            Math.abs(effect.to || effect.from) === Math.abs(range.max),
        ),
      );
      return { item, score: matched.length / ranges.size };
    })
    .sort((a, b) => b.score - a.score);
  const [best, second] = scored;
  if (!best || best.score < MIN_ITEM_MATCH || best.score === second?.score) return null;
  return best.item;
}
