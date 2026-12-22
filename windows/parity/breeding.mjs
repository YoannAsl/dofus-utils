import { birthSessions, fuelCosts } from "./births.mjs";
import { load } from "./site.mjs";
import { misreaderOf } from "./misreadings.mjs";
import { stableMaker } from "./stables.mjs";

export async function breeding(random, scale) {
  const { integer, pick, chance, many } = random;
  const { MOUNT_FAMILY_IDS, getMountFamily, colourLabel, colourType } = await load("lib/mounts/family.ts");
  const { mountName, parseMountName } = await load("lib/mounts/names.ts");
  const { birthOutcomes, offspringChances } = await load("lib/mounts/offspring.ts");
  const { planStable } = await load("lib/mounts/planner.ts");
  const { groupPairings, pairingOrder } = await load("lib/mounts/plan-order.ts");
  const { describeMount } = await load("components/elevage/mount-code.tsx");
  const { stable, nameOf, colour } = stableMaker(random, { getMountFamily, mountName });

  const families = MOUNT_FAMILY_IDS.map(getMountFamily).map((family) => ({
    family: family.id,
    label: family.label,
    colours: family.colours.map(({ id, generation, recipes }) => ({ id, label: colourLabel(family, id), generation, recipes, type: family.typeById.get(id), gameType: colourType(family, id, true) })),
    types: [...family.idByType].map(([type, id]) => ({ type, id })),
    codes: family.baseCodes.map(({ code, name }) => ({ code, id: family.colours.find((entry) => entry.name === name).id })),
  }));

  const plans = many(12 * scale, () => MOUNT_FAMILY_IDS.flatMap((familyId) => ["genetons", "success"].map((mode) => ({ familyId, mode }))))
    .flat()
    .map(({ familyId, mode }) => {
      const family = getMountFamily(familyId);
      const share = pick([0, 0.3, 0.8, 0.97]);
      const bred = family.colours.filter(({ generation }) => generation >= 2);
      const missing = bred.filter(() => !chance(share)).map(({ id }) => id);
      if (!missing.length) missing.push(pick(bred).id);
      const names = [parentName(family), ...stable(familyId)];
      const avoidObtained = chance(0.7);
      const plan = planStable({ family: familyId, mounts: names, mode, missing: mode === "success" ? Object.fromEntries(missing.map((id) => [id, 1])) : {}, avoidObtained });
      const { groups, finalRows } = groupPairings(family, plan.pairings);
      return {
        family: familyId,
        mode,
        missing: mode === "success" ? missing : [],
        avoidObtained,
        names,
        plan,
        groups: groups.map((group) => ({ generation: group.generation, targets: group.targets.map(({ name, count }) => `${count} ${name}`), rows: group.rows.map(({ index }) => index) })),
        finalRows: finalRows.map(({ index }) => index),
        order: pairingOrder(family, plan.pairings),
      };
    });

  function parentName(family) {
    return nameOf(family, colour(family));
  }

  const couples = many(150 * scale, () => {
    const family = getMountFamily(pick(MOUNT_FAMILY_IDS));
    const [first, second] = [colour(family), chance(0.3) ? pick(family.colours.filter(({ generation }) => generation <= 3)) : colour(family)];
    const [father, mother] = [nameOf(family, first, "M"), nameOf(family, chance(0.2) ? first : second, "F")];
    const [male, female] = [parseMountName(father, family), parseMountName(mother, family)];
    return {
      family: family.id,
      father,
      mother,
      descriptions: [describeMount(family, father), describeMount(family, mother)],
      chances: offspringChances(family, male, female),
      outcomes: birthOutcomes(family, male, female),
    };
  });

  const builtNames = many(60 * scale, () => {
    const family = getMountFamily(pick(MOUNT_FAMILY_IDS));
    const [child, first, second] = many(3, () => colour(family).id);
    const [sex, wild] = [pick(["F", "M"]), chance(0.3)];
    return { family: family.id, child, first, second, sex, wild, expected: mountName(family, { colourId: child, sex, parentIds: wild ? [] : [first, second], keepOrder: true }) };
  });

  const { misread, misreadColour, capture, typed } = misreaderOf(random);
  const { repairMountName, readStableCapture } = await load("lib/mounts/stable-ocr.ts");
  const { readStableDraft } = await load("stores/stable.ts");
  const someName = (family) => nameOf(family, colour(family));

  const repairs = many(250 * scale, () => {
    const family = getMountFamily(pick(MOUNT_FAMILY_IDS));
    const read = misread(someName(family));
    return { family: family.id, read, expected: repairMountName(read, family)?.code ?? null };
  });

  const captures = many(25 * scale, () => {
    const family = getMountFamily(pick(MOUNT_FAMILY_IDS));
    const lines = capture(many(integer(1, 9), () => someName(family)));
    return { family: family.id, lines, expected: readStableCapture(lines, family) };
  });

  const drafts = many(60 * scale, () => {
    const family = getMountFamily(pick(MOUNT_FAMILY_IDS));
    const draft = typed(many(integer(0, 8), () => someName(family)));
    return { family: family.id, draft, expected: readStableDraft(draft, family.id) };
  });

  const { births, names } = await birthSessions(random, scale, { stable, misreadColour });
  const fuels = await fuelCosts(random, scale);

  return { families, plans, couples, builtNames, repairs, captures, drafts, births, names, fuels };
}
