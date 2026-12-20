import { useQueries } from "@tanstack/react-query";
import { createFileRoute, useNavigate } from "@tanstack/react-router";
import { SplitIcon, Trash2Icon } from "lucide-react";
import { useState } from "react";
import { CopyName, EmptyRow, ItemIcon, Meta, Metric, MetricGrid, MissingBadge, PageHeader } from "@/components/common";
import { ItemSearch } from "@/components/item-search";
import { PriceInput } from "@/components/price-input";
import { Button } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import { Field, FieldLabel } from "@/components/ui/field";
import { Input } from "@/components/ui/input";
import { ToggleGroup, ToggleGroupItem } from "@/components/ui/toggle-group";
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from "@/components/ui/table";
import { calculateCraftList, craftGroups, entriesInGroups, NO_GROUP, normalizeGroup, type CraftListEntry } from "@/lib/craft-list";
import { fetchRecipe, itemName, searchCraftableItems } from "@/lib/dofusdb";
import { formatMarketPrice, formatMoney, formatQuantity, plural } from "@/lib/format";
import { addToCraftList, removeFromCraftList, setCraftGroup, setCraftQuantity, splitCraftLine, useCraftListStore } from "@/stores/craft-list";
import { usePriceReader } from "@/stores/prices";

const ALL_GROUPS = "all";
const UNGROUPED = "none";
const NAMED = "group:";

export const Route = createFileRoute("/crafts")({
  validateSearch: (search: Record<string, unknown>): { groupes?: string[] } => {
    const groupes = Array.isArray(search.groupes) ? [...new Set(search.groupes.filter((value) => typeof value === "string").map(normalizeGroup))] : [];
    return { groupes: groupes.length ? groupes : undefined };
  },
  component: CraftListPage,
});

function CraftListPage() {
  const allEntries = useCraftListStore((state) => state.entries);
  const navigate = useNavigate({ from: Route.fullPath });
  const groups = craftGroups(allEntries);
  const hasUngrouped = allEntries.some((entry) => !entry.group);
  const requested = Route.useSearch().groupes ?? [];
  const selected = groups.length ? requested.filter((name) => (name ? groups.includes(name) : hasUngrouped)) : [];
  const entries = entriesInGroups(allEntries, selected);
  const setSelected = (next: string[]) => navigate({ search: { groupes: next.length ? next : undefined }, replace: true });
  const addTarget = selected.length === 1 ? selected[0] : undefined;
  const readPrice = usePriceReader();
  const [search, setSearch] = useState("");
  const itemIds = [...new Set(entries.map((entry) => entry.id))];
  const recipes = useQueries({
    queries: itemIds.map((id) => ({
      queryKey: ["recipe", id],
      queryFn: ({ signal }: { signal: AbortSignal }) => fetchRecipe(id, signal),
    })),
  });
  const recipeById = new Map(itemIds.map((id, index) => [id, recipes[index]]));
  const result = calculateCraftList(entries, (id) => recipeById.get(id)?.data, readPrice);
  const failed = itemIds.filter((id) => recipeById.get(id)?.isError);
  const itemCount = entries.reduce((sum, entry) => sum + entry.quantity, 0);
  const toggleValues = selected.length ? selected.map((name) => (name ? NAMED + name : UNGROUPED)) : [ALL_GROUPS];

  let totalMeta = "Somme des ingrédients au prix HDV.";
  if (result.missingPrices) totalMeta = `Incomplet · ${result.missingPrices} prix ${plural(result.missingPrices, "manquant")}`;
  if (result.pendingRecipes) totalMeta = failed.length ? "Recettes indisponibles" : "Chargement des recettes…";

  return (
    <>
      <PageHeader title="Liste de craft" description="Ajoute les objets à crafter et leurs quantités pour connaître le coût total et les ressources à acheter." />

      <div className="flex flex-wrap items-end gap-3">
        <Field className="w-auto min-w-72 flex-1">
          <FieldLabel htmlFor="craftListSearch">Ajouter un objet</FieldLabel>
          <ItemSearch
            id="craftListSearch"
            scope="craftable"
            search={searchCraftableItems}
            emptyLabel="Aucun objet craftable trouvé."
            placeholder="Gelano, Potion de rappel…"
            value={search}
            onValueChange={setSearch}
            onSelect={(item) => {
              addToCraftList(item, { group: addTarget });
              setSearch("");
            }}
          />
        </Field>
        {failed.length ? (
          <Button variant="outline" onClick={() => failed.forEach((id) => recipeById.get(id)?.refetch())}>
            Réessayer
          </Button>
        ) : null}
        {entries.length ? (
          <Button
            variant="outline"
            onClick={() => {
              removeFromCraftList(entries.map((entry) => entry.key));
              if (selected.length) setSelected([]);
            }}
          >
            <Trash2Icon data-icon="inline-start" />
            {!selected.length ? "Vider la liste" : selected.length === 1 ? "Vider ce groupe" : "Vider ces groupes"}
          </Button>
        ) : null}
      </div>

      {groups.length ? (
        <ToggleGroup
          type="multiple"
          variant="outline"
          aria-label="Filtrer par groupe"
          className="flex-wrap"
          value={toggleValues}
          onValueChange={(values) => {
            if (values.includes(ALL_GROUPS) && !toggleValues.includes(ALL_GROUPS)) return setSelected([]);
            setSelected(values.filter((value) => value !== ALL_GROUPS).map((value) => (value === UNGROUPED ? NO_GROUP : value.slice(NAMED.length))));
          }}
        >
          <ToggleGroupItem value={ALL_GROUPS} className="px-3">
            Tous
          </ToggleGroupItem>
          {groups.map((name) => (
            <ToggleGroupItem key={name} value={NAMED + name} className="px-3">
              {name}
            </ToggleGroupItem>
          ))}
          {hasUngrouped ? (
            <ToggleGroupItem value={UNGROUPED} className="px-3">
              Sans groupe
            </ToggleGroupItem>
          ) : null}
        </ToggleGroup>
      ) : null}
      <datalist id="craftGroups">
        {groups.map((name) => (
          <option key={name} value={name} />
        ))}
      </datalist>

      <MetricGrid label="Résumé de la liste">
        <Metric
          label="Coût total"
          value={result.total || !entries.length ? `${result.missingPrices || result.pendingRecipes ? "≥ " : ""}${formatMoney(result.total)} k` : "–"}
          meta={totalMeta}
        />
        <Metric label="Objets à crafter" value={formatQuantity(itemCount)} meta={`${itemIds.length} ${plural(itemIds.length, "recette")}`} />
        <Metric label="Ressources différentes" value={formatQuantity(result.shopping.length)} />
      </MetricGrid>

      <Card className="py-0">
        <Table aria-label="Objets à crafter">
          <TableHeader>
            <TableRow>
              <TableHead>Objet</TableHead>
              <TableHead>Groupe</TableHead>
              <TableHead>Quantité</TableHead>
              <TableHead>Coût unitaire (k)</TableHead>
              <TableHead>Sous-total (k)</TableHead>
              <TableHead className="w-0" />
            </TableRow>
          </TableHeader>
          <TableBody>
            {result.lines.map((line) => {
              const recipe = recipeById.get(line.entry.id);
              let unitCost = "…";
              if (recipe?.isError) unitCost = "Recette indisponible";
              else if (line.unitCost === 0 && line.missing) unitCost = "";
              else if (line.unitCost !== null) unitCost = `${line.missing ? "≥ " : ""}${formatMarketPrice(line.unitCost)}`;
              return (
                <TableRow key={line.entry.key}>
                  <TableCell>
                    <div className="flex items-center gap-2">
                      <ItemIcon item={line.entry} />
                      <div>
                        <CopyName name={line.entry.name} />
                        {line.entry.level != null ? <Meta>Niv. {line.entry.level}</Meta> : null}
                      </div>
                    </div>
                  </TableCell>
                  <TableCell>
                    <GroupInput entry={line.entry} />
                  </TableCell>
                  <TableCell>
                    <QuantityInput entry={line.entry} />
                  </TableCell>
                  <TableCell className="tabular-nums">
                    {unitCost}
                    <MissingBadge missing={line.missing} />
                  </TableCell>
                  <TableCell className="tabular-nums">{line.subtotal === null || (line.subtotal === 0 && line.missing) ? "–" : `${line.missing ? "≥ " : ""}${formatMoney(line.subtotal)}`}</TableCell>
                  <TableCell>
                    <div className="flex justify-end gap-1">
                      {line.entry.quantity > 1 ? (
                        <Button
                          variant="ghost"
                          size="icon-xs"
                          aria-label={`Séparer une unité · ${line.entry.name}`}
                          title="Séparer une unité sur une nouvelle ligne, pour la mettre dans un autre groupe"
                          onClick={() => splitCraftLine(line.entry.key)}
                        >
                          <SplitIcon />
                        </Button>
                      ) : null}
                      <Button variant="ghost" size="icon-xs" aria-label={`Retirer ${line.entry.name}`} title="Retirer" onClick={() => removeFromCraftList([line.entry.key])}>
                        <Trash2Icon />
                      </Button>
                    </div>
                  </TableCell>
                </TableRow>
              );
            })}
            {!entries.length ? <EmptyRow colSpan={6}>Aucun objet dans la liste. Cherche un objet craftable pour l’ajouter.</EmptyRow> : null}
          </TableBody>
        </Table>
      </Card>

      {result.shopping.length ? (
        <>
          <h3 className="text-lg font-semibold tracking-tight">Ressources à acheter</h3>
          <Card className="py-0">
            <Table aria-label="Ressources à acheter">
              <TableHeader>
                <TableRow>
                  <TableHead>Ressource</TableHead>
                  <TableHead>Quantité</TableHead>
                  <TableHead>Prix HDV (k/u)</TableHead>
                  <TableHead>Sous-total (k)</TableHead>
                </TableRow>
              </TableHeader>
              <TableBody>
                {result.shopping.map((line) => {
                  const name = itemName(line.item);
                  return (
                    <TableRow key={line.id}>
                      <TableCell>
                        <div className="flex items-center gap-2">
                          <ItemIcon item={line.item} />
                          <CopyName name={name} />
                        </div>
                      </TableCell>
                      <TableCell className="tabular-nums">{formatQuantity(line.quantity)}</TableCell>
                      <TableCell>
                        <PriceInput itemId={line.id} aria-label={`Prix unitaire · ${name}`} />
                      </TableCell>
                      <TableCell className="tabular-nums">{line.subtotal === null ? "Prix manquant" : formatMoney(line.subtotal)}</TableCell>
                    </TableRow>
                  );
                })}
              </TableBody>
            </Table>
          </Card>
        </>
      ) : null}
    </>
  );
}

function GroupInput({ entry }: { entry: CraftListEntry }) {
  const [draft, setDraft] = useState<string | null>(null);

  function commit() {
    if (draft === null) return;
    setCraftGroup(entry.key, draft);
    setDraft(null);
  }

  return (
    <Input
      type="text"
      list="craftGroups"
      autoComplete="off"
      placeholder="Sans groupe"
      aria-label={`Groupe · ${entry.name}`}
      className="h-8 w-40"
      value={draft ?? entry.group ?? ""}
      onChange={(event) => setDraft(event.currentTarget.value)}
      onBlur={commit}
      onKeyDown={(event) => {
        if (event.key === "Enter") commit();
        if (event.key === "Escape") setDraft(null);
      }}
    />
  );
}

function QuantityInput({ entry }: { entry: CraftListEntry }) {
  const [draft, setDraft] = useState<string | null>(null);

  function commit() {
    if (draft === null) return;
    const next = Number(draft);
    if (Number.isInteger(next) && next > 0) setCraftQuantity(entry.key, next);
    setDraft(null);
  }

  return (
    <Input
      type="number"
      min={1}
      step={1}
      inputMode="numeric"
      aria-label={`Quantité · ${entry.name}`}
      className="h-8 w-24 tabular-nums"
      value={draft ?? String(entry.quantity)}
      onChange={(event) => {
        const value = event.currentTarget.value;
        const next = Number(value);
        if (value && Number.isInteger(next) && next > 0) {
          setCraftQuantity(entry.key, next);
          setDraft(null);
        } else setDraft(value);
      }}
      onBlur={commit}
      onKeyDown={(event) => {
        if (event.key === "Enter") commit();
      }}
    />
  );
}
