import { describe, expect, test } from "vitest";
import { matchEffect } from "@/lib/smithmagic";

describe("matchEffect", () => {
  test("reads the labels the game shows", () => {
    expect(matchEffect("Vitalité", false)?.characteristic).toBe(11);
    expect(matchEffect("Critique", true)?.characteristic).toBe(18);
    expect(matchEffect("Dommages Critiques", false)?.characteristic).toBe(86);
    expect(matchEffect("Dommage Feu", false)?.characteristic).toBe(89);
    expect(matchEffect("Invocations", false)?.characteristic).toBe(26);
  });

  test("tells percent resistances from fixed ones", () => {
    expect(matchEffect("Résistance Eau", true)?.characteristic).toBe(35);
    expect(matchEffect("Résistances Terre", false)?.characteristic).toBe(54);
  });

  test("tolerates small misreads and rejects noise", () => {
    expect(matchEffect("Vitollté", false)?.characteristic).toBe(11);
    expect(matchEffect("Saaesse", false)?.characteristic).toBe(12);
    expect(matchEffect("reliquat", false)).toBeNull();
  });
});
