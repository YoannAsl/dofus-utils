import { describe, expect, it } from "vitest";
import { nextSort, sortRows } from "./table-sort";

const rows = [
  { name: "épée", value: 3 },
  { name: "Anneau", value: null },
  { name: "bottes", value: -2 },
  { name: "Cape", value: 3 },
];
const read = (row: (typeof rows)[number], key: "name" | "value") => row[key];

describe("sortRows", () => {
  it("sorts text without regard to case or accents", () => {
    expect(sortRows(rows, { key: "name", direction: "asc" }, read).map((row) => row.name)).toEqual(["Anneau", "bottes", "Cape", "épée"]);
    expect(sortRows(rows, { key: "name", direction: "desc" }, read).map((row) => row.name)).toEqual(["épée", "Cape", "bottes", "Anneau"]);
  });

  it("keeps missing values last in both directions and ties in their original order", () => {
    expect(sortRows(rows, { key: "value", direction: "asc" }, read).map((row) => row.name)).toEqual(["bottes", "épée", "Cape", "Anneau"]);
    expect(sortRows(rows, { key: "value", direction: "desc" }, read).map((row) => row.name)).toEqual(["épée", "Cape", "bottes", "Anneau"]);
  });

  it("leaves the order alone without a sort", () => {
    expect(sortRows(rows, null, read)).toEqual(rows);
  });
});

describe("nextSort", () => {
  it("starts ascending on a new column and flips on the same one", () => {
    expect(nextSort(null, "name")).toEqual({ key: "name", direction: "asc" });
    expect(nextSort({ key: "name", direction: "asc" }, "name")).toEqual({ key: "name", direction: "desc" });
    expect(nextSort({ key: "name", direction: "desc" }, "name")).toEqual({ key: "name", direction: "asc" });
    expect(nextSort({ key: "name", direction: "desc" }, "value")).toEqual({ key: "value", direction: "asc" });
  });
});
