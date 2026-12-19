import { smithmagicRuneById } from "@/lib/runes";
import { calculateBreakResult, type BreakEntryRune } from "@/lib/shatter";

export type TradeKind = "craft" | "smithmagic" | "sale";

export const HDV_TAX_RATE = 0.02;

export interface PricedRuneUse {
  runeId: number;
  count: number;
  unitPrice: number;
}

export interface TradeEntry {
  id: string;
  date: string;
  kind: TradeKind;
  itemId: number;
  itemName: string;
  iconId: number | null;
  level: number | null;
  quantity: number;
  amount: number;
  fees: number;
  runes?: PricedRuneUse[];
}

export interface ShatterRecord {
  date: string;
  itemId: number | null;
  itemName: string;
  iconId: number | null;
  level: number | null;
  quantity: number;
  unitCost: number;
  runes: BreakEntryRune[];
}

export interface ItemLedger {
  key: string;
  itemId: number | null;
  itemName: string;
  iconId: number | null;
  level: number | null;
  crafted: number;
  sold: number;
  shattered: number;
  craftCost: number;
  smithmagic: number;
  bought: number;
  spent: number;
  revenue: number;
  fees: number;
  runeValue: number;
  runeMissing: number;
  stock: number;
  stockCost: number;
  matchedSales: number;
  matchedMargin: number;
  lastDate: string;
}

export function hdvTax(amount: number) {
  return Math.ceil(amount * HDV_TAX_RATE);
}

type LedgerEvent = { date: string; order: number; item: Omit<ShatterRecord, "date" | "quantity" | "unitCost" | "runes">; apply: (ledger: ItemLedger) => void };

const KIND_ORDER = { craft: 0, smithmagic: 1, shatter: 2, sale: 3 } as const;

export function ledgerKey(item: { itemId: number | null; itemName: string }) {
  return item.itemId === null ? `name:${item.itemName}` : String(item.itemId);
}

function takeFromStock(ledger: ItemLedger, quantity: number) {
  const matched = Math.min(quantity, ledger.stock);
  const cost = matched ? (ledger.stockCost / ledger.stock) * matched : 0;
  ledger.stockCost -= cost;
  ledger.stock -= matched;
  return { matched, cost };
}

function tradeEvent(entry: TradeEntry): LedgerEvent {
  return {
    date: entry.date,
    order: KIND_ORDER[entry.kind],
    item: entry,
    apply: (ledger) => {
      if (entry.kind === "craft") {
        ledger.crafted += entry.quantity;
        ledger.craftCost += entry.amount;
        ledger.spent += entry.amount;
        ledger.stock += entry.quantity;
        ledger.stockCost += entry.amount;
      } else if (entry.kind === "smithmagic") {
        ledger.smithmagic += entry.amount;
        ledger.spent += entry.amount;
        ledger.stockCost += entry.amount;
      } else {
        ledger.sold += entry.quantity;
        ledger.revenue += entry.amount;
        ledger.fees += entry.fees;
        const { matched, cost } = takeFromStock(ledger, entry.quantity);
        if (matched) {
          ledger.matchedMargin += ((entry.amount - entry.fees) / entry.quantity) * matched - cost;
          ledger.matchedSales += matched;
        }
      }
    },
  };
}

function shatterEvent(entry: ShatterRecord): LedgerEvent {
  return {
    date: entry.date,
    order: KIND_ORDER.shatter,
    item: entry,
    apply: (ledger) => {
      const { value, missing } = calculateBreakResult(entry);
      const { matched, cost } = takeFromStock(ledger, entry.quantity);
      const bought = (entry.quantity - matched) * entry.unitCost;
      ledger.shattered += entry.quantity;
      ledger.runeValue += value;
      ledger.runeMissing += missing;
      ledger.bought += bought;
      ledger.spent += bought;
      ledger.matchedMargin += value - cost - bought;
    },
  };
}

export function summarizeTrades(entries: TradeEntry[], shatters: ShatterRecord[] = []): ItemLedger[] {
  const events = [...entries.map(tradeEvent), ...shatters.map(shatterEvent)].sort((a, b) => a.date.localeCompare(b.date) || a.order - b.order);
  const byItem = new Map<string, ItemLedger>();
  for (const event of events) {
    const key = ledgerKey(event.item);
    const ledger = byItem.get(key) ?? {
      key,
      itemId: event.item.itemId,
      itemName: event.item.itemName,
      iconId: event.item.iconId,
      level: event.item.level,
      crafted: 0,
      sold: 0,
      shattered: 0,
      craftCost: 0,
      smithmagic: 0,
      bought: 0,
      spent: 0,
      revenue: 0,
      fees: 0,
      runeValue: 0,
      runeMissing: 0,
      stock: 0,
      stockCost: 0,
      matchedSales: 0,
      matchedMargin: 0,
      lastDate: event.date,
    };
    event.apply(ledger);
    ledger.lastDate = event.date;
    byItem.set(key, ledger);
  }
  return [...byItem.values()].sort((a, b) => b.lastDate.localeCompare(a.lastDate));
}

export function ledgerResult(ledger: ItemLedger, marketPrice: number | null) {
  const netRevenue = ledger.revenue - ledger.fees;
  const income = netRevenue + ledger.runeValue;
  return {
    stock: ledger.stock,
    netRevenue,
    income,
    balance: income - ledger.spent,
    unitCost: ledger.crafted ? (ledger.craftCost + ledger.smithmagic) / ledger.crafted : null,
    stockUnitCost: ledger.stock ? ledger.stockCost / ledger.stock : null,
    unitSale: ledger.sold ? netRevenue / ledger.sold : null,
    margin: ledger.matchedSales || ledger.shattered ? ledger.matchedMargin : null,
    uncostedSales: ledger.sold - ledger.matchedSales,
    stockValue: marketPrice === null ? null : ledger.stock * marketPrice,
  };
}

function parseRuneUses(values: unknown): PricedRuneUse[] {
  if (!Array.isArray(values)) return [];
  return values.flatMap((value) =>
    smithmagicRuneById.has(String(value?.runeId)) && Number.isInteger(value?.count) && value.count > 0 && Number.isFinite(value?.unitPrice) && value.unitPrice >= 0
      ? [{ runeId: Number(value.runeId), count: value.count, unitPrice: value.unitPrice }]
      : [],
  );
}

export function parseTradeEntries(values: unknown): TradeEntry[] {
  if (!Array.isArray(values)) return [];
  return values.flatMap((value) => {
    const quantity = Number(value?.quantity);
    const amount = Number(value?.amount);
    const fees = value?.kind === "sale" ? Number(value?.fees ?? 0) : 0;
    if (
      typeof value?.id !== "string" ||
      typeof value?.itemName !== "string" ||
      typeof value?.date !== "string" ||
      (value?.kind !== "craft" && value?.kind !== "smithmagic" && value?.kind !== "sale") ||
      !/^\d+$/.test(String(value?.itemId)) ||
      Number.isNaN(Date.parse(value?.date)) ||
      !Number.isInteger(quantity) ||
      quantity <= 0 ||
      !Number.isFinite(amount) ||
      amount < 0 ||
      !Number.isFinite(fees) ||
      fees < 0
    ) {
      return [];
    }
    return [
      {
        id: value.id,
        date: new Date(value.date).toISOString(),
        kind: value.kind,
        itemId: Number(value.itemId),
        itemName: value.itemName,
        iconId: Number.isInteger(value.iconId) ? value.iconId : null,
        level: Number.isInteger(value.level) ? value.level : null,
        quantity,
        amount: Math.round(amount),
        fees: Math.round(fees),
        ...(value.kind === "smithmagic" ? { runes: parseRuneUses(value.runes) } : {}),
      },
    ];
  });
}
