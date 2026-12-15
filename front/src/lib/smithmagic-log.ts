import { runes, type Rune } from "@/lib/runes";
import { editDistance, matchEffect, type FmReading } from "@/lib/smithmagic";
import { normalizeText } from "@/lib/text";

const MAX_UNSEEN_DROP_TO_INFERRED_STOCK = 3;
const LARGEST_INFERRED_STOCK = 1;
const MAX_NAME_DIFFERENCE = 0.15;

export interface StockTrack {
  stock: number;
  before: number | null;
}

export interface RuneUse {
  runeId: number;
  count: number;
}

export function followStock(track: StockTrack | undefined, stock: number): { track: StockTrack; used: number } {
  if (!track) return { track: { stock, before: null }, used: 0 };
  const { stock: last, before } = track;
  if (stock === last) return { track, used: 0 };
  if (stock <= LARGEST_INFERRED_STOCK && last - stock > MAX_UNSEEN_DROP_TO_INFERRED_STOCK) return { track, used: 0 };
  if (before !== null) {
    const dropWasTooLarge = last < before && stock > last && stock <= before;
    if (dropWasTooLarge) return { track: { stock, before }, used: last - stock };
    const riseWasMisread = last > before && stock <= before;
    if (riseWasMisread) return { track: { stock, before }, used: before - stock };
  }
  return { track: { stock, before: last }, used: Math.max(0, last - stock) };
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
      const { track, used } = followStock(next.get(rune.id), stock);
      next.set(rune.id, track);
      if (used) uses.push({ runeId: rune.id, count: used });
    }
  }
  return { tracks: next, uses };
}

export function addRuneUses(current: RuneUse[], uses: RuneUse[]): RuneUse[] {
  const counts = new Map(current.map((use) => [use.runeId, use.count]));
  for (const { runeId, count } of uses) counts.set(runeId, Math.max(0, (counts.get(runeId) ?? 0) + count));
  return [...counts].map(([runeId, count]) => ({ runeId, count }));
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
