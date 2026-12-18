import type { OcrLine } from "@/lib/ocr-text";
import { matchEffect } from "@/lib/smithmagic";

export interface ReadEffect {
  characteristic: number;
  value: number;
  percent: boolean;
}

export interface ItemCapture {
  name: string;
  level: number | null;
  effects: ReadEffect[];
}

const DIGIT = String.raw`[\dIlO|oSB]`;
const EFFECT_LINE = new RegExp(String.raw`^([+\-−–]?)\s*(${DIGIT}{1,3}(?:[\s\u00a0\u202f]\d{3})+|${DIGIT}+)\s*(%?)\s+(\D.*)$`, "u");
const ICON = /^\S{1,2}\s+/u;
const RANGE = /[[(]?\s*[-−–]?\d.*$/u;
const DIGIT_FIXES: Record<string, string> = { I: "1", l: "1", "|": "1", O: "0", o: "0", S: "5", B: "8" };
const LEVEL = /\bniv(?:eau|\.)?\s*:?\s*(\d{1,3})\b/iu;
const MIN_NAME_LETTERS = 3;

function parseEffect(text: string): ReadEffect | null {
  const match = EFFECT_LINE.exec(text);
  if (!match) return null;
  const [, sign, digits, percent, label] = match;
  const effect = matchEffect(label!.replace(RANGE, ""), percent === "%");
  if (!effect) return null;
  const value = Number(digits!.replace(/./gu, (char) => DIGIT_FIXES[char] ?? char).replace(/\D/g, ""));
  return { characteristic: effect.characteristic, value: sign && sign !== "+" ? -value : value, percent: effect.percent };
}

function readEffect(text: string): ReadEffect | null {
  const line = text.trim();
  return parseEffect(line) ?? (ICON.test(line) ? parseEffect(line.replace(ICON, "")) : null);
}

function readName(text: string) {
  const name = text.replace(LEVEL, "").replace(/[\s\-–—·|]+$/u, "").trim();
  return (name.match(/\p{L}/gu)?.length ?? 0) >= MIN_NAME_LETTERS ? name : "";
}

export function readItemCapture(lines: OcrLine[]): ItemCapture {
  let name = "";
  let level: number | null = null;
  const effects: ReadEffect[] = [];
  for (const { text } of lines) {
    const effect = readEffect(text);
    if (effect) {
      const duplicate = effects.some((known) => known.characteristic === effect.characteristic && Math.sign(known.value) === Math.sign(effect.value));
      if (!duplicate) effects.push(effect);
      continue;
    }
    const levelMatch = LEVEL.exec(text);
    if (levelMatch && level === null) level = Number(levelMatch[1]);
    if (!name && !effects.length) name = readName(text);
  }
  return { name, level, effects };
}
