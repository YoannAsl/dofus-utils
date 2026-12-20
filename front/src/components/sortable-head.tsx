import { ArrowDownIcon, ArrowUpDownIcon, ArrowUpIcon } from "lucide-react";
import type { ReactNode } from "react";
import { TableHead } from "@/components/ui/table";
import { nextSort, type SortState } from "@/lib/table-sort";
import { cn } from "@/lib/utils";

export function SortableHead<Key extends string>({
  column,
  sort,
  onSort,
  align = "left",
  children,
}: {
  column: Key;
  sort: SortState<Key> | null;
  onSort: (sort: SortState<Key>) => void;
  align?: "left" | "right";
  children: ReactNode;
}) {
  const direction = sort?.key === column ? sort.direction : null;
  const Icon = direction === "asc" ? ArrowUpIcon : direction === "desc" ? ArrowDownIcon : ArrowUpDownIcon;
  return (
    <TableHead className={cn(align === "right" && "text-right")} aria-sort={direction === "asc" ? "ascending" : direction === "desc" ? "descending" : "none"}>
      <button
        type="button"
        onClick={() => onSort(nextSort(sort, column))}
        className={cn(
          "inline-flex cursor-pointer items-center gap-1 rounded-sm font-medium outline-none focus-visible:ring-2 focus-visible:ring-ring",
          align === "right" && "flex-row-reverse",
        )}
      >
        {children}
        <Icon className={cn("size-3.5 shrink-0", !direction && "opacity-50")} aria-hidden />
      </button>
    </TableHead>
  );
}
