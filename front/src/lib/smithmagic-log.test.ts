import { describe, expect, test } from "vitest";
import type { FmReading } from "@/lib/smithmagic";
import {
  addRuneUses,
  bestItemForRanges,
  followReading,
  followStock,
  identifyingRanges,
  isSameForgeItem,
  leaveForge,
  readForgeItem,
  sameItemName,
  type RuneUse,
  type StockTrack,
  type StockTracks,
} from "@/lib/smithmagic-log";
import { ledgerResult, parseTradeEntries, summarizeTrades, type TradeEntry } from "@/lib/trades";

function usedOver(...stocks: number[]) {
  let track: StockTrack | undefined;
  let total = 0;
  for (const stock of stocks) {
    const step = followStock(track, stock);
    track = step.track;
    total += step.used;
  }
  return total;
}

describe("followStock", () => {
  test("counts every rune that leaves the stock", () => {
    expect(usedOver(168)).toBe(0);
    expect(usedOver(168, 167, 166, 160)).toBe(8);
  });

  test("ignores runes bought during the session", () => {
    expect(usedOver(5, 4, 104, 103)).toBe(2);
  });

  test("gives back a rune taken out of the forge slot", () => {
    expect(usedOver(168, 167, 168)).toBe(0);
  });

  test("recovers from a misread stock, too low or too high", () => {
    expect(usedOver(2201, 201, 2200)).toBe(1);
    expect(usedOver(168, 768, 167)).toBe(1);
  });

  test("does not take a covered cell for an empty stock", () => {
    expect(usedOver(2201, 0, 2200)).toBe(1);
    expect(usedOver(2, 1, 0)).toBe(2);
  });

  test("recovers from the same misread seen several times", () => {
    expect(usedOver(118, 18, 17, 116, 115)).toBe(3);
  });

  test("holds a large fall until the screen settles on it", () => {
    const { track } = followStock(undefined, 1500);
    expect(followStock(track, 150).used).toBe(0);
    expect(followStock(track, 1400, true).used).toBe(100);
  });

  test("counts a stock emptied between two readings once the screen settles", () => {
    const { track } = followStock(undefined, 5);
    expect(followStock(followStock(track, 0).track, 0, true).used).toBe(5);
  });
});

const VI = { simple: 1523, pa: 1548, ra: 1554 };
const reading = (item: string, stock: (number | null)[], label = "Vitalité"): FmReading => ({
  item,
  reliquat: null,
  rows: [{ min: 71, max: 100, value: 43, percent: false, label, text: label, stock }],
});

function usesOver(...readings: FmReading[]) {
  let tracks: StockTracks = new Map();
  let uses: RuneUse[] = [];
  for (const next of readings) {
    const step = followReading(tracks, next);
    tracks = step.tracks;
    uses = addRuneUses(uses, step.uses);
  }
  return uses;
}

describe("buying runes away from the forge", () => {
  const settled = (stock: number): FmReading => ({ ...reading("A", [stock]), settled: true });
  function visits(...stocks: number[][]) {
    let tracks: StockTracks = new Map();
    let uses: RuneUse[] = [];
    for (const visit of stocks) {
      for (const stock of visit) {
        const step = followReading(tracks, settled(stock));
        tracks = step.tracks;
        uses = addRuneUses(uses, step.uses);
      }
      tracks = leaveForge(tracks);
    }
    return uses.reduce((sum, use) => sum + use.count, 0);
  }

  test("never counts the bought runes", () => {
    expect(visits([500, 498], [1498, 1497])).toBe(3);
    expect(visits([500, 490], [495, 494])).toBe(11);
  });

  test("keeps the count when the new stock is misread for a while", () => {
    expect(visits([500, 498], [1498, 1497, 497, 496, 1495])).toBe(5);
  });

  test("forgets a large fall read while the forge was closing", () => {
    const open = followReading(new Map(), reading("A", [1500]));
    const closing = followReading(open.tracks, reading("A", [15]));
    const back = followReading(leaveForge(closing.tracks), { ...reading("A", [2499]), settled: true });
    expect([...closing.uses, ...back.uses]).toEqual([]);
  });
});

describe("followReading", () => {
  test("turns the column of a stock into the simple, Pa or Ra rune", () => {
    expect(usesOver(reading("A", [100, 50, 20]), reading("A", [99, 50, 17]))).toEqual([
      { runeId: VI.simple, count: 1 },
      { runeId: VI.ra, count: 3 },
    ]);
  });

  test("catches up after an unread stock or a line scrolled away", () => {
    expect(usesOver(reading("A", [0, 50, 0]), reading("A", [0, null, 0]), reading("A", [], "Sagesse"), reading("A", [0, 47, 0]))).toEqual([{ runeId: VI.pa, count: 3 }]);
  });
});

test("sameItemName accepts OCR slips but separates items", () => {
  expect(sameItemName("ANNEAU DE PADGREF", "Anneau de Padgref")).toBe(true);
  expect(sameItemName("ANNEAU DE PADGREE", "Anneau de Padgref")).toBe(true);
  expect(sameItemName("Anneau de Padgref", "Amulette de Wulan")).toBe(false);
  expect(sameItemName("", "")).toBe(false);
});

describe("smithmagic in the ledger", () => {
  const entry = (kind: TradeEntry["kind"], day: number, amount: number): TradeEntry => ({
    id: `${kind}-${day}`,
    date: `2026-12-0${day}T10:00:00.000Z`,
    kind,
    itemId: 1,
    itemName: "Anneau de Padgref",
    iconId: null,
    level: 197,
    quantity: 1,
    amount,
    fees: 0,
    ...(kind === "smithmagic" ? { runes: [{ runeId: VI.ra, count: 2, unitPrice: amount / 2 }] } : {}),
  });

  test("adds the runes to the cost of the crafted item without crafting another", () => {
    const [ledger] = summarizeTrades([entry("craft", 1, 1000), entry("smithmagic", 2, 400), entry("sale", 3, 2000)]);
    expect(ledger).toMatchObject({ crafted: 1, smithmagic: 400, spent: 1400 });
    expect(ledgerResult(ledger!, null)).toMatchObject({ unitCost: 1400, margin: 600, balance: 600 });
  });

  test("keeps the runes through storage and drops malformed ones", () => {
    const saved = entry("smithmagic", 1, 400);
    const [parsed] = parseTradeEntries(JSON.parse(JSON.stringify([{ ...saved, runes: [...saved.runes!, { runeId: -1, count: 1, unitPrice: 1 }] }])));
    expect(parsed).toEqual(saved);
  });
});

describe("recognising the item in the forge", () => {
  const ranges: [string, number, number, boolean?][] = [
    ["Vitalité", 251, 300],
    ["Intelligence", 61, 80],
    ["Agilité", 16, 25],
    ["Sagesse", 31, 40],
    ["PA", 1, 1],
    ["Prospection", 16, 20],
    ["Résistance Neutre", 6, 8, true],
  ];
  const forge = (rows: typeof ranges, item = "") =>
    readForgeItem({ item, reliquat: null, rows: rows.map(([label, min, max, percent = false]) => ({ label, min, max, percent, value: min, text: label })) });
  const effect = (characteristic: number, from: number, to: number) => ({ effectId: 0, characteristic, from, to });
  const seculaire = {
    id: 14080,
    name: "Amulette Séculaire",
    effects: [effect(11, 251, 300), effect(15, 61, 80), effect(14, 16, 25), effect(12, 31, 40), effect(1, 1, 0), effect(48, 16, 20), effect(37, 6, 8)],
  };

  test("keeps the same item when its name scrolls away or a range is misread", () => {
    const named = forge(ranges, "AMULETTE SÉCULAIRE");
    expect(isSameForgeItem(named, forge(ranges))).toBe(true);
    expect(isSameForgeItem(named, forge([["Vitalité", 25, 300], ...ranges.slice(1)]))).toBe(true);
    expect(isSameForgeItem(named, forge([["Vitalité", 71, 100], ["Intelligence", 41, 60], ["Agilité", 41, 60], ["Sagesse", 31, 40]]))).toBe(false);
  });

  test("finds the item from its ranges alone", () => {
    const { ranges: read } = forge(ranges);
    expect(identifyingRanges(read)[0]).toEqual([
      { characteristic: 11, min: 251, max: 300 },
      { characteristic: 15, min: 61, max: 80 },
      { characteristic: 12, min: 31, max: 40 },
    ]);
    const other = { id: 1, name: "Autre", effects: seculaire.effects.slice(0, 3) };
    expect(bestItemForRanges([other, seculaire], read)?.id).toBe(14080);
  });

  test("does not guess between equal or poor matches", () => {
    const { ranges: read } = forge(ranges);
    expect(bestItemForRanges([seculaire, { ...seculaire, id: 2 }], read)).toBeNull();
    expect(bestItemForRanges([{ id: 1, effects: seculaire.effects.slice(0, 3) }], read)).toBeNull();
    expect(identifyingRanges(forge(ranges.slice(0, 2)).ranges)).toEqual([]);
  });
});
