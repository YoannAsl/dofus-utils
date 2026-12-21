import { smithmagicRuneById } from "@/lib/runes";
import type { RuneUse } from "@/lib/smithmagic-log";

export interface FmSessionItem {
  id: number;
  name: string;
  iconId: number | null;
  level: number | null;
}

export interface FmSession {
  id: string;
  startedAt: string;
  readName: string;
  item: FmSessionItem | null;
  runes: RuneUse[];
  frozenPrices: Record<string, number>;
}

export function parseSessions(values: unknown): FmSession[] {
  if (!Array.isArray(values)) return [];
  return values.flatMap((value) => {
    if (typeof value?.id !== "string" || typeof value?.readName !== "string" || Number.isNaN(Date.parse(value?.startedAt)) || !Array.isArray(value?.runes)) return [];
    const item = Number.isInteger(value.item?.id) && typeof value.item?.name === "string" ? value.item : null;
    return [
      {
        id: value.id,
        startedAt: value.startedAt,
        readName: value.readName,
        item: item && {
          id: item.id,
          name: item.name,
          iconId: Number.isInteger(item.iconId) ? item.iconId : null,
          level: Number.isInteger(item.level) ? item.level : null,
        },
        runes: value.runes.filter((use: Partial<RuneUse> | null) => smithmagicRuneById.has(String(use?.runeId)) && Number.isInteger(use?.count) && use!.count! >= 0),
        frozenPrices: value.frozenPrices && typeof value.frozenPrices === "object" ? value.frozenPrices : {},
      },
    ];
  });
}
