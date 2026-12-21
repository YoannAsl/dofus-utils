export function stableMaker({ integer, pick, chance, many }, { getMountFamily, mountName }) {
  const SIZES = [2, 5, 12, 25, 60, 120, 400];

  const parentsOf = (family, colour) => {
    const uses = family.colours.flatMap(({ recipes }) => recipes).filter((recipe) => recipe.includes(colour.id));
    if (colour.recipes.length && chance(0.6)) return pick(colour.recipes);
    if (uses.length && chance(0.8)) return pick(uses);
    if (chance(0.5)) return [colour.id, colour.id];
    return [pick(family.colours).id, pick(family.colours).id];
  };

  const nameOf = (family, colour, sex = pick(["F", "M"])) =>
    mountName(family, { colourId: colour.id, sex, parentIds: chance(colour.generation === 1 ? 0.8 : 0.03) ? [] : chance(0.5) ? parentsOf(family, colour) : [...parentsOf(family, colour)].reverse(), keepOrder: chance(0.8) });

  const colour = (family) => pick(family.colours);

  const stable = (familyId, size = integer(1, pick(SIZES))) => {
    const family = getMountFamily(familyId);
    const highest = integer(1, 10);
    const reachable = family.colours.filter(({ generation }) => generation <= highest);
    const kept = many(integer(1, pick([6, 24, 100])), () => pick(reachable));
    const favourite = pick(["F", "M"]);
    const imbalance = pick([0, 0.2, 0.7]);
    return many(size, () => (chance(0.01) ? pick(["MXXXXSAUVSAUV", "pas un nom", ""]) : nameOf(family, pick(kept), chance(imbalance) ? favourite : pick(["F", "M"]))));
  };

  return { stable, nameOf, colour };
}
