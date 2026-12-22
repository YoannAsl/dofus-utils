import { createRequire } from "node:module";
import path from "node:path";
import { pathToFileURL } from "node:url";

const front = path.resolve(import.meta.dirname, "../../front");
const { createServer } = await import(pathToFileURL(createRequire(path.join(front, "package.json")).resolve("vite")).href);

const INTERNALS = {
  "shatter-calculator.tsx": ["buildLines", "clampJet", "applyCapture", "parseCoefficient"],
  "items-fm.tsx": ["buildCandidate", "SORTERS"],
  "births.ts": ["handleEvent"],
};
const exposeInternals = {
  name: "expose-internals",
  enforce: "pre",
  transform: (code, id) => {
    const names = INTERNALS[path.basename(id)];
    return names ? `${code}\nexport { ${names.join(", ")} };\n` : null;
  },
};

const server = await createServer({
  root: front,
  configFile: false,
  logLevel: "error",
  appType: "custom",
  plugins: [exposeInternals],
  server: { middlewareMode: true, ws: false, watch: null },
  optimizeDeps: { noDiscovery: true },
  resolve: { alias: { "@": path.join(front, "src") } },
});

export const load = (module) => server.ssrLoadModule(`/src/${module}`);
export const close = () => server.close();

export function seeded(seed) {
  let state = seed >>> 0;
  const next = () => {
    state = (state + 0x6d2b79f5) >>> 0;
    let mixed = Math.imul(state ^ (state >>> 15), state | 1);
    mixed ^= mixed + Math.imul(mixed ^ (mixed >>> 7), mixed | 61);
    return ((mixed ^ (mixed >>> 14)) >>> 0) / 4294967296;
  };
  const integer = (low, high) => low + Math.floor(next() * (high - low + 1));
  const pick = (values) => values[integer(0, values.length - 1)];
  const chance = (share) => next() < share;
  const many = (count, make) => Array.from({ length: count }, (_, index) => make(index));
  return { next, integer, pick, chance, many };
}
