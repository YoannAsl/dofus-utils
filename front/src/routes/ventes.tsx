import { useQuery } from "@tanstack/react-query";
import { createFileRoute, Link } from "@tanstack/react-router";
import { GemIcon, HammerIcon, PencilIcon, PlayIcon, ShoppingCartIcon, Trash2Icon } from "lucide-react";
import { useEffect, useRef, useState, type FormEvent, type ReactNode } from "react";
import { BrisageForm, editShatter } from "@/components/brisage/brisage-form";
import { CopyName, EmptyRow, Gain, ItemIcon, Meta, Metric, MetricGrid, MissingBadge, PageHeader } from "@/components/common";
import { ItemSearch } from "@/components/item-search";
import { itemTypesQuery } from "@/components/market-catalog";
import { SmithmagicRecorder } from "@/components/smithmagic-recorder";
import { SortableHead } from "@/components/sortable-head";
import {
  AlertDialog,
  AlertDialogAction,
  AlertDialogCancel,
  AlertDialogContent,
  AlertDialogFooter,
  AlertDialogHeader,
  AlertDialogTitle,
} from "@/components/ui/alert-dialog";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Card, CardContent } from "@/components/ui/card";
import { Field, FieldLabel } from "@/components/ui/field";
import { Input } from "@/components/ui/input";
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from "@/components/ui/table";
import { ToggleGroup, ToggleGroupItem } from "@/components/ui/toggle-group";
import { EQUIPMENT_CATEGORY_ID, fetchRecipe, itemName, searchCraftableItems, type DofusItem } from "@/lib/dofusdb";
import { formatMoney, formatQuantity, plural } from "@/lib/format";
import { parsePrice } from "@/lib/prices";
import { calculateRecipeCost } from "@/lib/pricing";
import { calculateBreakResult } from "@/lib/shatter";
import { hdvTax, ledgerResult, summarizeTrades, type ItemLedger, type PricedRuneUse, type TradeEntry, type TradeKind } from "@/lib/trades";
import { runeById, shortRuneName, smithmagicRuneById } from "@/lib/runes";
import { sortRows, type SortState } from "@/lib/table-sort";
import { cn } from "@/lib/utils";
import { deleteEntry, fillDraft, useBrisageStore, type BrisageEntry } from "@/stores/brisage";
import { usePrice, usePriceReader } from "@/stores/prices";
import { reopenSmithmagic, resumeSmithmagic } from "@/stores/smithmagic-log";
import { deleteTrade, saveTrade, useTradeStore } from "@/stores/trades";

type HistoryKind = TradeKind | "shatter";

const KIND_BADGES: Record<HistoryKind, { label: string; className: string }> = {
  craft: { label: "Craft", className: "bg-info-muted text-info" },
  smithmagic: { label: "FM", className: "bg-warning-muted text-warning" },
  shatter: { label: "Brisage", className: "bg-destructive/10 text-destructive" },
  sale: { label: "Vente", className: "bg-success-muted text-success" },
};

const DELETE_TITLES: Record<HistoryKind, string> = {
  craft: "Supprimer ce craft ?",
  smithmagic: "Supprimer cette forgemagie ?",
  shatter: "Supprimer ce brisage ?",
  sale: "Supprimer cette vente ?",
};

type HistoryRow = { kind: "trade"; entry: TradeEntry } | { kind: "shatter"; entry: BrisageEntry };

function historyKind(row: HistoryRow): HistoryKind {
  return row.kind === "trade" ? row.entry.kind : "shatter";
}

function historyNet(row: HistoryRow) {
  if (row.kind === "shatter") return calculateBreakResult(row.entry).value;
  return row.entry.kind === "sale" ? row.entry.amount - row.entry.fees : -row.entry.amount;
}

type LedgerColumn = "item" | "crafted" | "sold" | "shattered" | "stock" | "spent" | "income" | "margin" | "balance";
type HistoryColumn = "date" | "kind" | "item" | "quantity" | "amount" | "unit";

function ledgerValue({ ledger, result }: { ledger: ItemLedger; result: ReturnType<typeof ledgerResult> }, column: LedgerColumn) {
  switch (column) {
    case "item":
      return ledger.itemName;
    case "crafted":
      return ledger.crafted;
    case "sold":
      return ledger.sold;
    case "shattered":
      return ledger.shattered;
    case "stock":
      return result.stock;
    case "spent":
      return ledger.spent;
    case "income":
      return ledger.sold || ledger.shattered ? result.income : null;
    case "margin":
      return result.margin;
    case "balance":
      return result.balance;
  }
}

function historyValue(row: HistoryRow, column: HistoryColumn) {
  const kind = historyKind(row);
  switch (column) {
    case "date":
      return row.entry.date;
    case "kind":
      return KIND_BADGES[kind].label;
    case "item":
      return row.entry.itemName;
    case "quantity":
      return kind === "smithmagic" ? null : row.entry.quantity;
    case "amount":
      return historyNet(row);
    case "unit":
      return kind === "smithmagic" ? null : Math.abs(historyNet(row)) / row.entry.quantity;
  }
}

export const Route = createFileRoute("/ventes")({
  component: VentesPage,
});

interface TradeDraft {
  kind: TradeKind;
  item: DofusItem | null;
  itemSearch: string;
  quantity: string;
  amount: string;
  fees: string;
  editing: TradeEntry | null;
}

function emptyDraft(kind: TradeKind = "craft"): TradeDraft {
  return { kind, item: null, itemSearch: "", quantity: "1", amount: "", fees: "", editing: null };
}

function itemFromLedger(entry: { itemId: number; itemName: string; iconId: number | null; level: number | null }): DofusItem {
  return { id: entry.itemId, name: entry.itemName, iconId: entry.iconId, level: entry.level, hasRecipe: true };
}

function readKamas(text: string) {
  return text.trim() === "" || text.trim() === "0" ? 0 : parsePrice(text);
}

function readDraft(draft: TradeDraft) {
  const errors: string[] = [];
  const quantity = Number(draft.quantity);
  const amount = draft.amount.trim() === "0" ? 0 : parsePrice(draft.amount);
  const fees = draft.kind === "sale" ? readKamas(draft.fees) : 0;
  if (!draft.item) errors.push("Choisis l’objet.");
  if (!Number.isInteger(quantity) || quantity <= 0) errors.push("La quantité doit être un entier positif.");
  if (amount === null) errors.push(draft.kind === "craft" ? "Renseigne le coût total du craft." : "Renseigne le prix de vente total.");
  if (fees === null) errors.push("La taxe doit être un nombre positif.");
  if (errors.length || !draft.item) return { errors, entry: null };
  const entry: TradeEntry = {
    id: draft.editing?.id ?? `${Date.now().toString(36)}-${Math.random().toString(36).slice(2, 8)}`,
    date: draft.editing?.date ?? new Date().toISOString(),
    kind: draft.kind,
    itemId: Number(draft.item.id),
    itemName: itemName(draft.item),
    iconId: Number.isInteger(draft.item.iconId) ? draft.item.iconId! : null,
    level: Number.isInteger(draft.item.level) ? draft.item.level! : null,
    quantity,
    amount: amount!,
    fees: fees!,
  };
  return { errors, entry };
}

function VentesPage() {
  const entries = useTradeStore((state) => state.entries);
  const shatters = useBrisageStore((state) => state.entries);
  const shatterRevision = useBrisageStore((state) => state.draft.revision);
  const shatterEditingId = useBrisageStore((state) => state.draft.editingId);
  const readPrice = usePriceReader();
  const [draft, setDraft] = useState<TradeDraft>(emptyDraft);
  const [shattering, setShattering] = useState(() => {
    const { item, editingId } = useBrisageStore.getState().draft;
    return item !== null || editingId !== null;
  });
  const [pendingDelete, setPendingDelete] = useState<HistoryRow | null>(null);
  const [ledgerSort, setLedgerSort] = useState<SortState<LedgerColumn> | null>(null);
  const [historySort, setHistorySort] = useState<SortState<HistoryColumn>>({ key: "date", direction: "desc" });
  const formCard = useRef<HTMLDivElement>(null);

  useEffect(() => {
    if (shatterRevision) setShattering(true);
  }, [shatterRevision]);

  const ledgers = summarizeTrades(entries, shatters).map((ledger) => ({
    ledger,
    result: ledgerResult(ledger, ledger.itemId === null ? null : readPrice(ledger.itemId)),
  }));
  const totals = ledgers.reduce(
    (sum, { ledger, result }) => ({
      spent: sum.spent + ledger.spent,
      craftCost: sum.craftCost + ledger.craftCost,
      smithmagic: sum.smithmagic + ledger.smithmagic,
      bought: sum.bought + ledger.bought,
      netRevenue: sum.netRevenue + result.netRevenue,
      runeValue: sum.runeValue + ledger.runeValue,
      runeMissing: sum.runeMissing + ledger.runeMissing,
      fees: sum.fees + ledger.fees,
      stock: sum.stock + result.stock,
      stockValue: sum.stockValue + (result.stockValue ?? 0),
      unpriced: sum.unpriced + (result.stock && result.stockValue === null ? 1 : 0),
    }),
    { spent: 0, craftCost: 0, smithmagic: 0, bought: 0, netRevenue: 0, runeValue: 0, runeMissing: 0, fees: 0, stock: 0, stockValue: 0, unpriced: 0 },
  );
  const history: HistoryRow[] = [
    ...entries.map((entry) => ({ kind: "trade" as const, entry })),
    ...shatters.map((entry) => ({ kind: "shatter" as const, entry })),
  ].sort((a, b) => b.entry.date.localeCompare(a.entry.date));

  function pickKind(kind: HistoryKind) {
    setShattering(kind === "shatter");
    if (kind === "craft" || kind === "sale") setDraft({ ...draft, kind, amount: "", fees: "" });
  }

  const kindPicker = (
    <ToggleGroup type="single" variant="outline" value={shattering ? "shatter" : draft.kind} onValueChange={(kind) => kind && pickKind(kind as HistoryKind)} aria-label="Type d’opération">
      <ToggleGroupItem value="craft">
        <HammerIcon />
        Craft (dépense)
      </ToggleGroupItem>
      <ToggleGroupItem value="sale">
        <ShoppingCartIcon />
        Vente (recette)
      </ToggleGroupItem>
      <ToggleGroupItem value="shatter">
        <GemIcon />
        Brisage (runes)
      </ToggleGroupItem>
    </ToggleGroup>
  );

  function startFor(kind: TradeKind, ledger: ItemLedger & { itemId: number }) {
    const { stock } = ledger;
    setShattering(false);
    setDraft({
      ...emptyDraft(kind),
      item: itemFromLedger(ledger),
      itemSearch: ledger.itemName,
      quantity: kind === "sale" && stock ? String(stock) : "1",
    });
    focusForm();
  }

  function startShatter(ledger: ItemLedger & { itemId: number }, unitCost: number | null) {
    fillDraft({
      item: itemFromLedger(ledger),
      itemSearch: ledger.itemName,
      quantity: String(ledger.stock || 1),
      unitCost: unitCost === null ? "" : String(Math.round(unitCost)),
      focus: "rune",
    });
  }

  const recorder = useRef<HTMLDivElement>(null);

  function scrollToRecorder() {
    recorder.current?.scrollIntoView({ behavior: "smooth", block: "start" });
  }

  function edit(row: HistoryRow) {
    if (row.kind === "shatter") {
      editShatter(row.entry);
      return;
    }
    const { entry } = row;
    if (entry.kind === "smithmagic") {
      reopenSmithmagic(entry);
      scrollToRecorder();
      return;
    }
    setShattering(false);
    setDraft({
      kind: entry.kind,
      item: itemFromLedger(entry),
      itemSearch: entry.itemName,
      quantity: String(entry.quantity),
      amount: String(entry.amount),
      fees: entry.fees ? String(entry.fees) : "",
      editing: entry,
    });
    focusForm();
  }

  function focusForm() {
    formCard.current?.scrollIntoView({ behavior: "smooth", block: "start" });
    requestAnimationFrame(() => formCard.current?.querySelector<HTMLInputElement>("input[name=amount]")?.focus({ preventScroll: true }));
  }

  const spentParts = [
    totals.craftCost ? `Crafts ${formatMoney(totals.craftCost)} k` : "",
    totals.smithmagic ? `FM ${formatMoney(totals.smithmagic)} k` : "",
    totals.bought ? `Achats ${formatMoney(totals.bought)} k` : "",
  ].filter(Boolean);
  const incomeParts = [
    totals.netRevenue || totals.fees ? `Ventes ${formatMoney(totals.netRevenue)} k${totals.fees ? ` net de ${formatMoney(totals.fees)} k de taxes` : ""}` : "",
    totals.runeValue || totals.runeMissing ? `Runes ${formatMoney(totals.runeValue)} k${totals.runeMissing ? ` · ${totals.runeMissing} prix ${plural(totals.runeMissing, "manquant")}` : ""}` : "",
  ].filter(Boolean);

  return (
    <>
      <PageHeader
        title="Suivi des objets"
        description="Note ce que tu dépenses pour crafter et forgemager, puis ce que l’objet te rapporte, vendu ou brisé. Le bilan se fait par objet."
      />
      <div ref={formCard} className="scroll-mt-4">
        {shattering ? <BrisageForm kindPicker={kindPicker} /> : <TradeForm draft={draft} setDraft={setDraft} kindPicker={kindPicker} />}
      </div>

      <div ref={recorder} className="scroll-mt-4">
        <SmithmagicRecorder />
      </div>

      <MetricGrid label="Bilan des objets" className="lg:grid-cols-4">
        <Metric label="Dépensé" value={`${formatMoney(totals.spent)} k`} meta={spentParts.length > 1 ? spentParts.join(" · ") : "Coût total des crafts."} />
        <Metric label="Encaissé" value={`${formatMoney(totals.netRevenue + totals.runeValue)} k`} meta={incomeParts.length ? incomeParts.join(" · ") : "Ventes nettes de taxes et runes des brisages."} />
        <Metric label="Solde" value={history.length ? <Gain value={totals.netRevenue + totals.runeValue - totals.spent} /> : "–"} meta="Encaissé moins dépensé." />
        <Metric
          label="Stock"
          value={`${formatQuantity(totals.stock)} ${plural(totals.stock, "objet")}`}
          meta={
            totals.stock
              ? `≈ ${formatMoney(totals.stockValue)} k au prix HDV${totals.unpriced ? ` · ${totals.unpriced} prix ${plural(totals.unpriced, "manquant")}` : ""}`
              : undefined
          }
        />
      </MetricGrid>

      <Card className="py-0">
        <Table aria-label="Bilan par objet" maxRows={5}>
          <TableHeader>
            <TableRow>
              <SortableHead column="item" sort={ledgerSort} onSort={setLedgerSort}>
                Objet
              </SortableHead>
              <SortableHead column="crafted" sort={ledgerSort} onSort={setLedgerSort} align="right">
                Craftés
              </SortableHead>
              <SortableHead column="sold" sort={ledgerSort} onSort={setLedgerSort} align="right">
                Vendus
              </SortableHead>
              <SortableHead column="shattered" sort={ledgerSort} onSort={setLedgerSort} align="right">
                Brisés
              </SortableHead>
              <SortableHead column="stock" sort={ledgerSort} onSort={setLedgerSort} align="right">
                Stock
              </SortableHead>
              <SortableHead column="spent" sort={ledgerSort} onSort={setLedgerSort} align="right">
                Dépensé
              </SortableHead>
              <SortableHead column="income" sort={ledgerSort} onSort={setLedgerSort} align="right">
                Encaissé
              </SortableHead>
              <SortableHead column="margin" sort={ledgerSort} onSort={setLedgerSort} align="right">
                Marge
              </SortableHead>
              <SortableHead column="balance" sort={ledgerSort} onSort={setLedgerSort} align="right">
                Solde
              </SortableHead>
              <TableHead>
                <span className="sr-only">Actions</span>
              </TableHead>
            </TableRow>
          </TableHeader>
          <TableBody>
            {ledgers.length ? (
              sortRows(ledgers, ledgerSort, ledgerValue).map(({ ledger, result }) => {
                const known = ledger.itemId === null ? null : { ...ledger, itemId: ledger.itemId };
                return (
                  <TableRow key={ledger.key}>
                    <TableCell>
                      <div className="flex items-center gap-2">
                        {ledger.iconId ? <ItemIcon item={{ iconId: ledger.iconId }} /> : null}
                        <span>
                          <CopyName name={ledger.itemName} />
                          {ledger.level != null ? <Meta>Niv. {ledger.level}</Meta> : null}
                        </span>
                      </div>
                    </TableCell>
                    <TableCell className="text-right tabular-nums">{formatQuantity(ledger.crafted)}</TableCell>
                    <TableCell className="text-right tabular-nums">{formatQuantity(ledger.sold)}</TableCell>
                    <TableCell className="text-right tabular-nums">{formatQuantity(ledger.shattered)}</TableCell>
                    <TableCell className="text-right tabular-nums">
                      {formatQuantity(result.stock)}
                      {result.stockValue ? <Meta>≈ {formatMoney(result.stockValue)} k</Meta> : null}
                    </TableCell>
                    <TableCell className="text-right tabular-nums">
                      {ledger.spent ? `${formatMoney(ledger.spent)} k` : "–"}
                      {ledger.crafted ? <Meta>Craft {formatMoney(ledger.craftCost)} k</Meta> : null}
                      {ledger.smithmagic ? <Meta>FM {formatMoney(ledger.smithmagic)} k</Meta> : null}
                      {ledger.bought ? <Meta>Achat {formatMoney(ledger.bought)} k</Meta> : null}
                      {result.unitCost !== null && ledger.crafted > 1 ? <Meta>{formatMoney(result.unitCost)} k / u</Meta> : null}
                    </TableCell>
                    <TableCell className="text-right tabular-nums">
                      {ledger.sold || ledger.shattered ? `${formatMoney(result.income)} k` : "–"}
                      {ledger.sold ? <Meta>Ventes {formatMoney(result.netRevenue)} k</Meta> : null}
                      {ledger.sold > 1 ? <Meta>{formatMoney(result.unitSale!)} k / u</Meta> : null}
                      {ledger.shattered ? (
                        <Meta>
                          Runes {formatMoney(ledger.runeValue)} k
                          <MissingBadge missing={ledger.runeMissing} />
                        </Meta>
                      ) : null}
                    </TableCell>
                    <TableCell className="text-right">
                      <Gain value={result.margin} />
                      {result.uncostedSales ? (
                        <Meta>
                          {formatQuantity(result.uncostedSales)} {plural(result.uncostedSales, "vente")} sans craft noté
                        </Meta>
                      ) : null}
                    </TableCell>
                    <TableCell className="text-right">
                      <Gain value={result.balance} />
                    </TableCell>
                    <TableCell>
                      {known ? (
                        <div className="flex justify-end gap-1">
                          <Button variant="ghost" size="icon-sm" title="Noter un craft" aria-label={`Noter un craft de ${ledger.itemName}`} onClick={() => startFor("craft", known)}>
                            <HammerIcon />
                          </Button>
                          <Button variant="ghost" size="icon-sm" title="Noter une vente" aria-label={`Noter une vente de ${ledger.itemName}`} onClick={() => startFor("sale", known)}>
                            <ShoppingCartIcon />
                          </Button>
                          <Button
                            variant="ghost"
                            size="icon-sm"
                            title="Noter un brisage"
                            aria-label={`Noter un brisage de ${ledger.itemName}`}
                            onClick={() => startShatter(known, result.stockUnitCost)}
                          >
                            <GemIcon />
                          </Button>
                        </div>
                      ) : null}
                    </TableCell>
                  </TableRow>
                );
              })
            ) : (
              <EmptyRow colSpan={10}>Aucun objet suivi.</EmptyRow>
            )}
          </TableBody>
        </Table>
      </Card>

      {history.length ? (
        <>
          <PageHeader title="Historique" />
          <Card className="py-0">
            <Table aria-label="Historique des crafts, forgemagies, brisages et ventes" maxRows={5}>
              <TableHeader>
                <TableRow>
                  <SortableHead column="date" sort={historySort} onSort={setHistorySort}>
                    Date
                  </SortableHead>
                  <SortableHead column="kind" sort={historySort} onSort={setHistorySort}>
                    Type
                  </SortableHead>
                  <SortableHead column="item" sort={historySort} onSort={setHistorySort}>
                    Objet
                  </SortableHead>
                  <SortableHead column="quantity" sort={historySort} onSort={setHistorySort} align="right">
                    Quantité
                  </SortableHead>
                  <SortableHead column="amount" sort={historySort} onSort={setHistorySort} align="right">
                    Montant
                  </SortableHead>
                  <SortableHead column="unit" sort={historySort} onSort={setHistorySort} align="right">
                    Par unité
                  </SortableHead>
                  <TableHead>
                    <span className="sr-only">Actions</span>
                  </TableHead>
                </TableRow>
              </TableHeader>
              <TableBody>
                {sortRows(history, historySort, historyValue).map((row) => {
                  const { entry } = row;
                  const kind = historyKind(row);
                  const shatter = row.kind === "shatter" ? calculateBreakResult(row.entry) : null;
                  const net = shatter ? shatter.value : historyNet(row);
                  const editing = row.kind === "shatter" ? entry.id === shatterEditingId : entry.id === draft.editing?.id;
                  return (
                    <TableRow key={`${row.kind}-${entry.id}`} className={cn(editing && "bg-info-muted/60 hover:bg-info-muted")}>
                      <TableCell className="tabular-nums">
                        {new Date(entry.date).toLocaleDateString("fr-FR", { day: "2-digit", month: "2-digit", year: "2-digit" })}
                      </TableCell>
                      <TableCell>
                        <Badge className={KIND_BADGES[kind].className}>{KIND_BADGES[kind].label}</Badge>
                      </TableCell>
                      <TableCell>
                        <div className="flex items-center gap-2">
                          {entry.iconId ? <ItemIcon item={{ iconId: entry.iconId }} className="size-6" /> : null}
                          <div>
                            <CopyName name={entry.itemName} />
                            {row.kind === "trade" && row.entry.runes?.length ? <Meta className="whitespace-normal">{describeRunes(row.entry.runes)}</Meta> : null}
                            {row.kind === "shatter" ? <Meta className="whitespace-normal">{describeShatterRunes(row.entry)}</Meta> : null}
                          </div>
                        </div>
                      </TableCell>
                      <TableCell className="text-right tabular-nums">{kind === "smithmagic" ? "–" : formatQuantity(entry.quantity)}</TableCell>
                      <TableCell className="text-right">
                        <Gain value={net} />
                        {shatter ? <MissingBadge missing={shatter.missing} /> : null}
                        {row.kind === "trade" && row.entry.fees ? <Meta>dont {formatMoney(row.entry.fees)} k de taxe</Meta> : null}
                      </TableCell>
                      <TableCell className="text-right tabular-nums">{kind === "smithmagic" ? "–" : `${formatMoney(Math.abs(net) / entry.quantity)} k`}</TableCell>
                      <TableCell>
                        <div className="flex justify-end gap-1">
                          {row.kind === "trade" && row.entry.kind === "smithmagic" ? (
                            <Button
                              variant="ghost"
                              size="icon-sm"
                              title="Reprendre le suivi"
                              aria-label={`Reprendre le suivi · ${entry.itemName}`}
                              onClick={() => {
                                resumeSmithmagic(row.entry);
                                scrollToRecorder();
                              }}
                            >
                              <PlayIcon />
                            </Button>
                          ) : null}
                          <Button variant="ghost" size="icon-sm" title="Modifier" aria-label={`Modifier · ${entry.itemName}`} onClick={() => edit(row)}>
                            <PencilIcon />
                          </Button>
                          <Button
                            variant="ghost"
                            size="icon-sm"
                            className="text-destructive hover:text-destructive"
                            title="Supprimer"
                            aria-label={`Supprimer · ${entry.itemName}`}
                            onClick={() => setPendingDelete(row)}
                          >
                            <Trash2Icon />
                          </Button>
                        </div>
                      </TableCell>
                    </TableRow>
                  );
                })}
              </TableBody>
            </Table>
          </Card>
        </>
      ) : null}

      <AlertDialog open={pendingDelete !== null} onOpenChange={(open) => !open && setPendingDelete(null)}>
        <AlertDialogContent>
          <AlertDialogHeader>
            <AlertDialogTitle>{pendingDelete ? DELETE_TITLES[historyKind(pendingDelete)] : null}</AlertDialogTitle>
          </AlertDialogHeader>
          <AlertDialogFooter>
            <AlertDialogCancel>Annuler</AlertDialogCancel>
            <AlertDialogAction
              variant="destructive"
              onClick={() => {
                if (!pendingDelete) return;
                if (pendingDelete.kind === "shatter") {
                  deleteEntry(pendingDelete.entry.id);
                  return;
                }
                deleteTrade(pendingDelete.entry.id);
                if (draft.editing?.id === pendingDelete.entry.id) setDraft(emptyDraft());
              }}
            >
              Supprimer
            </AlertDialogAction>
          </AlertDialogFooter>
        </AlertDialogContent>
      </AlertDialog>
    </>
  );
}

function describeRunes(uses: PricedRuneUse[]) {
  return uses.map((use) => `${formatQuantity(use.count)} × ${shortRuneName(smithmagicRuneById.get(String(use.runeId))!)}`).join(" · ");
}

function describeShatterRunes(entry: BrisageEntry) {
  return entry.runes.map((rune) => `${formatQuantity(rune.quantity)} × ${shortRuneName(runeById.get(rune.id)!)}`).join(" · ");
}

function TradeForm({ draft, setDraft, kindPicker }: { draft: TradeDraft; setDraft: (draft: TradeDraft) => void; kindPicker: ReactNode }) {
  const [errors, setErrors] = useState<string[]>([]);
  const readPrice = usePriceReader();
  const marketPrice = usePrice(draft.item?.id ?? null);
  const searchBox = useRef<HTMLDivElement>(null);
  const quantityInput = useRef<HTMLInputElement>(null);
  const recipe = useQuery({
    queryKey: ["recipe", draft.item?.id],
    queryFn: ({ signal }) => fetchRecipe(draft.item!.id, signal),
    enabled: draft.kind === "craft" && Boolean(draft.item?.id && draft.item.hasRecipe !== false),
  });

  const change = (changes: Partial<TradeDraft>) => {
    setErrors([]);
    setDraft({ ...draft, ...changes });
  };
  const quantity = Number(draft.quantity);
  const validQuantity = Number.isInteger(quantity) && quantity > 0;
  const amount = parsePrice(draft.amount);
  const recipeCost = recipe.data ? calculateRecipeCost(recipe.data, readPrice) : null;
  const itemTypes = useQuery({ ...itemTypesQuery, enabled: Boolean(recipeCost?.missing) });
  const itemCategory = itemTypes.data?.find((type) => type.id === draft.item?.typeId)?.categoryId;
  const catalog =
    itemCategory === undefined || itemCategory === EQUIPMENT_CATEGORY_ID
      ? ({ to: "/equipements", label: "Équipements" } as const)
      : ({ to: "/prix", label: "Ressources" } as const);
  const editing = draft.editing !== null;
  const isSale = draft.kind === "sale";

  function submit(event: FormEvent) {
    event.preventDefault();
    const { errors: next, entry } = readDraft(draft);
    if (!entry) {
      setErrors(next);
      return;
    }
    saveTrade(entry);
    setDraft(emptyDraft(draft.kind));
    setErrors([]);
    searchBox.current?.querySelector("input")?.focus();
  }

  let suggestion: { label: string; unit: number } | null = null;
  let hint: ReactNode = null;
  if (draft.item && !isSale) {
    if (recipe.isFetching) hint = "Chargement de la recette…";
    else if (recipe.isError) hint = "Recette indisponible.";
    else if (recipeCost?.missing)
      hint = (
        <>
          Recette incomplète · {recipeCost.missing} prix {plural(recipeCost.missing, "manquant")} ·{" "}
          <Link to={catalog.to} search={{ q: itemName(draft.item) }} className="underline underline-offset-4">
            compléter dans {catalog.label}
          </Link>
        </>
      );
    else if (recipeCost) suggestion = { label: "Coût de la recette", unit: recipeCost.total };
  }
  if (draft.item && isSale && marketPrice !== null) suggestion = { label: "Prix HDV enregistré", unit: marketPrice };

  return (
    <Card className={cn(editing && "ring-2 ring-info")}>
      <CardContent>
        <form
          noValidate
          onSubmit={submit}
          onReset={(event) => {
            event.preventDefault();
            setDraft(emptyDraft(draft.kind));
            setErrors([]);
          }}
          className="flex flex-col gap-4"
        >
          {kindPicker}

          <div className="flex flex-wrap items-start gap-3">
            <Field className="w-auto min-w-64 flex-1">
              <FieldLabel htmlFor="tradeItem">Objet</FieldLabel>
              <div ref={searchBox}>
                <ItemSearch
                  id="tradeItem"
                  scope="craftable"
                  search={searchCraftableItems}
                  emptyLabel="Aucun objet craftable trouvé."
                  placeholder="Potion de Rappel, Gelano…"
                  value={draft.itemSearch}
                  onValueChange={(itemSearch) => change({ itemSearch, item: null })}
                  onSelect={(item) => {
                    change({ item, itemSearch: itemName(item) });
                    quantityInput.current?.focus();
                  }}
                />
              </div>
              {draft.item ? (
                <div className="flex items-center gap-2 text-sm">
                  {draft.item.iconId || draft.item.img ? <ItemIcon item={draft.item} className="size-6" /> : null}
                  <strong>{itemName(draft.item)}</strong>
                  {draft.item.level != null ? <Meta className="inline">Niv. {draft.item.level}</Meta> : null}
                </div>
              ) : null}
            </Field>
            <Field className="w-24">
              <FieldLabel htmlFor="tradeQuantity">Quantité</FieldLabel>
              <Input
                ref={quantityInput}
                id="tradeQuantity"
                type="number"
                min={1}
                step={1}
                inputMode="numeric"
                value={draft.quantity}
                onChange={(event) => change({ quantity: event.currentTarget.value })}
              />
            </Field>
            <Field className="w-40">
              <FieldLabel htmlFor="tradeAmount">{isSale ? "Prix de vente total (k)" : "Coût total (k)"}</FieldLabel>
              <Input
                id="tradeAmount"
                name="amount"
                inputMode="numeric"
                autoComplete="off"
                value={draft.amount}
                onChange={(event) => change({ amount: event.currentTarget.value })}
              />
              {amount !== null && validQuantity && quantity > 1 ? <Meta>{formatMoney(amount / quantity)} k / u</Meta> : null}
            </Field>
            {isSale ? (
              <Field className="w-36">
                <FieldLabel htmlFor="tradeFees">Taxe HDV (k)</FieldLabel>
                <Input
                  id="tradeFees"
                  inputMode="numeric"
                  autoComplete="off"
                  placeholder="0"
                  value={draft.fees}
                  onChange={(event) => change({ fees: event.currentTarget.value })}
                />
                {amount !== null ? (
                  <button
                    type="button"
                    className="self-start text-xs text-muted-foreground underline underline-offset-4 hover:text-foreground"
                    onClick={() => change({ fees: String(hdvTax(amount)) })}
                  >
                    2 % = {formatMoney(hdvTax(amount))} k
                  </button>
                ) : null}
              </Field>
            ) : null}
          </div>

          {suggestion || hint ? (
            <p className="flex flex-wrap items-center gap-2 text-sm text-muted-foreground" role="status">
              {suggestion ? (
                <>
                  {suggestion.label} · {formatMoney(suggestion.unit)} k / u
                  {validQuantity ? (
                    <Button type="button" variant="outline" size="xs" onClick={() => change({ amount: String(suggestion.unit * quantity) })}>
                      Utiliser {formatMoney(suggestion.unit * quantity)} k
                    </Button>
                  ) : null}
                </>
              ) : (
                hint
              )}
            </p>
          ) : null}

          <div className="flex flex-wrap items-center gap-2">
            <Button type="submit">{editing ? "Mettre à jour" : isSale ? "Enregistrer la vente" : "Enregistrer le craft"}</Button>
            <Button type="reset" variant="ghost">
              {editing ? "Annuler la modification" : "Vider"}
            </Button>
          </div>
          {errors.length ? (
            <ul className="list-disc pl-5 text-sm text-destructive" aria-live="polite">
              {errors.map((error) => (
                <li key={error}>{error}</li>
              ))}
            </ul>
          ) : null}
        </form>
      </CardContent>
    </Card>
  );
}
