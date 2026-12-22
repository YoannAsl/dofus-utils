import { mkdirSync, writeFileSync } from "node:fs";
import path from "node:path";
import { close, seeded } from "./site.mjs";
import { breeding } from "./breeding.mjs";
import { crafts } from "./crafts.mjs";
import { smithmagic } from "./smithmagic.mjs";
import { shatter } from "./shatter.mjs";
import { tracking } from "./tracking.mjs";

const AREAS = { tracking, shatter, crafts, smithmagic, breeding };

const [scale = "1", folder = path.resolve(import.meta.dirname, "../tests/AtelierDofus.Tests/Fixtures/parity"), seed = "1"] = process.argv.slice(2);
mkdirSync(folder, { recursive: true });
for (const [name, generate] of Object.entries(AREAS)) {
  const cases = await generate(seeded(Number(seed)), Number(scale));
  const groups = Object.entries(cases).map(([group, rows]) => `${JSON.stringify(group)}: [\n${rows.map((row) => JSON.stringify(row)).join(",\n")}\n]`);
  writeFileSync(path.join(folder, `${name}.json`), `{\n${groups.join(",\n")}\n}\n`);
}
await close();
