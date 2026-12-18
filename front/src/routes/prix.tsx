import { createFileRoute, useNavigate } from "@tanstack/react-router";
import { useCallback } from "react";
import { catalogSearch, MarketCatalog, type CatalogCategory, type CatalogSearch } from "@/components/market-catalog";

const CATEGORIES = [
  { value: "all", label: "Ressources et consommables", categoryIds: [1, 2] },
  { value: "2", label: "Ressources et runes", categoryIds: [2] },
  { value: "1", label: "Consommables", categoryIds: [1] },
] as const satisfies readonly [CatalogCategory, ...CatalogCategory[]];

export const Route = createFileRoute("/prix")({
  validateSearch: catalogSearch(CATEGORIES),
  component: ResourcesPage,
});

function ResourcesPage() {
  const navigate = useNavigate({ from: Route.fullPath });
  const onSearch = useCallback(
    (changes: Partial<CatalogSearch>, replace?: boolean) => navigate({ search: (prev) => ({ ...prev, ...changes }), replace }),
    [navigate],
  );
  return (
    <MarketCatalog
      title="Prix des ressources"
      description="Ressources, runes et consommables. Clique sur un nom pour voir le prix et la recette."
      placeholder="Bois de Frêne, Rune Pa Fo…"
      categories={CATEGORIES}
      search={Route.useSearch()}
      onSearch={onSearch}
    />
  );
}
