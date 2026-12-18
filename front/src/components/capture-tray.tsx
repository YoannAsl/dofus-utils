import { ChevronDownIcon, LoaderCircleIcon, TriangleAlertIcon, XIcon } from "lucide-react";
import { useState } from "react";
import { Button } from "@/components/ui/button";
import { Dialog, DialogContent, DialogTitle } from "@/components/ui/dialog";
import { Input } from "@/components/ui/input";
import { ItemSearch } from "@/components/item-search";
import { itemName, searchItemsByName } from "@/lib/dofusdb";
import { formatMarketPrice, formatMoney, formatQuantity } from "@/lib/format";
import { getOcrApplyPrice } from "@/lib/pricing";
import { parsePrice } from "@/lib/prices";
import { runeById } from "@/lib/runes";
import { cn } from "@/lib/utils";
import {
  applySelectedOcrPrice,
  associateOcrItem,
  changeOcrTarget,
  dismissOcrCapture,
  getOcrItemPrice,
  getOcrTarget,
  isImageFile,
  setOcrCollapsed,
  setOcrPriceInput,
  useOcrStore,
} from "@/stores/ocr";

export function firstImageFile(files: FileList | null | undefined) {
  return Array.from(files ?? []).find(isImageFile) ?? null;
}

const TRAY = "fixed right-3 bottom-3 z-40 motion-safe:animate-in motion-safe:fade-in motion-safe:slide-in-from-bottom-3 motion-safe:duration-200";

export function CaptureTray() {
  const state = useOcrStore();
  const [zoomed, setZoomed] = useState(false);
  const { result, targetId, loading, previewUrl } = state;

  if (loading) {
    return (
      <div role="status" className={cn(TRAY, "flex items-center gap-2 rounded-full border bg-popover py-1.5 pr-4 pl-1.5 text-sm shadow-lg")}>
        {previewUrl ? <img src={previewUrl} alt="" className="size-7 rounded-full object-cover" /> : null}
        <LoaderCircleIcon className="size-4 animate-spin text-muted-foreground" aria-hidden />
        Lecture de la capture…
      </div>
    );
  }
  if (!state.pending || !result) return null;

  const target = getOcrTarget(state);
  const isRune = runeById.has(targetId);
  const detectedPrice = isRune ? getOcrApplyPrice(result) : getOcrItemPrice(result, targetId);
  const price = isRune ? detectedPrice : parsePrice(state.priceInput);
  const catalogueItems = state.items.filter((item) => !runeById.has(String(item.id)));
  const lots = Array.isArray(result.lots) ? result.lots : [];
  const readName = result.item_name?.trim();

  let title = "Prix à enregistrer";
  if (!target) title = "Objet non reconnu";
  else if (!detectedPrice) title = "Prix non lu";
  else if (result.warnings?.length) title = "Lots à vérifier";

  if (state.collapsed) {
    return (
      <button
        type="button"
        onClick={() => setOcrCollapsed(false)}
        className={cn(
          TRAY,
          "flex max-w-[calc(100vw-1.5rem)] items-center gap-2 rounded-full border bg-popover py-1.5 pr-4 pl-1.5 text-sm shadow-lg transition-colors hover:bg-muted focus-visible:ring-3 focus-visible:ring-ring/50 focus-visible:outline-none",
        )}
      >
        {previewUrl ? <img src={previewUrl} alt="" className="size-7 shrink-0 rounded-full object-cover" /> : null}
        <TriangleAlertIcon className="size-4 shrink-0 text-warning" aria-hidden />
        <span className="font-medium">{title}</span>
        {readName ? <span className="truncate text-muted-foreground">{readName}</span> : null}
      </button>
    );
  }

  return (
    <section
      aria-labelledby="captureTrayTitle"
      className={cn(TRAY, "flex w-[22rem] max-w-[calc(100vw-1.5rem)] flex-col gap-3 rounded-xl border bg-popover p-3 text-popover-foreground shadow-lg")}
    >
      <header className="flex items-start gap-3">
        {previewUrl ? (
          <button
            type="button"
            onClick={() => setZoomed(true)}
            title="Agrandir la capture"
            className="h-14 w-20 shrink-0 overflow-hidden rounded-md border bg-muted focus-visible:ring-3 focus-visible:ring-ring/50 focus-visible:outline-none"
          >
            <img src={previewUrl} alt="Capture HDV" className="size-full object-cover object-top" />
          </button>
        ) : null}
        <div className="flex min-w-0 flex-1 flex-col gap-0.5">
          <h2 id="captureTrayTitle" className="flex items-center gap-1.5 text-sm font-semibold">
            <TriangleAlertIcon className="size-4 shrink-0 text-warning" aria-hidden />
            {title}
          </h2>
          <p className="line-clamp-2 text-sm break-words text-muted-foreground" title={readName}>
            {readName || "Nom illisible sur la capture."}
          </p>
        </div>
        <div className="-mt-1 -mr-1 flex shrink-0">
          <Button variant="ghost" size="icon-sm" aria-label="Réduire" title="Réduire" onClick={() => setOcrCollapsed(true)}>
            <ChevronDownIcon />
          </Button>
          <Button variant="ghost" size="icon-sm" aria-label="Ignorer la capture" title="Ignorer la capture" onClick={dismissOcrCapture}>
            <XIcon />
          </Button>
        </div>
      </header>

      <form
        className="flex flex-col gap-2"
        onSubmit={(event) => {
          event.preventDefault();
          applySelectedOcrPrice();
        }}
      >
        <TargetSearch key={`${previewUrl}:${targetId}`} initial={target ? itemName(target) : (readName ?? "")} />
        {!target && catalogueItems.length ? (
          <div className="flex flex-wrap gap-1.5" aria-label="Objets proches">
            {catalogueItems.slice(0, 4).map((item) => (
              <Button key={item.id} type="button" variant="outline" size="xs" onClick={() => changeOcrTarget(String(item.id))}>
                {itemName(item)}
              </Button>
            ))}
          </div>
        ) : null}
        <div className="flex gap-2">
          {isRune ? (
            <p className="flex h-8 flex-1 items-center text-sm tabular-nums">{detectedPrice ? `${formatMarketPrice(detectedPrice)} k/u` : "Aucun lot lisible"}</p>
          ) : (
            <Input
              aria-label="Prix unitaire (k/u)"
              placeholder="Prix unitaire (k/u)"
              className="flex-1 tabular-nums"
              inputMode="numeric"
              autoComplete="off"
              value={state.priceInput}
              onChange={(event) => setOcrPriceInput(event.currentTarget.value)}
              onBlur={(event) => {
                const parsed = parsePrice(event.currentTarget.value);
                if (parsed !== null) setOcrPriceInput(String(parsed));
              }}
            />
          )}
          <Button type="submit" disabled={!price || !target}>
            Enregistrer
          </Button>
        </div>
      </form>

      {lots.length ? (
        <ul className="flex flex-wrap gap-x-3 gap-y-0.5 text-xs text-muted-foreground tabular-nums" aria-label="Lots lus">
          {lots.map((lot, index) => (
            <li key={index}>
              <span className="font-medium text-foreground">×{formatQuantity(lot.quantity)}</span> {formatMoney(lot.total_price)} k
            </li>
          ))}
        </ul>
      ) : null}

      {previewUrl ? (
        <Dialog open={zoomed} onOpenChange={setZoomed}>
          <DialogContent className="sm:max-w-4xl">
            <DialogTitle className="sr-only">Capture HDV</DialogTitle>
            <img src={previewUrl} alt="Capture HDV" className="max-h-[80vh] w-full object-contain" />
          </DialogContent>
        </Dialog>
      ) : null}
    </section>
  );
}

function TargetSearch({ initial }: { initial: string }) {
  const [value, setValue] = useState(initial);
  return (
    <>
      <label htmlFor="captureTarget" className="sr-only">
        Objet
      </label>
      <ItemSearch
      id="captureTarget"
      scope="capture-target"
      search={searchItemsByName}
      emptyLabel="Aucun objet trouvé."
      placeholder="Tape le nom de l’objet…"
      value={value}
      onValueChange={setValue}
      onSelect={associateOcrItem}
      />
    </>
  );
}
