import { load } from "./site.mjs";

const STORED = new Map();
globalThis.localStorage ??= { getItem: (key) => STORED.get(key) ?? null, setItem: (key, value) => STORED.set(key, value), removeItem: (key) => STORED.delete(key) };

const settled = () => new Promise((resolve) => setImmediate(resolve));

export async function birthSessions(random, scale, { stable, misreadColour }) {
  const { integer, pick, chance, many } = random;
  const { MOUNT_FAMILY_IDS, getMountFamily, colourLabel } = await load("lib/mounts/family.ts");
  const { parseMountName } = await load("lib/mounts/names.ts");
  const { offspringChances } = await load("lib/mounts/offspring.ts");
  const { planStable } = await load("lib/mounts/planner.ts");
  const { readBirth } = await load("lib/mounts/birth-reading.ts");
  const { useStableStore, togglePairingDone } = await load("stores/stable.ts");
  const { handleEvent, setBirthWatch, useBirthStore, followCopiedName } = await load("stores/births.ts");
  let lastId = 0;

  const plannedStable = (family) => {
    for (;;) {
      const names = stable(family.id, integer(4, pick([12, 30, 80])));
      try {
        const plan = planStable({ family: family.id, mounts: names, mode: "genetons", missing: {}, avoidObtained: true });
        if (plan.pairings.length || chance(0.2)) return plan;
      } catch {
        continue;
      }
    }
  };

  const onCard = (family, id) => misreadColour(colourLabel(family, id).replace("-", pick([" et ", " et ", "-"])));

  const born = (family, male, female) => {
    const chances = offspringChances(family, male, female);
    const child = pick(chances).colourId;
    const isFatherLeft = chance(0.8);
    const [left, right] = isFatherLeft ? [male, female] : [female, male];
    return {
      child: chance(0.03) ? pick(["", "??", "Niv"]) : onCard(family, child),
      generation: chance(0.8) ? family.byId.get(child).generation : pick([null, integer(0, 10)]),
      left_parent: chance(0.02) ? "" : onCard(family, left.colourId),
      right_parent: onCard(family, right.colourId),
      sex: pick(["M", "F", "M", "F", null]),
      father: chance(0.8) ? (isFatherLeft ? "left" : "right") : pick([null, "left", "right"]),
    };
  };

  const coupleOf = (family, pairings, index) => pairings[index].pair.map((name) => parseMountName(name, family));

  const births = many(60 * scale, () => {
    const family = getMountFamily(pick(MOUNT_FAMILY_IDS));
    const { pairings } = plannedStable(family);
    const couple = pairings.length && chance(0.85) ? coupleOf(family, pairings, integer(0, pairings.length - 1)) : ["M", "F"].map((sex) => parseMountName(`${sex}${pick([...family.idByType.keys()])}SAUVSAUV`, family));
    const birth = born(family, ...couple);
    const done = pairings.map((_, index) => index).filter(() => chance(0.3));
    const active = pairings.length && chance(0.5) ? integer(0, pairings.length - 1) : null;
    return { family: family.id, pairings, birth, done, active, expected: readBirth(family, birth, pairings, new Set(done), active) };
  });

  const names = [];
  for (let count = 12 * scale; count > 0; count -= 1) {
    const family = getMountFamily(pick(MOUNT_FAMILY_IDS));
    const plan = plannedStable(family);
    const { pairings } = plan;
    const ticked = pairings.map((_, index) => index).filter(() => chance(0.1));
    const families = useStableStore.getState().families;
    useStableStore.setState({ families: { ...families, [family.id]: { ...families[family.id], plan, done: [...ticked] } } });
    useBirthStore.setState({ log: [], queued: null });

    const copied = [];
    let isClipboardBusy = false;
    globalThis.fetch = (url, init) => {
      if (url !== "/api/clipboard") return new Promise((_, reject) => init.signal.addEventListener("abort", () => reject(new Error("aborted"))));
      if (isClipboardBusy) return Promise.resolve(new Response(JSON.stringify({ error: "presse-papiers occupé" }), { status: 500 }));
      copied.push(JSON.parse(init.body).text);
      return Promise.resolve(new Response("{}"));
    };
    const state = () => {
      const { queued, log } = useBirthStore.getState();
      return { queued, done: [...useStableStore.getState().families[family.id].done], copied: copied.splice(0), log: log.map(({ reading, error, copied }) => ({ reading, error, copied })) };
    };

    setBirthWatch(true, family.id);
    await settled();
    const steps = [{ op: "start", expected: state() }];
    const byHand = new Set();
    let unread = null;
    const play = async (step) => {
      isClipboardBusy = Boolean(step.busy);
      const { queued } = useBirthStore.getState();
      if (step.op === "birth") await handleEvent({ type: "birth", ...step.birth });
      else if (step.op === "paste") await handleEvent({ type: "paste", text: step.text });
      else if (step.op === "copy") followCopiedName(family.id, step.name, step.role ? { pairingIndex: step.pairing, role: step.role } : undefined);
      else if (step.op === "tick") togglePairingDone(family.id, step.pairing);
      else await handleEvent({ type: step.op });
      steps.push({ ...step, before: queued?.name, expected: state() });
    };

    for (let moves = integer(5, 40); moves > 0; moves -= 1) {
      const { queued } = useBirthStore.getState();
      const { done } = useStableStore.getState().families[family.id];
      const kind = pick(["paste", "paste", "paste", "birth", "birth", "next", "previous", "copy", "tick"]);
      if (kind === "paste") await play({ op: "paste", text: queued && chance(0.9) ? queued.name : "MPOPOSAUVSAUV" });
      else if (kind === "next" || kind === "previous") await play({ op: kind, busy: chance(0.1) });
      else if (!pairings.length) continue;
      else if (kind === "tick") {
        const pairing = integer(0, pairings.length - 1);
        if (done.includes(pairing) && !byHand.has(pairing)) continue;
        byHand.has(pairing) ? byHand.delete(pairing) : byHand.add(pairing);
        await play({ op: "tick", pairing, isDone: !done.includes(pairing) });
      } else if (kind === "copy") {
        const pairing = integer(0, pairings.length - 1);
        const role = pick(["male", "female"]);
        const name = pairings[pairing].pair[role === "male" ? 0 : 1];
        const hasSlot = chance(0.6);
        if (name === queued?.name && (!hasSlot || done.includes(pairing))) continue;
        await play(hasSlot ? { op: "copy", name, pairing, role } : { op: "copy", name });
      } else if (unread && chance(0.7)) {
        const again = { ...unread, sex: pick(["M", "F"]) };
        unread = null;
        await play({ op: "birth", birth: again });
      } else {
        const open = pairings.map((_, index) => index).filter((index) => !done.includes(index));
        const index = queued?.pairingIndex ?? (open.length ? pick(open) : integer(0, pairings.length - 1));
        const couple = coupleOf(family, pairings, chance(0.8) ? index : integer(0, pairings.length - 1));
        const litter = String((lastId += 1));
        const birth = { ...born(family, ...couple), card: String((lastId += 1)), litter };
        await play({ op: "birth", birth, busy: chance(0.05) });
        if (!birth.sex) unread = birth;
        if (chance(0.3)) await play({ op: "birth", birth: { ...birth, ...(chance(0.5) ? { child: born(family, ...couple).child } : {}), sex: pick(["M", "F", null]), card: String((lastId += 1)) } });
      }
    }
    setBirthWatch(false, family.id);
    names.push({ family: family.id, plan, ticked, steps });
  }
  return { births, names };
}

export async function fuelCosts({ pick, integer, chance, many }, scale) {
  const { BREEDING_FUELS } = await load("data/breeding.ts");
  const { calculateBreedingCosts } = await load("lib/breeding.ts");
  return many(20 * scale, () => {
    const gauge = pick(Object.keys(BREEDING_FUELS));
    const prices = Object.fromEntries(BREEDING_FUELS[gauge].filter(() => chance(0.8)).map(({ id }) => [id, integer(1, pick([5, 300, 20_000]))]));
    const expected = calculateBreedingCosts(BREEDING_FUELS[gauge], (id) => prices[id] ?? null).map(({ fuel, costs, isBestOfTier }) => ({ id: fuel.id, perTenThousand: costs?.cost ?? null, tier: costs?.fillCost ?? null, isBestOfTier }));
    return { gauge, prices, expected };
  });
}
