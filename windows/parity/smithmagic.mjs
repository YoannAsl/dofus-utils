import { load } from "./site.mjs";

const NAMES = ["Anneau", "Âme", "amulette", "Bottes d'Ébène", "Bottes d’Ébène", "Épée", "épée 2", "Épée 10", "Œil", "Zoth", "Cape-Ovri", "Cape Ovri", "Çoiffe"];
const TYPES = { 1: "Amulette", 9: "Anneau", 10: "Ceinture", 6: "Épée", 82: "Bouclier" };

export async function smithmagic(random, scale) {
  const { integer, pick, chance, many } = random;
  const { calculateRuneAcquisition, calculateItemEconomy } = await load("lib/pricing.ts");
  const { DEFAULT_XP_RUNE_ID, runeFamily, xpRunes } = await load("lib/runes.ts");
  const { normalizeText } = await load("lib/text.ts");
  const { FM_JOB_GROUPS } = await load("lib/dofusdb.ts");
  const { buildCandidate, SORTERS } = await load("routes/items-fm.tsx");

  const acquisitions = many(80 * scale, () => {
    const rune = pick(xpRunes);
    const prices = Object.fromEntries([...runeFamily(rune).values()].filter(() => chance(0.7)).map((entry) => [entry.id, integer(1, 400) * 9 ** (entry.tierRank - 1)]));
    const { best } = calculateRuneAcquisition(rune, runeFamily(rune), (entry) => prices[entry.id] ?? null);
    return { rune: rune.id, prices, expected: best && { cost: best.cost, label: best.label } };
  });

  const searches = many(25 * scale, () => {
    const rune = pick(xpRunes);
    const items = many(integer(1, 25), (index) => {
      const typeId = Number(pick(Object.keys(TYPES)));
      const effects = many(integer(0, 4), () => {
        const source = chance(0.7) ? rune : pick(xpRunes);
        const from = integer(-20, 90);
        return { effectId: source.effectId, characteristic: chance(0.9) ? source.characteristic : 1, from, to: chance(0.3) ? 0 : from + integer(0, 40) };
      });
      return { id: index + 1, name: pick(NAMES), level: integer(1, 6) * 10, typeId, typeName: TYPES[typeId], effects };
    });
    const prices = Object.fromEntries(items.filter(() => chance(0.7)).map((item) => [item.id, integer(1, 5) * 1000]));
    const runeCost = chance(0.8) ? integer(1, 3000) : null;
    const filter = { typeId: chance(0.2) ? Number(pick(Object.keys(TYPES))) : null, min: chance(0.3) ? integer(1, 40) : null, max: chance(0.3) ? integer(20, 60) : null, text: chance(0.4) ? pick(["ane", "EPEE", "bot", "o", "é"]) : "" };
    const sort = pick(Object.keys(SORTERS));
    const query = normalizeText(filter.text);
    const candidates = items.map((item) => buildCandidate({ ...item, name: { fr: item.name }, type: { name: { fr: item.typeName } } }, rune)).filter((candidate) => candidate !== null);
    const expected = candidates
      .filter(
        (candidate) =>
          (!filter.typeId || candidate.item.typeId === filter.typeId) &&
          (filter.min === null || candidate.level >= filter.min) &&
          (filter.max === null || candidate.level <= filter.max) &&
          (!query || normalizeText(candidate.name).includes(query) || normalizeText(candidate.typeName).includes(query)),
      )
      .map((candidate) => ({ candidate, economy: calculateItemEconomy(candidate, { best: runeCost && { cost: runeCost } }, prices[candidate.id] ?? null) }))
      .sort(SORTERS[sort])
      .map(({ candidate, economy }) => ({
        id: Number(candidate.id),
        min: candidate.minValue,
        max: candidate.maxValue,
        uses: candidate.runeUses,
        density: candidate.potentialDensity,
        runeCost: economy.runeCost,
        total: economy.totalCost,
        costPerDensity: economy.costPerDensity,
      }));
    return { rune: rune.id, items, prices, runeCost, filter, sort, expected };
  });

  const reference = [{ defaultRune: Number(DEFAULT_XP_RUNE_ID), runes: xpRunes.map((rune) => rune.id), jobs: FM_JOB_GROUPS.map(({ label, typeIds }) => ({ label, typeIds })) }];
  return { reference, acquisitions, searches };
}
