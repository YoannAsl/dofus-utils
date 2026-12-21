import { readFileSync, writeFileSync } from "node:fs";
import path from "node:path";
import { close, load } from "./site.mjs";

const folder = path.resolve(import.meta.dirname, "../src/AtelierDofus.Core/Data");
const save = (file, rows) => writeFileSync(path.join(folder, file), `[\n${rows.map((row) => `  ${JSON.stringify(row)}`).join(",\n")}\n]\n`);

const { EFFECTS } = await load("lib/effects.ts");
save(
  "effects.json",
  Object.entries(EFFECTS).map(([id, effect]) => ({ id: Number(id), ...effect })),
);

const source = readFileSync(path.resolve(import.meta.dirname, "../../front/src/lib/smithmagic.ts"), "utf8");
const { matchEffect } = await load("lib/smithmagic.ts");
save(
  "forge-effects.json",
  [...source.matchAll(/\{ characteristic: \d+, label: "([^"]+)", percent: (true|false) \}/g)].map(([, label, percent]) => matchEffect(label, percent === "true")),
);
await close();
