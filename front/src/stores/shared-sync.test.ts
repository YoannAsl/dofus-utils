import { beforeEach, describe, expect, test, vi } from "vitest";
import type { SharedChange, SharedData, SharedWork } from "@/lib/shared-data";
import { applyChanges, countEntries, countWork } from "@/lib/shared-data";

const RUNE = "1519";
const toast = Object.assign(vi.fn(), { success: vi.fn(), error: vi.fn(), warning: vi.fn() });
vi.mock("sonner", () => ({ toast }));

function shatter(id: string, price: number | null = null) {
  return { id, date: "2026-12-01T10:00:00.000Z", itemId: 44, itemName: "Épée", iconId: null, level: 10, quantity: 1, unitCost: 5, coefficient: null, runes: [{ id: RUNE, quantity: 2, price }] };
}

function memoryStorage() {
  const values = new Map<string, string>();
  return {
    values,
    getItem: (key: string) => values.get(key) ?? null,
    setItem: (key: string, value: string) => void values.set(key, value),
  };
}

class FakeServer {
  data: SharedData = { prices: {}, coefficients: {}, shatters: [], trades: [] };
  revision = 1;
  reason: string | null = null;
  mergeState: "merged" | "confirm" | "already" = "merged";
  requests: string[] = [];
  changes: SharedChange[] = [];
  merges: { browser: string; confirmed: boolean; part: string; data: SharedData }[] = [];
  beforeAnswer = async () => {};
  loseNextAnswer = false;
  skipped = 0;
  keptStables: string[] = [];

  fetch = async (url: string, init: RequestInit) => {
    const path = url.split("?")[0]!;
    this.requests.push(`${init.method} ${path}`);
    if (this.reason === "down") throw new TypeError("network");
    if (this.reason) return Response.json({ available: false, reason: this.reason }, { status: init.method === "GET" ? 200 : 503 });
    const answer = this.answer(path, url, init.body ? JSON.parse(String(init.body)) : null);
    await this.beforeAnswer();
    if (this.loseNextAnswer) {
      this.loseNextAnswer = false;
      throw new TypeError("network");
    }
    return Response.json(answer);
  };

  edit(changes: SharedChange[]) {
    this.data = applyChanges(this.data, changes);
    this.revision++;
  }

  private answer(path: string, url: string, body: unknown) {
    if (path === "/api/data/merge") {
      const request = body as (typeof this.merges)[number];
      this.merges.push(request);
      if (request.part === "work") {
        const { crafts, sessions, stables } = request.data as unknown as SharedWork;
        this.edit([
          ...crafts.map((entry): SharedChange => ({ kind: "craft", entry })),
          ...sessions.map((entry): SharedChange => ({ kind: "session", entry })),
          ...Object.entries(stables).flatMap(([family, stable]) =>
            this.keptStables.includes(family) ? [] : Object.entries(stable).map(([field, value]) => ({ kind: "stable", family, field, value }) as SharedChange),
          ),
        ]);
        return { state: "merged", added: countWork({ crafts, sessions, stables }), skipped: 0, kept: this.keptStables };
      }
      const state = request.confirmed ? "merged" : this.mergeState;
      if (state === "merged") {
        this.edit([
          ...Object.entries(request.data.prices).map(([id, price]): SharedChange => ({ kind: "price", id, price, at: "", onlyIfMissing: true })),
          ...request.data.shatters.map((entry): SharedChange => ({ kind: "shatter", entry })),
        ]);
        this.mergeState = "already";
      }
      return { state, added: countEntries(request.data), skipped: this.skipped };
    }
    if (body) {
      const { changes } = body as { changes: SharedChange[] };
      this.changes.push(...changes);
      this.edit(changes);
      return { rejected: [] };
    }
    const isCurrent = url.endsWith(`after=${this.revision}`);
    return { available: true, revision: String(this.revision), ...(isCurrent ? {} : { data: this.data }) };
  }
}

let server: FakeServer;
let storage: ReturnType<typeof memoryStorage>;
const page = { hidden: false, addEventListener: () => {}, removeEventListener: () => {} };

async function openPage() {
  vi.resetModules();
  const [sync, prices, brisage, crafts, forge, stable] = await Promise.all([
    import("@/stores/shared-sync"),
    import("@/stores/prices"),
    import("@/stores/brisage"),
    import("@/stores/craft-list"),
    import("@/stores/smithmagic-log"),
    import("@/stores/stable"),
  ]);
  return { ...sync, ...prices, ...brisage, ...crafts, ...forge, ...stable };
}

beforeEach(() => {
  server = new FakeServer();
  storage = memoryStorage();
  page.hidden = false;
  vi.clearAllMocks();
  vi.stubGlobal("fetch", (url: string, init: RequestInit) => server.fetch(url, init));
  vi.stubGlobal("localStorage", storage);
  vi.stubGlobal("document", page);
  vi.stubGlobal("navigator", {});
});

describe("without a shared database", () => {
  test("keeps working on this browser's storage", async () => {
    server.reason = "missing";
    const app = await openPage();
    await app.sync();
    app.setPrice(289, 40);

    expect(app.useSharedStore.getState()).toEqual({ linked: false, problem: "missing" });
    expect(storage.values.get("dofus-fm-item-prices-v1")).toBe('{"289":40}');
    expect((await openPage()).getPrice(289)).toBe(40);
  });
});

describe("first connection", () => {
  beforeEach(() => {
    storage.setItem("dofus-fm-item-prices-v1", '{"289":40,"44":7}');
    storage.setItem("dofus-brisage-log-v1", JSON.stringify([shatter("a")]));
    server.data.prices = { "289": 1234 };
  });

  test("shares this browser's data once and leaves its copy untouched", async () => {
    const before = new Map(storage.values);
    const app = await openPage();
    await app.sync();
    app.setPrice(44, 8);
    await app.sync();
    await (await openPage()).sync();

    expect(server.merges).toHaveLength(1);
    expect(server.data.prices).toEqual({ "289": 1234, "44": 8 });
    expect(app.getPrice(289)).toBe(1234);
    for (const [key, value] of before) expect(storage.values.get(key)).toBe(value);
  });

  test("says when some of this browser's data was refused", async () => {
    server.skipped = 2;
    await (await openPage()).sync();

    expect(toast.warning).toHaveBeenCalledOnce();
    expect(toast.warning.mock.calls[0]![0]).toContain("2 données");
  });

  test("a price typed while merging, or after a lost answer, reaches the database", async () => {
    const app = await openPage();
    server.loseNextAnswer = false;
    server.beforeAnswer = async () => {
      if (server.merges.length !== 1) return;
      server.beforeAnswer = async () => {};
      app.setPrice(44, 9);
      server.loseNextAnswer = true;
    };
    await app.sync();
    expect(app.useSharedStore.getState()).toEqual({ linked: false, problem: "server" });
    app.setPrice(45, 10);
    await app.sync();

    expect(new Set(server.merges.map((merge) => merge.browser)).size).toBe(1);
    expect(server.data.prices).toEqual({ "289": 1234, "44": 9, "45": 10 });
  });

  test("another browser is asked before its data is added", async () => {
    server.mergeState = "confirm";
    const app = await openPage();
    await app.sync();
    expect(app.getPrice(44)).toBeNull();
    expect(app.getPrice(289)).toBe(1234);

    const offer = toast.mock.calls[0]![1];
    offer.action.onClick();
    await vi.waitFor(() => expect(app.getPrice(44)).toBe(7));
    expect(server.merges.map((merge) => merge.confirmed)).toEqual([false, true]);
  });
});

describe("once linked", () => {
  test("a stale page only sends the entry it changes", async () => {
    server.data.prices = { "1": 10, "2": 20 };
    const app = await openPage();
    await app.sync();
    server.edit([{ kind: "price", id: "1", price: 99, at: "" }, { kind: "shatter", entry: shatter("new", 3) }]);
    app.setPrice(2, 21);
    app.saveEntries([shatter("mine", 3), ...app.useBrisageStore.getState().entries]);
    await app.sync();

    expect(server.changes.map((change) => change.kind)).toEqual(["price", "shatter"]);
    expect(app.getPrice(1)).toBe(99);
    expect(app.useBrisageStore.getState().entries.map((entry) => entry.id).sort()).toEqual(["mine", "new"]);
  });

  test("changes made while the server is down survive a reload and are sent later", async () => {
    server.data.prices = { "1": 10 };
    await (await openPage()).sync();
    server.reason = "down";
    const app = await openPage();
    app.setPrice(1, 11);
    app.setPrice(1, 12);
    await app.sync();
    expect(app.useSharedStore.getState()).toEqual({ linked: true, problem: "server" });

    const reopened = await openPage();
    expect(reopened.getPrice(1)).toBe(12);
    server.reason = null;
    await reopened.sync();
    expect(server.changes).toMatchObject([{ kind: "price", id: "1", price: 12 }]);
    expect(server.data.prices).toEqual({ "1": 12 });
  });

  test("an answer that arrives after a new edit does not undo it", async () => {
    const app = await openPage();
    await app.sync();
    server.edit([{ kind: "price", id: "1", price: 5, at: "" }]);
    server.beforeAnswer = async () => {
      server.beforeAnswer = async () => {};
      app.setPrice(1, 6);
    };
    await app.sync();
    expect(app.getPrice(1)).toBe(6);
    await app.sync();
    expect(server.data.prices).toEqual({ "1": 6 });
  });

  test("a rune price fills old shatters without rewriting them", async () => {
    server.data.shatters = [shatter("a")];
    const app = await openPage();
    await app.sync();
    server.edit([{ kind: "price", id: RUNE, price: 30, at: "" }]);
    await app.sync();
    await app.sync();

    expect(server.changes).toEqual([{ kind: "shatter-prices", id: "a", prices: { [RUNE]: 30 } }]);
    expect(app.useBrisageStore.getState().entries[0]!.runes[0]!.price).toBe(30);
  });

  test("a hidden page sends its changes but does not read", async () => {
    const app = await openPage();
    await app.sync();
    page.hidden = true;
    server.requests = [];
    await app.sync();
    expect(server.requests).toEqual([]);
    app.setPrice(1, 6);
    await app.sync();
    expect(server.requests).toEqual(["POST /api/data"]);
  });
});

describe("craft list, smithmagic sessions and stables", () => {
  const session = { id: "s1", startedAt: "2026-12-01T10:00:00.000Z", readName: "EPEE", item: null, runes: [{ runeId: Number(RUNE), count: 2 }], frozenPrices: {} };
  const crafts = () => server.data.work!.crafts.map(({ name, quantity, group }) => [name, quantity, group ?? ""]);

  beforeEach(() => {
    storage.setItem("dofus-craft-list-v1", JSON.stringify([{ key: "k1", id: 1, name: "Gelano", quantity: 3 }, { key: "k2", id: 2, name: "Dora", quantity: 1, group: "Mode" }]));
    storage.setItem("dofus-fm-sessions-v1", JSON.stringify([session]));
    storage.setItem("dofus-elevage", JSON.stringify({ muldo: { draft: "MPOPOSAUVSAUV", mode: "success", obtained: ["1_2"] } }));
  });

  test("stay in this browser while the database has no room for them", async () => {
    const app = await openPage();
    await app.sync();
    app.setCraftQuantity("k1", 4);
    await app.sync();

    expect(app.useSharedStore.getState()).toEqual({ linked: true, problem: null });
    expect(server.changes).toEqual([]);
    expect(JSON.parse(storage.values.get("dofus-craft-list-v1")!)[0].quantity).toBe(4);
  });

  test("are shared once the database can hold them, and the old copy is left alone", async () => {
    const app = await openPage();
    await app.sync();
    server.data.work = { crafts: [], sessions: [], stables: {} };
    server.revision++;
    const before = storage.values.get("dofus-craft-list-v1");
    await app.sync();
    expect(crafts()).toEqual([["Gelano", 3, ""], ["Dora", 1, "Mode"]]);
    expect(server.data.work.sessions).toEqual([session]);
    expect(server.data.work.stables.muldo).toMatchObject({ draft: "MPOPOSAUVSAUV", mode: "success", obtained: ["1_2"] });

    app.splitCraftLine("k1");
    app.setObtained("muldo", ["3_4"], true);
    app.deleteSession("s1");
    await app.sync();
    expect(crafts()).toEqual([["Gelano", 2, ""], ["Gelano", 1, ""], ["Dora", 1, "Mode"]]);
    expect(server.data.work.stables.muldo!.obtained).toEqual(["1_2", "3_4"]);
    expect(server.data.work.sessions).toEqual([]);
    expect(storage.values.get("dofus-craft-list-v1")).toBe(before);
    expect(server.merges.filter((merge) => merge.part === "work")).toHaveLength(1);
  });

  test("follow what the Windows app changes, also after a reload without the server", async () => {
    server.data.work = { crafts: [], sessions: [], stables: {} };
    const app = await openPage();
    await app.sync();
    server.edit([
      { kind: "craft-deleted", id: "k1" },
      { kind: "session", entry: { ...session, runes: [{ runeId: Number(RUNE), count: 9 }] } },
      { kind: "stable", family: "volkorne", field: "draft", value: "FAMAM" },
    ]);
    await app.sync();
    server.reason = "down";
    const reopened = await openPage();

    for (const page of [app, reopened]) {
      expect(page.useCraftListStore.getState().entries.map((entry) => entry.key)).toEqual(["k2"]);
      expect(page.useSmithmagicLogStore.getState().sessions[0]!.runes[0]!.count).toBe(9);
      expect(page.useStableStore.getState().families.volkorne.draft).toBe("FAMAM");
    }
  });

  test("a stable that differs from the shared one is kept aside and can still be used", async () => {
    server.data.work = { crafts: [], sessions: [], stables: { muldo: { draft: "FOROR", plan: null, done: [], mode: "genetons", avoidObtained: true, obtained: [] } } };
    server.keptStables = ["muldo"];
    const app = await openPage();
    await app.sync();
    expect(app.useStableStore.getState().families.muldo.draft).toBe("FOROR");

    const offer = toast.mock.calls.find(([text]) => text.includes("muldo"))![1];
    offer.action.onClick();
    await app.sync();
    expect(app.useStableStore.getState().families.muldo.draft).toBe("MPOPOSAUVSAUV");
  });
});
