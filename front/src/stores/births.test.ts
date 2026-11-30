import { afterEach, describe, expect, it, vi } from "vitest";
import type { Pairing, StablePlan } from "@/lib/mounts/planner";
import { setBirthWatch, useBirthStore } from "@/stores/births";
import { useStableStore } from "@/stores/stable";

vi.mock("sonner", () => ({ toast: { success() {}, info() {}, error() {}, warning() {} } }));

const pairing = (pair: [string, string]): Pairing => ({ pair, potion: null, final: false, target: "roux" });
const card = { child: "Roux", generation: 3, left_parent: "Pourpre et Orchidee", right_parent: "Pourpre et Ébéne", father: "right" as const, litter: "L1" };

function watch(events: object[]) {
  const copied: string[] = [];
  let served = false;
  vi.stubGlobal("fetch", (url: string, init?: RequestInit) => {
    if (url === "/api/clipboard") {
      copied.push(JSON.parse(String(init!.body)).text);
      return Promise.resolve(new Response("{}"));
    }
    if (served) return new Promise((_, reject) => init?.signal?.addEventListener("abort", () => reject(new Error("aborted"))));
    served = true;
    return Promise.resolve(new Response(JSON.stringify({ cursor: "1", status: "watching", events })));
  });
  setBirthWatch(true, "volkorne");
  return copied;
}

afterEach(() => {
  setBirthWatch(false, "volkorne");
  vi.unstubAllGlobals();
});

describe("birth watch", () => {
  it("keeps identical twins on their own pairing and hands out their shared name twice", async () => {
    const same = pairing(["MEBPOEBEBPOPO", "FORPOORORPOPO"]);
    const plan = { family: "volkorne", pairings: [same, same] } as StablePlan;
    const families = useStableStore.getState().families;
    useStableStore.setState({ families: { ...families, volkorne: { ...families.volkorne, plan, done: [] } } });

    const name = "FROROEBPOORPO";
    const copied = watch([
      { type: "birth", ...card, sex: "F", card: "a" },
      { type: "birth", ...card, sex: "F", card: "b" },
      { type: "paste", text: name },
      { type: "paste", text: name },
    ]);
    await vi.waitFor(() => expect(copied).toHaveLength(4));

    expect(useStableStore.getState().families.volkorne.done).toEqual([0]);
    expect(copied).toEqual(["MEBPOEBEBPOPO", name, name, "MEBPOEBEBPOPO"]);
    expect(useBirthStore.getState().queued).toEqual({ role: "male", name: "MEBPOEBEBPOPO", pairingIndex: 1 });
  });
});
