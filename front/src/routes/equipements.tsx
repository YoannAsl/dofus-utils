import { createFileRoute, useNavigate } from "@tanstack/react-router";
import { useCallback } from "react";
import { catalogSearch, MarketCatalog, type CatalogCategory, type CatalogSearch } from "@/components/market-catalog";
import { EQUIPMENT_CATEGORY_ID } from "@/lib/dofusdb";

const CATEGORIES = [{ value: "equipment", label: "Équipements", categoryIds: [EQUIPMENT_CATEGORY_ID] }] as const satisfies readonly [
  CatalogCategory,
  ...CatalogCategory[],
];

export const Route = createFileRoute("/equipements")({
  validateSearch: catalogSearch(CATEGORIES),
  component: EquipmentPage,
});

function EquipmentPage() {
  const navigate = useNavigate({ from: Route.fullPath });
  const onSearch = useCallback(
    (changes: Partial<CatalogSearch>, replace?: boolean) => navigate({ search: (prev) => ({ ...prev, ...changes }), replace }),
    [navigate],
  );
  return (
    <MarketCatalog
      title="Prix des équipements et coûts de craft"
      description="Clique sur un nom pour voir le prix et la recette."
      placeholder="Gelano, Amulette du Bouftou…"
      categories={CATEGORIES}
      search={Route.useSearch()}
      onSearch={onSearch}
    />
  );
}
