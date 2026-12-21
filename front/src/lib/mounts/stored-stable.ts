import type { ObjectiveMode } from "@/lib/mounts/horizon";
import type { StablePlan } from "@/lib/mounts/planner";
import type { MountFamilyId } from "@/lib/mounts/types";

export interface FamilyStable {
  draft: string;
  plan: StablePlan | null;
  done: number[];
  mode: ObjectiveMode;
  avoidObtained: boolean;
  obtained: string[];
}

export type Stables = Record<MountFamilyId, FamilyStable>;

const FAMILY_IDS: MountFamilyId[] = ["dragodinde", "muldo", "volkorne"];

const isStoredPlan = (plan: unknown): plan is StablePlan =>
  Boolean(plan && typeof plan === "object" && Array.isArray((plan as StablePlan).pairings) && (plan as StablePlan).pairings.every((pairing) => "target" in pairing));

function parseStable(value: unknown): FamilyStable {
  const entry = (value && typeof value === "object" ? value : {}) as Partial<FamilyStable>;
  return {
    draft: typeof entry.draft === "string" ? entry.draft : "",
    plan: isStoredPlan(entry.plan) ? entry.plan : null,
    done: Array.isArray(entry.done) ? entry.done.filter((index) => Number.isInteger(index)) : [],
    mode: entry.mode === "success" ? "success" : "genetons",
    avoidObtained: entry.avoidObtained !== false,
    obtained: Array.isArray(entry.obtained) ? entry.obtained.filter((id) => typeof id === "string") : [],
  };
}

export function parseStables(stored: unknown): Stables {
  const values = (stored && typeof stored === "object" ? stored : {}) as Record<string, unknown>;
  return Object.fromEntries(FAMILY_IDS.map((id) => [id, parseStable(values[id])])) as Stables;
}

export function isUnusedStable({ draft, plan, obtained, mode, avoidObtained }: FamilyStable) {
  return !draft && !plan && !obtained.length && mode === "genetons" && avoidObtained;
}
