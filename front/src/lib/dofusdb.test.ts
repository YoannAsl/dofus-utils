import { afterEach, describe, expect, it, vi } from "vitest";
import { findMarketOcrItems, misreadPattern } from "@/lib/dofusdb";

describe("findMarketOcrItems", () => {
  it("matches a fuel whose name was truncated mid-phrase", async () => {
    const items = await findMarketOcrItems("Gigantesque Philtre d'Expérience de");
    expect(items.map((item) => item.id)).toEqual([33404]);
  });

  it("prefers the exact fuel over longer names sharing its prefix", async () => {
    const items = await findMarketOcrItems("Gigantesque Philtre d'Amour");
    expect(items.map((item) => item.id)).toEqual([33401]);
  });

  it("lists every fuel sharing an ambiguous prefix", async () => {
    const items = await findMarketOcrItems("Gigantesque Philtre de");
    expect(items.map((item) => item.id).sort()).toEqual([33399, 33400, 33403]);
  });

  it("reads a word-initial C or G as the Œ that Windows OCR misses", () => {
    const name = new RegExp(`^${misreadPattern("Cil de verre")}$`);
    expect(name.test("oeil-de-verre")).toBe(true);
    expect(name.test("œil de verre")).toBe(true);
    expect(new RegExp(`^${misreadPattern("Gil")}$`).test("oeil")).toBe(true);
    expect(new RegExp(`^${misreadPattern("Cape de verre")}$`).test("cape-de-verre")).toBe(true);
  });

  describe("against DofusDB", () => {
    const slugs = new Map([
      [26037, "masque cauchemardesque de l'eternel conflit"],
      [32256, "ame glacee du chevalier de glace"],
    ]);

    function stubDofusDb() {
      const fetchMock = vi.fn(async (input: URL | RequestInfo) => {
        const pattern = new URL(String(input)).searchParams.get("slug.fr[$regex]") ?? "";
        const data = [...slugs].filter(([, slug]) => new RegExp(pattern).test(slug)).map(([id]) => ({ id }));
        return new Response(JSON.stringify({ data, total: data.length }));
      });
      vi.stubGlobal("fetch", fetchMock);
      return fetchMock;
    }

    afterEach(() => vi.unstubAllGlobals());

    it("matches a name the game cut with an ellipsis", async () => {
      stubDofusDb();
      expect((await findMarketOcrItems("Masque cauchemardesque de l'Éternel Co...")).map((item) => item.id)).toEqual([26037]);
      expect((await findMarketOcrItems("Masque cauchemardesque de l'Éternel Cq…")).map((item) => item.id)).toEqual([26037]);
    });

    it("matches a name whose end the OCR dropped", async () => {
      stubDofusDb();
      expect((await findMarketOcrItems("Masque cauchemardesque de l'Éternel")).map((item) => item.id)).toEqual([26037]);
    });

    it("reads rn as the m Windows OCR splits", async () => {
      stubDofusDb();
      expect((await findMarketOcrItems("Arne glacée du Chevalier de Glace")).map((item) => item.id)).toEqual([32256]);
    });
  });
});
