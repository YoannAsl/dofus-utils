import { normalizeText } from "@/lib/text";

export interface FmEffect {
  characteristic: number;
  label: string;
  percent: boolean;
}

const FM_EFFECTS: FmEffect[] = [
  { characteristic: 1, label: "PA", percent: false },
  { characteristic: 23, label: "PM", percent: false },
  { characteristic: 19, label: "Portée", percent: false },
  { characteristic: 26, label: "Invocation", percent: false },
  { characteristic: 11, label: "Vitalité", percent: false },
  { characteristic: 12, label: "Sagesse", percent: false },
  { characteristic: 10, label: "Force", percent: false },
  { characteristic: 15, label: "Intelligence", percent: false },
  { characteristic: 13, label: "Chance", percent: false },
  { characteristic: 14, label: "Agilité", percent: false },
  { characteristic: 25, label: "Puissance", percent: false },
  { characteristic: 18, label: "Critique", percent: true },
  { characteristic: 16, label: "Dommage", percent: false },
  { characteristic: 49, label: "Soin", percent: false },
  { characteristic: 40, label: "Pod", percent: false },
  { characteristic: 44, label: "Initiative", percent: false },
  { characteristic: 48, label: "Prospection", percent: false },
  { characteristic: 27, label: "Esquive PA", percent: false },
  { characteristic: 28, label: "Esquive PM", percent: false },
  { characteristic: 82, label: "Retrait PA", percent: false },
  { characteristic: 83, label: "Retrait PM", percent: false },
  { characteristic: 78, label: "Fuite", percent: false },
  { characteristic: 79, label: "Tacle", percent: false },
  { characteristic: 50, label: "Dommages Renvoyés", percent: false },
  { characteristic: 70, label: "Dommage Pièges", percent: false },
  { characteristic: 69, label: "Puissance Pièges", percent: false },
  { characteristic: 84, label: "Dommage Poussée", percent: false },
  { characteristic: 85, label: "Résistance Poussée", percent: false },
  { characteristic: 86, label: "Dommage Critique", percent: false },
  { characteristic: 87, label: "Résistance Critiques", percent: false },
  { characteristic: 88, label: "Dommage Terre", percent: false },
  { characteristic: 89, label: "Dommage Feu", percent: false },
  { characteristic: 90, label: "Dommage Eau", percent: false },
  { characteristic: 91, label: "Dommage Air", percent: false },
  { characteristic: 92, label: "Dommage Neutre", percent: false },
  { characteristic: 54, label: "Résistance Terre", percent: false },
  { characteristic: 55, label: "Résistance Feu", percent: false },
  { characteristic: 56, label: "Résistance Eau", percent: false },
  { characteristic: 57, label: "Résistance Air", percent: false },
  { characteristic: 58, label: "Résistance Neutre", percent: false },
  { characteristic: 33, label: "Résistance Terre", percent: true },
  { characteristic: 34, label: "Résistance Feu", percent: true },
  { characteristic: 35, label: "Résistance Eau", percent: true },
  { characteristic: 36, label: "Résistance Air", percent: true },
  { characteristic: 37, label: "Résistance Neutre", percent: true },
  { characteristic: 125, label: "Dommages mêlée", percent: true },
  { characteristic: 124, label: "Résistance mêlée", percent: true },
  { characteristic: 120, label: "Dommages distance", percent: true },
  { characteristic: 121, label: "Résistance distance", percent: true },
  { characteristic: 122, label: "Dommages d'armes", percent: true },
  { characteristic: 123, label: "Dommages aux sorts", percent: true },
];

function labelKey(label: string) {
  return normalizeText(label)
    .replace(/[^a-z ]+/g, " ")
    .split(/\s+/)
    .filter((word) => word && word !== "aux" && word !== "d")
    .map((word) => word.replace(/s$/, ""))
    .join(" ");
}

export function editDistance(a: string, b: string) {
  const row = Array.from({ length: b.length + 1 }, (_, i) => i);
  for (let i = 1; i <= a.length; i++) {
    let previous = row[0]!;
    row[0] = i;
    for (let j = 1; j <= b.length; j++) {
      const current = row[j]!;
      row[j] = Math.min(row[j]! + 1, row[j - 1]! + 1, previous + (a[i - 1] === b[j - 1] ? 0 : 1));
      previous = current;
    }
  }
  return row[b.length]!;
}

const EFFECT_KEYS = FM_EFFECTS.map((effect) => ({ effect, key: labelKey(effect.label) }));

export function matchEffect(label: string, percent: boolean): FmEffect | null {
  const key = labelKey(label);
  if (!key) return null;
  let best: { effect: FmEffect; score: number } | null = null;
  for (const candidate of EFFECT_KEYS) {
    const distance = editDistance(key, candidate.key) / Math.max(key.length, candidate.key.length);
    const score = distance + (candidate.effect.percent === percent ? 0 : 0.2);
    if (!best || score < best.score) best = { effect: candidate.effect, score };
  }
  return best && best.score <= 0.25 ? best.effect : null;
}

export interface ReadRow {
  min: number | null;
  max: number | null;
  value: number | null;
  percent: boolean;
  label: string;
  text: string;
  stock?: (number | null)[];
}

export interface FmReading {
  item: string;
  reliquat: number | null;
  rows: ReadRow[];
  settled?: boolean;
}
