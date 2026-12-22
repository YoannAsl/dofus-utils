import { load } from "./site.mjs";

const EFFECT_TEXTS = [
  "+30 Vitalité", "7% Critique", "-20 Résistance Feu", "8% Résistance Air", "1 000 Initiative", "−5 Sagesse", "355 Vitalité [351 d 400]", "0 45 Chance [41 d 60]", "@ IO Résistances Feu [16 d 20]", "•B -13 Tacle [-15 d -11]",
  "critique [4 5]", "13 Dommages Neutre [12 d 16]", "1 PA", "1 Portée", "2 Invocations", "lS Soins (10 à 20)", "+ 12 Force", "3 % Dommages mêlée", "0 Agilité", "- 4 Fuite", "e 13 Dommages Neutre", "Prospection 12",
];
const OTHER_TEXTS = ["Cape Ovri", "Gelano", "Anneau - Niv. 60", "Niveau 200", "niv: 12", "Cape du Bouftou Niv. 10", "EFFETS", "Conditions", "Pièce de la panoplie", "", "  ", "|", "Anniv 20", "Niv 1000", "Épée — "];

export async function shatter(random, scale) {
  const { integer, pick, chance, many, next } = random;
  const { calculateShatter, calculateBreakEvenCoefficient } = await load("lib/shatter.ts");
  const { readItemCapture } = await load("lib/item-capture.ts");
  const { baseRuneByCharacteristic, runes } = await load("lib/runes.ts");
  const { buildLines, clampJet, applyCapture, parseCoefficient } = await load("components/brisage/shatter-calculator.tsx");
  const base = [...baseRuneByCharacteristic.values()];

  const forecasts = many(60 * scale, () => {
    const lines = many(integer(0, 9), () => {
      const rune = pick(base);
      const negative = chance(0.15);
      return { jet: integer(0, 400), weight: rune.effect.weight, runeValue: rune.value, negative, exo: !negative && chance(0.15), price: negative || chance(0.04) ? null : integer(1, chance(0.2) ? 90_000 : 900) };
    });
    const level = integer(1, 200);
    const coefficient = pick([100, integer(1, 4000), integer(1, 40_000) / 10, next() * 300]);
    return { level, coefficient, lines, expected: calculateShatter({ level, coefficient, lines }) };
  });

  const misread = (text) => [...text].map((letter) => (chance(0.04) ? pick([..."Il|0OSB %-[+eé"]) : letter)).join("");
  const captures = many(120 * scale, () => {
    const texts = [...many(integer(0, 4), () => pick(OTHER_TEXTS)), ...many(integer(0, 12), () => misread(pick(chance(0.9) ? EFFECT_TEXTS : OTHER_TEXTS)))];
    return { texts, expected: readItemCapture(texts.map((text) => ({ text, words: [] }))) };
  });

  const effectIds = runes.map((rune) => rune.effectId).filter((id) => id !== null);
  const shownLine = (line) => ({ rune: line.rune.id, label: line.label, from: line.from, to: line.to, jet: line.jet, isMalus: line.negative, isExo: line.exo });
  const items = many(80 * scale, () => {
    const effects = many(integer(0, 9), () => {
      const rune = pick(base);
      const from = chance(0.1) ? -integer(1, 30) : integer(1, 300);
      return { effectId: chance(0.8) ? rune.effectId : pick([...effectIds, 100, 152, 153]), characteristic: chance(0.9) ? rune.characteristic : pick([0, -1, 999]), from, to: chance(0.3) ? 0 : from + Math.sign(from) * integer(0, 80) };
    });
    const read = many(integer(0, 8), () => {
      const effect = chance(0.8) && effects.length ? pick(effects) : { characteristic: pick(base).characteristic };
      return { characteristic: effect.characteristic, value: integer(chance(0.2) ? -60 : 1, 300) };
    });
    const built = buildLines({ id: 1, effects });
    const applied = applyCapture(built, read);
    const jets = many(3, () => integer(-5, 500));
    return {
      effects,
      read,
      jets,
      built: built.map(shownLine),
      applied: applied.lines.map(shownLine),
      unread: applied.lines.flatMap((line, index) => (applied.unread.has(line.key) ? [index] : [])),
      clamped: applied.lines.map((line) => jets.map((jet) => clampJet(line, jet))),
    };
  });

  return {
    forecasts,
    breakEvens: many(60 * scale, () => [integer(0, 900_000), chance(0.2) ? next() * 200 : integer(1, 900), chance(0.1) ? 0 : integer(1, 2_000_000)]).map(([cost, coefficient, best]) => ({
      cost,
      coefficient,
      best,
      expected: calculateBreakEvenCoefficient(cost, coefficient, best),
    })),
    captures,
    items,
    coefficients: ["100", "87,5", "87.5", "0", "-3", "", "abc", " 12 "].map((text) => ({ text, expected: parseCoefficient(text) })),
  };
}
