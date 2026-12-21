import { keepPreviousData, useQuery } from "@tanstack/react-query";
import { CopyIcon, ListPlusIcon, ScanTextIcon, XIcon } from "lucide-react";
import { useEffect, useRef, useState } from "react";
import { toast } from "sonner";
import { copyText, CopyName, EmptyRow, ItemIcon, PageHeader } from "@/components/common";
import { PriceInput } from "@/components/price-input";
import { Button } from "@/components/ui/button";
import { Card, CardContent } from "@/components/ui/card";
import { Field, FieldLabel } from "@/components/ui/field";
import { Input } from "@/components/ui/input";
import { NativeSelect, NativeSelectOption } from "@/components/ui/native-select";
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from "@/components/ui/table";
import {
  fetchItemTypes,
  fetchRecipe,
  itemName,
  MARKET_PAGE_SIZE,
  searchMarketItems,
  typesInCategories,
  type DofusItem,
} from "@/lib/dofusdb";
import { formatMarketPrice, formatQuantity, plural } from "@/lib/format";
import { calculateRecipeCost } from "@/lib/pricing";
import { localizedName } from "@/lib/text";
import { associateOcrItem, useOcrStore } from "@/stores/ocr";
import { addToCraftList } from "@/stores/craft-list";
import { usePrice, usePriceReader } from "@/stores/prices";

export interface CatalogSearch {
  q?: string;
  cat?: string;
  type?: number;
  page?: number;
}

export interface CatalogCategory {
  value: string;
  label: string;
  categoryIds: readonly number[];
}

const positive = (value: unknown) => (Number.isInteger(Number(value)) && Number(value) > 0 ? Number(value) : undefined);

export function catalogSearch(categories: readonly CatalogCategory[]) {
  return (search: Record<string, unknown>): CatalogSearch => ({
    q: typeof search.q === "string" && search.q ? search.q.slice(0, 120) : undefined,
    cat: categories.slice(1).find((category) => category.value === String(search.cat))?.value,
    type: positive(search.type),
    page: positive(search.page),
  });
}

export const itemTypesQuery = { queryKey: ["item-types"], queryFn: ({ signal }: { signal: AbortSignal }) => fetchItemTypes(signal) };

const recipeQuery = (item: DofusItem) => ({
  queryKey: ["recipe", item.id],
  queryFn: ({ signal }: { signal: AbortSignal }) => fetchRecipe(item.id, signal),
  enabled: Boolean(item.hasRecipe),
});

interface MarketCatalogProps {
  title: string;
  description: string;
  placeholder: string;
  categories: readonly [CatalogCategory, ...CatalogCategory[]];
  search: CatalogSearch;
  onSearch: (changes: Partial<CatalogSearch>, replace?: boolean) => void;
}

export function MarketCatalog({ title, description, placeholder, categories, search, onSearch }: MarketCatalogProps) {
  const { q = "", type, page = 0 } = search;
  const category = categories.find((entry) => entry.value === search.cat) ?? categories[0];
  const [searchText, setSearchText] = useState(q);
  const [selected, setSelected] = useState<DofusItem | null>(null);

  useEffect(() => {
    const trimmed = searchText.trim();
    if (trimmed === q) return;
    const timer = setTimeout(() => onSearch({ q: trimmed || undefined, page: undefined }, true), 250);
    return () => clearTimeout(timer);
  }, [searchText, q, onSearch]);

  const types = useQuery(itemTypesQuery);
  const categoryTypes = typesInCategories(types.data ?? [], category.categoryIds);
  const typeIds = type ? [type] : categoryTypes.map((entry) => entry.id);
  const results = useQuery({
    queryKey: ["market", q, category.categoryIds, type, page],
    queryFn: ({ signal }) => searchMarketItems({ search: q, typeIds, page }, signal),
    enabled: types.isSuccess,
    placeholderData: keepPreviousData,
  });
  const typeNames = new Map((types.data ?? []).map((entry) => [entry.id, localizedName(entry.name)]));
  const pageCount = Math.ceil((results.data?.total ?? 0) / MARKET_PAGE_SIZE);
  const failed = results.isError || types.isError;

  let status = "Chargement du catalogue…";
  if (failed) status = "Catalogue DofusDB indisponible.";
  else if (searchText.trim() !== q || results.isFetching) status = "Recherche…";
  else if (results.data) status = results.data.total ? `${formatQuantity(results.data.total)} objets` : "Aucun objet trouvé.";

  const setPage = (next: number) => onSearch({ page: next || undefined });

  return (
    <>
      <PageHeader
        title={title}
        description={description}
        aside={<span role="status">{status}</span>}
      />
      <div className="flex flex-wrap items-end gap-3">
        <Field className="w-auto min-w-64 flex-1">
          <FieldLabel htmlFor="marketSearch">Objet</FieldLabel>
          <Input id="marketSearch" type="search" placeholder={placeholder} value={searchText} onChange={(event) => setSearchText(event.currentTarget.value)} />
        </Field>
        {categories.length > 1 ? (
          <Field className="w-auto">
            <FieldLabel htmlFor="marketCategory">Catégorie</FieldLabel>
            <NativeSelect
              id="marketCategory"
              value={category.value}
              onChange={(event) => {
                const value = event.currentTarget.value;
                onSearch({ cat: value === categories[0].value ? undefined : value, type: undefined, page: undefined });
              }}
            >
              {categories.map((entry) => (
                <NativeSelectOption key={entry.value} value={entry.value}>
                  {entry.label}
                </NativeSelectOption>
              ))}
            </NativeSelect>
          </Field>
        ) : null}
        <Field className="w-auto">
          <FieldLabel htmlFor="marketType">Type d’objet</FieldLabel>
          <NativeSelect
            id="marketType"
            value={type ? String(type) : ""}
            disabled={!categoryTypes.length}
            onChange={(event) => onSearch({ type: Number(event.currentTarget.value) || undefined, page: undefined })}
          >
            <NativeSelectOption value="">Tous les types</NativeSelectOption>
            {[...categoryTypes]
              .map((entry) => ({ id: entry.id, name: localizedName(entry.name) || `Type ${entry.id}` }))
              .sort((a, b) => a.name.localeCompare(b.name, "fr"))
              .map((entry) => (
                <NativeSelectOption key={entry.id} value={String(entry.id)}>
                  {entry.name}
                </NativeSelectOption>
              ))}
          </NativeSelect>
        </Field>
        {failed ? (
          <Button
            variant="outline"
            onClick={() => {
              if (types.isError) types.refetch();
              results.refetch();
            }}
          >
            Réessayer
          </Button>
        ) : null}
      </div>

      {selected ? <MarketDetail key={selected.id} item={selected} typeName={typeNames.get(selected.typeId ?? -1)} onClose={() => setSelected(null)} /> : null}

      <Card className="py-0">
        <Table aria-label="Catalogue des objets">
          <TableHeader>
            <TableRow>
              <TableHead>Objet</TableHead>
              <TableHead>Type</TableHead>
              <TableHead>Niveau</TableHead>
              <TableHead>Prix HDV (k/u)</TableHead>
              <TableHead>Coût de craft (k)</TableHead>
            </TableRow>
          </TableHeader>
          <TableBody>
            {(results.data?.data ?? []).map((item) => (
              <MarketRow key={item.id} item={item} typeName={typeNames.get(item.typeId ?? -1) || localizedName(item.type?.name) || "–"} onOpen={() => setSelected(item)} />
            ))}
            {results.data && !results.data.data.length ? <EmptyRow colSpan={5}>Aucun objet trouvé.</EmptyRow> : null}
          </TableBody>
        </Table>
      </Card>
      {pageCount > 1 ? (
        <div className="flex items-center gap-3">
          <Button variant="outline" disabled={page === 0} onClick={() => setPage(page - 1)}>
            Précédent
          </Button>
          <span className="text-sm text-muted-foreground">
            Page {page + 1} / {pageCount}
          </span>
          <Button variant="outline" disabled={page + 1 >= pageCount} onClick={() => setPage(page + 1)}>
            Suivant
          </Button>
        </div>
      ) : null}
    </>
  );
}

function MarketRow({ item, typeName, onOpen }: { item: DofusItem; typeName: string; onOpen: () => void }) {
  const name = itemName(item);
  const price = usePrice(item.id);
  const readPrice = usePriceReader();
  const recipe = useQuery(recipeQuery(item));
  const cost = recipe.data ? calculateRecipeCost(recipe.data, readPrice) : null;
  let craftCost = "–";
  let craftTitle: string | undefined;
  if (item.hasRecipe) {
    if (recipe.isPending) craftCost = "…";
    else if (recipe.isError) craftCost = "Indisponible";
    else if (cost?.missing === recipe.data?.length) {
      craftCost = "Prix manquants";
    } else if (cost?.missing) {
      craftCost = `≥ ${formatMarketPrice(cost.total)}`;
      craftTitle = `${cost.missing} prix ${plural(cost.missing, "manquant")}`;
    } else if (cost) craftCost = formatMarketPrice(cost.total);
  }
  return (
    <TableRow>
      <TableCell>
        <div className="flex items-center gap-2">
          <button type="button" className="flex items-center gap-2 text-left font-medium hover:underline" onClick={onOpen}>
            <ItemIcon item={item} />
            {name}
          </button>
          <Button variant="ghost" size="icon-xs" aria-label={`Copier ${name}`} title="Copier le nom" onClick={() => copyText(name)}>
            <CopyIcon />
          </Button>
        </div>
      </TableCell>
      <TableCell>{typeName}</TableCell>
      <TableCell>{item.level ?? "–"}</TableCell>
      <TableCell className="tabular-nums">{formatMarketPrice(price)}</TableCell>
      <TableCell className={craftTitle ? "tabular-nums text-muted-foreground" : "tabular-nums"} title={craftTitle}>
        {craftCost}
      </TableCell>
    </TableRow>
  );
}

function MarketDetail({ item, typeName, onClose }: { item: DofusItem; typeName?: string; onClose: () => void }) {
  const heading = useRef<HTMLHeadingElement>(null);
  const ocrReady = useOcrStore((state) => Boolean(state.result) && !state.loading);
  const readPrice = usePriceReader();
  const recipe = useQuery(recipeQuery(item));

  useEffect(() => heading.current?.focus(), []);

  const cost = recipe.data ? calculateRecipeCost(recipe.data, readPrice) : null;
  let recipeStatus = "Aucune recette.";
  if (item.hasRecipe) {
    if (recipe.isPending) recipeStatus = "Chargement de la recette…";
    else if (recipe.isError) recipeStatus = "Recette indisponible. Rouvre l’objet pour réessayer.";
    else if (cost?.missing)
      recipeStatus = `Coût incomplet · ${cost.missing} prix ${plural(cost.missing, "manquant")} · Sous-total connu ${formatMarketPrice(cost.total)} k`;
    else if (cost) recipeStatus = `Coût de craft · ${formatMarketPrice(cost.total)} k`;
  }

  return (
    <Card aria-labelledby="marketItemName">
      <CardContent className="flex flex-col gap-4">
        <div className="flex items-start justify-between gap-3">
          <div className="flex flex-col gap-1">
            <h3 id="marketItemName" ref={heading} tabIndex={-1} className="flex items-center gap-2 text-lg font-semibold outline-none">
              <ItemIcon item={item} />
              <CopyName name={itemName(item)} />
            </h3>
            <p className="text-sm text-muted-foreground">
              {[localizedName(item.type?.name) || typeName, item.level != null ? `Niv. ${item.level}` : "", `n°${item.id}`].filter(Boolean).join(" · ")}
            </p>
          </div>
          <Button variant="outline" onClick={onClose}>
            <XIcon data-icon="inline-start" />
            Fermer
          </Button>
        </div>
        <div className="flex flex-wrap items-end gap-3">
          <Field className="w-auto">
            <FieldLabel htmlFor="marketItemPrice">Prix HDV (k/u)</FieldLabel>
            <PriceInput id="marketItemPrice" itemId={item.id} className="w-40" />
          </Field>
          {ocrReady ? (
            <Button variant="outline" onClick={() => associateOcrItem(item)}>
              <ScanTextIcon data-icon="inline-start" />
              Associer à la capture
            </Button>
          ) : null}
          {item.hasRecipe ? (
            <Button
              variant="outline"
              onClick={() => {
                addToCraftList(item);
                toast.success(`Ajouté à la liste de craft · ${itemName(item)}`);
              }}
            >
              <ListPlusIcon data-icon="inline-start" />
              Ajouter à la liste de craft
            </Button>
          ) : null}
        </div>
        <p className="text-sm text-muted-foreground" role="status">
          {recipeStatus}
        </p>
        {recipe.data && cost ? (
          <Table aria-label="Ingrédients de la recette">
            <TableHeader>
              <TableRow>
                <TableHead>Ingrédient</TableHead>
                <TableHead>Quantité</TableHead>
                <TableHead>Prix HDV (k/u)</TableHead>
                <TableHead>Sous-total</TableHead>
              </TableRow>
            </TableHeader>
            <TableBody>
              {recipe.data.map((ingredient, index) => {
                const name = itemName(ingredient.item);
                const subtotal = cost.subtotals[index] ?? null;
                return (
                  <TableRow key={ingredient.id}>
                    <TableCell>
                      <div className="flex items-center gap-2">
                        <ItemIcon item={ingredient.item} />
                        <CopyName name={name} />
                      </div>
                    </TableCell>
                    <TableCell className="tabular-nums">{formatQuantity(ingredient.quantity)}</TableCell>
                    <TableCell>
                      <PriceInput itemId={ingredient.id} aria-label={`Prix unitaire · ${name}`} />
                    </TableCell>
                    <TableCell className="tabular-nums">{subtotal === null ? "Prix manquant" : `${formatMarketPrice(subtotal)} k`}</TableCell>
                  </TableRow>
                );
              })}
            </TableBody>
          </Table>
        ) : null}
      </CardContent>
    </Card>
  );
}
