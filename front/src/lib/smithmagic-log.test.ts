import { describe, expect, test } from "vitest";
import type { FmReading } from "@/lib/smithmagic";
import { addRuneUses, followReading, followStock, sameItemName, type RuneUse, type StockTrack, type StockTracks } from "@/lib/smithmagic-log";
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
