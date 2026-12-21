export type SortDirection = "asc" | "desc";
export type SortValue = string | number | null;

export interface SortState<Key extends string> {
  key: Key;
  direction: SortDirection;
}

export function nextSort<Key extends string>(current: SortState<Key> | null, key: Key): SortState<Key> {
  return current?.key === key ? { key, direction: current.direction === "asc" ? "desc" : "asc" } : { key, direction: "asc" };
}

export function sortRows<Row, Key extends string>(rows: readonly Row[], sort: SortState<Key> | null, value: (row: Row, key: Key) => SortValue): Row[] {
  if (!sort) return [...rows];
  const sign = sort.direction === "asc" ? 1 : -1;
  return rows
    .map((row, index) => ({ row, index, value: value(row, sort.key) }))
    .sort((a, b) => {
      if (a.value === null || b.value === null) return a.value === b.value ? a.index - b.index : a.value === null ? 1 : -1;
      const order = typeof a.value === "number" && typeof b.value === "number" ? a.value - b.value : String(a.value).localeCompare(String(b.value), "fr", { sensitivity: "base", numeric: true });
      return order ? order * sign : a.index - b.index;
    })
    .map(({ row }) => row);
}
