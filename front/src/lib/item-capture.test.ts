import { describe, expect, it } from "vitest";
import { readItemCapture } from "@/lib/item-capture";

const lines = (...texts: string[]) => texts.map((text) => ({ text, words: [] }));

describe("item capture", () => {
  it("reads the name, the level and each rolled characteristic", () => {
    const capture = readItemCapture(
      lines("Gelano", "Anneau - Niv. 60", "+30 Vitalité", "+1 PM", "7% Critique", "-20 Résistance Feu", "8% Résistance Air", "Conditions"),
    );
    expect(capture).toEqual({
      name: "Gelano",
      level: 60,
      effects: [
        { characteristic: 11, value: 30, percent: false },
        { characteristic: 23, value: 1, percent: false },
        { characteristic: 18, value: 7, percent: true },
        { characteristic: 55, value: -20, percent: false },
        { characteristic: 36, value: 8, percent: true },
      ],
    });
  });

  it("reads grouped thousands and the minus signs OCR returns", () => {
    const { effects } = readItemCapture(lines("Bottes Lunaires", "1 000 Initiative", "−5 Sagesse"));
    expect(effects).toEqual([
      { characteristic: 44, value: 1000, percent: false },
      { characteristic: 12, value: -5, percent: false },
    ]);
  });

  it("keeps the name when the level sits on the same line and ignores unknown lines", () => {
    const capture = readItemCapture(lines("Cape du Bouftou Niv. 10", "Échangeable", "12 Force", "Pièce de la panoplie"));
    expect(capture.name).toBe("Cape du Bouftou");
    expect(capture.level).toBe(10);
    expect(capture.effects).toEqual([{ characteristic: 10, value: 12, percent: false }]);
  });

  it("reads a game tooltip through the icons, ranges and digit lookalikes the OCR returns", () => {
    const tripled = ["Cape Ovri", "Cape", "Niveau 200", "Panoplie du Bonimenteur", "E F FETS", "1% Dommages distance", "355 Vitalité [351 d 400]", "56 Force [41 d 60]", "0 45 Chance [41 d 60]", "0 34 Sagesse [31 d 50]", "4% Critique [4 d 5]", "13 Dommages Neutre [12 d 16]", "15 Dommages Terre [12 d 16]", "0 13 Dommages Eau [12 d 16]", "305 Initiative [301 d 400]", "@ 8% Résistance Neutre [7 d 10]", "@ 10 Résistances Feu [16 d 20]", "•B -13 Tacle [-15 d -11]"];
    const doubled = ["Cape Ovri", "Cape", "Niveau 200", "Panoplie du Bonimenteur", "EFFETS", "1% Dommages distance", "355 Vitalité [351 400]", "56 Force [41 d 60]", "0 45 Chance [41 d 60]", "0 34 Sagesse [31 50]", "critique [4 5]", "e 13 Dommages Neutre [12 d 16]", "15 Dommages Terre [12 d 16]", "0 13 Dommages Eau [12 d 16]", "305 Initiative [301 d 400]", "8% Résistance Neutre [7 10]", "@ IO Résistances Feu [16 d 20]", "-13 Tacle [-15 -11]"];
    const capture = readItemCapture(lines(...tripled, ...doubled));
    expect(capture.name).toBe("Cape Ovri");
    expect(capture.level).toBe(200);
    expect(capture.effects.map(({ characteristic, value }) => [characteristic, value])).toEqual([
      [120, 1],
      [11, 355],
      [10, 56],
      [13, 45],
      [12, 34],
      [18, 4],
      [92, 13],
      [88, 15],
      [90, 13],
      [44, 305],
      [37, 8],
      [55, 10],
      [79, -13],
    ]);
  });

  it("fills a line the first reading missed from the second one", () => {
    const capture = readItemCapture(lines("Cape Ovri", "critique [4 5]", "@ IO Résistances Feu [16 d 20]", "4% Critique [4 d 5]"));
    expect(capture.effects).toEqual([
      { characteristic: 55, value: 10, percent: false },
      { characteristic: 18, value: 4, percent: true },
    ]);
  });
});
