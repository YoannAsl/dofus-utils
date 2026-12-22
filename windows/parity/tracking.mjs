import { load } from "./site.mjs";

const NAMES = ["Anneau Brûlé", "Cœur d’Osier", "Cape Élimée", "Épée 2", "Épée 10", "Amulette du Vent", "œuf bleu", "Zeste"];

export async function tracking(random, scale) {
  const { integer, pick, chance, many, next } = random;
  const trades = await load("lib/trades.ts");
  const { runes, smithmagicRunesByName, findRuneByName, findSmithmagicRuneByName, shortRuneName } = await load("lib/runes.ts");
  const { sortRows } = await load("lib/table-sort.ts");
  const { formatMoney } = await load("lib/format.ts");
  const { parsePrice } = await load("lib/prices.ts");
  const { matchEffect } = await load("lib/smithmagic.ts");
  const log = await load("lib/smithmagic-log.ts");
  const { marketNamePattern } = await load("lib/dofusdb.ts");

  const day = () => `2026-0${integer(1, 9)}-${String(integer(10, 28))}T${chance(0.3) ? "10:00:00.000" : `${integer(10, 23)}:${integer(10, 59)}:${integer(10, 59)}.${integer(100, 999)}`}Z`;
  const item = () => {
    const id = integer(1, 5);
    return { itemId: id, itemName: NAMES[id], iconId: chance(0.8) ? id * 10 : null, level: chance(0.8) ? id * 20 : null };
  };
  const newestFirst = (entries) => entries.sort((a, b) => b.date.localeCompare(a.date));

  const trade = (index) => {
    const kind = pick(["craft", "craft", "sale", "smithmagic"]);
    return {
      id: `t${index}`,
      date: day(),
      kind,
      ...item(),
      quantity: kind === "smithmagic" ? 1 : integer(1, 12),
      amount: chance(0.1) ? 0 : integer(1, 9_000_000),
      fees: kind === "sale" && chance(0.7) ? integer(0, 90_000) : 0,
      runes: kind === "smithmagic" ? many(integer(0, 3), () => ({ runeId: pick(smithmagicRunesByName).id, count: integer(1, 200), unitPrice: integer(0, 5000) })) : [],
    };
  };
  const shatter = (index) => ({
    id: `s${index}`,
    date: day(),
    ...(chance(0.1) ? { itemId: null, itemName: pick(NAMES), iconId: null, level: null } : item()),
    quantity: integer(1, 10),
    unitCost: integer(0, 400_000),
    coefficient: chance(0.5) ? integer(1, 4000) / 10 : null,
    runes: many(integer(0, 4), () => ({ id: String(pick(runes).id), quantity: integer(1, 300), price: chance(0.2) ? null : chance(0.2) ? next() * 1000 : integer(1, 9000) })),
  });

  const ledgers = many(15 * scale, () => {
    const entries = newestFirst(many(integer(0, 14), trade));
    const shatters = newestFirst(many(integer(0, 6), shatter));
    const prices = Object.fromEntries(many(3, () => [integer(1, 5), integer(1, 1_000_000)]));
    const expected = trades.summarizeTrades(entries, shatters).map((ledger) => ({ ...ledger, ...trades.ledgerResult(ledger, ledger.itemId === null ? null : (prices[ledger.itemId] ?? null)) }));
    return { trades: entries, shatters, prices, expected };
  });

  const misread = (text) =>
    [...text].map((letter) => (chance(0.06) ? "" : chance(0.06) ? pick([..."aeiolrnt1 "]) : letter)).join("") + (chance(0.2) ? "s" : "");
  const labels = [...new Set(runes.map((rune) => rune.effect.label))].concat(["Dommage aux sorts", "Dommages d'armes", "Résistance Neutre", "Dommages mêlée", "Résistances Critiques", "Soins", ""]);
  const effects = many(150 * scale, () => {
    const label = misread(pick(labels));
    const percent = chance(0.3);
    return { label, percent, expected: matchEffect(label, percent)?.characteristic ?? null };
  });

  const stocks = many(20 * scale, () => {
    let tracks = new Map();
    let stock = many(3, () => integer(0, chance(0.3) ? 8 : 2500));
    const label = pick(["Vitalité", "Force", "Sagesse", "Résistance Feu", "PA", "Critique"]);
    const steps = many(integer(5, 30), () => {
      if (chance(0.08)) {
        tracks = log.leaveForge(tracks);
        if (chance(0.6)) stock = stock.map((count) => count + integer(0, 1000));
        return { leaves: true };
      }
      stock = stock.map((count) => (chance(0.5) ? Math.max(0, count - integer(0, chance(0.1) ? 60 : 3)) : chance(0.05) ? count + integer(1, 200) : count));
      const seen = stock.map((count) => (chance(0.06) ? null : chance(0.06) ? pick([0, 1, Math.floor(count / 10), count + 600, Number(String(count).slice(1) || 0)]) : count));
      const reading = { item: "", reliquat: null, settled: chance(0.4), rows: [{ min: 1, max: 9, value: 1, percent: label === "Critique", label, text: label, stock: seen }] };
      const followed = log.followReading(tracks, reading);
      tracks = followed.tracks;
      return { stock: seen, settled: reading.settled, expected: followed.uses };
    });
    return { label, percent: label === "Critique", steps };
  });

  const forgeLabels = ["Vitalité", "Force", "Sagesse", "Chance", "Agilité", "Prospection", "Tacle", "Fuite", "Soins", "PA"];
  const forgeItems = many(20 * scale, () => {
    const read = (name) => ({
      item: name,
      reliquat: null,
      rows: forgeLabels.filter(() => chance(0.6)).map((label) => ({ min: chance(0.05) ? null : integer(0, 9), max: integer(5, 60), value: 1, percent: false, label, text: label })),
    });
    const first = read(chance(0.5) ? misread("ANNEAU DU VENT") : "");
    const second = chance(0.5) ? { ...first, item: chance(0.5) ? misread("ANNEAU DU VENT") : "", rows: first.rows.filter(() => chance(0.8)).map((row) => (chance(0.2) ? { ...row, max: row.max + 1 } : row)) } : read(chance(0.5) ? "CAPE DU SOIR" : "");
    const known = log.readForgeItem(first);
    const seen = log.readForgeItem(second);
    const merged = log.mergeForgeItem(known, seen);
    const candidates = many(integer(1, 4), (index) => ({
      id: index + 1,
      name: `Objet ${index + 1}`,
      effects: [...merged.ranges.values()].filter(() => chance(0.85)).map((range) => ({ effectId: 0, characteristic: range.characteristic, from: chance(0.1) ? -range.min : range.min, to: range.max === range.min ? 0 : range.max })),
    }));
    return {
      first,
      second,
      candidates,
      same: log.isSameForgeItem(known, seen),
      merged: { name: merged.name, ranges: [...merged.ranges.values()] },
      identifying: log.identifyingRanges(merged.ranges),
      best: merged.ranges.size ? (log.bestItemForRanges(candidates, merged.ranges)?.id ?? null) : null,
    };
  });

  return {
    ledgers,
    taxes: many(40 * scale, () => integer(1, 90_000_000)).map((amount) => ({ amount, expected: trades.hdvTax(amount) })),
    money: many(60 * scale, () => (next() - 0.4) * 10 ** integer(0, 9)).map((value) => ({ value, expected: formatMoney(value).replace("-0", "0") })),
    prices: ["", "0", "0,4", "1 234", "1 234,5", "12.5", "-3", "abc", "1,2,3", "1e3", " 7 "].map((text) => ({ text, expected: parsePrice(text) })),
    runes: smithmagicRunesByName.map((rune) => ({
      id: rune.id,
      expected: { tier: rune.tierRank, baseName: rune.baseName, shortName: shortRuneName(rune), density: rune.density, label: rune.effect.label },
    })),
    typedRunes: many(120 * scale, () => pick(smithmagicRunesByName).name)
      .map((name) => pick([name, name.replace("Rune ", ""), name.toLowerCase(), ` ${name.toUpperCase()} `, name.slice(0, -1)]))
      .map((text) => ({ text, rune: findRuneByName(text)?.id ?? null, smithmagic: findSmithmagicRuneByName(text)?.id ?? null })),
    sorts: many(30 * scale, () => {
      const words = chance(0.5);
      const values = many(integer(0, 12), () => (chance(0.2) ? null : words ? pick(NAMES) : integer(-3, 9)));
      const direction = pick(["asc", "desc"]);
      return { values, direction, expected: sortRows(values.map((value, index) => ({ value, index })), { key: "value", direction }, (row) => row.value).map((row) => row.index) };
    }),
    effects,
    stocks,
    forgeItems,
    names: many(60 * scale, () => [misread("ANNEAU DE BRÛLEUR"), chance(0.5) ? "Anneau de Brûleur" : misread("Cœur d’Osier")]).map(([left, right]) => ({
      left,
      right,
      same: log.sameItemName(left, right),
      exact: log.isExactItemName(left, right),
      pattern: marketNamePattern(left),
    })),
  };
}
