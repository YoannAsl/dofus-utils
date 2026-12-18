import { DownloadIcon, ImageIcon, SlidersHorizontalIcon, Trash2Icon, UploadIcon } from "lucide-react";
import { useRef, useState } from "react";
import { toast } from "sonner";
import {
  AlertDialog,
  AlertDialogAction,
  AlertDialogCancel,
  AlertDialogContent,
  AlertDialogDescription,
  AlertDialogFooter,
  AlertDialogHeader,
  AlertDialogTitle,
} from "@/components/ui/alert-dialog";
import { Button } from "@/components/ui/button";
import { Popover, PopoverContent, PopoverTrigger } from "@/components/ui/popover";
import { mergeBrisageEntries, mergeShatterCoefficients, useBrisageStore } from "@/stores/brisage";
import { firstImageFile } from "@/components/capture-tray";
import { processOcrImage } from "@/stores/ocr";
import { clearPrices, mergePrices, priceSnapshot } from "@/stores/prices";
import { mergeTradeEntries, useTradeStore } from "@/stores/trades";

function exportPrices() {
  const { entries, coefficients } = useBrisageStore.getState();
  const payload = {
    exportedAt: new Date().toISOString(),
    source: "Atelier Dofus",
    ...priceSnapshot(),
    brisages: entries,
    brisageCoefficients: coefficients,
    trades: useTradeStore.getState().entries,
  };
  const url = URL.createObjectURL(new Blob([JSON.stringify(payload, null, 2)], { type: "application/json" }));
  const link = document.createElement("a");
  link.href = url;
  link.download = "prix-dofus.json";
  link.click();
  URL.revokeObjectURL(url);
}

async function importPrices(file: File) {
  try {
    const payload = JSON.parse(await file.text());
    if (!payload || typeof payload !== "object") throw new Error("not an object");
    mergePrices(payload);
    mergeBrisageEntries(payload.brisages);
    mergeShatterCoefficients(payload.brisageCoefficients);
    mergeTradeEntries(payload.trades);
    toast.success("Prix importés.");
  } catch {
    toast.error("Import impossible: le fichier JSON n'est pas valide.");
  }
}

export function PriceTools() {
  const fileInput = useRef<HTMLInputElement>(null);
  const captureInput = useRef<HTMLInputElement>(null);
  const [confirmReset, setConfirmReset] = useState(false);
  const [menuOpen, setMenuOpen] = useState(false);

  return (
    <>
      <Popover open={menuOpen} onOpenChange={setMenuOpen}>
        <PopoverTrigger asChild>
          <Button variant="outline">
            <SlidersHorizontalIcon data-icon="inline-start" />
            Gérer les prix
          </Button>
        </PopoverTrigger>
        <PopoverContent align="end" className="flex w-auto flex-col gap-1 p-1.5">
          <Button variant="ghost" className="justify-start" onClick={() => {
              setMenuOpen(false);
              captureInput.current?.click();
            }}
          >
            <ImageIcon data-icon="inline-start" />
            Lire une capture HDV
            <kbd className="ml-auto pl-4 font-sans text-xs text-muted-foreground">Ctrl+V</kbd>
          </Button>
          <Button variant="ghost" className="justify-start" onClick={exportPrices}>
            <DownloadIcon data-icon="inline-start" />
            Exporter
          </Button>
          <Button variant="ghost" className="justify-start" onClick={() => fileInput.current?.click()}>
            <UploadIcon data-icon="inline-start" />
            Importer
          </Button>
          <Button variant="ghost" className="justify-start text-destructive hover:text-destructive" onClick={() => setConfirmReset(true)}>
            <Trash2Icon data-icon="inline-start" />
            Effacer
          </Button>
        </PopoverContent>
      </Popover>
      <input
        ref={fileInput}
        type="file"
        accept="application/json"
        hidden
        onChange={(event) => {
          const file = event.currentTarget.files?.[0];
          if (file) importPrices(file);
          event.currentTarget.value = "";
        }}
      />
      <input
        ref={captureInput}
        type="file"
        accept="image/*"
        hidden
        onChange={(event) => {
          const file = firstImageFile(event.currentTarget.files);
          if (file) processOcrImage(file);
          event.currentTarget.value = "";
        }}
      />
      <AlertDialog open={confirmReset} onOpenChange={setConfirmReset}>
        <AlertDialogContent>
          <AlertDialogHeader>
            <AlertDialogTitle>Effacer tous les prix saisis ?</AlertDialogTitle>
            <AlertDialogDescription>
              Le suivi des brisages et des ventes est conservé.
            </AlertDialogDescription>
          </AlertDialogHeader>
          <AlertDialogFooter>
            <AlertDialogCancel>Annuler</AlertDialogCancel>
            <AlertDialogAction
              variant="destructive"
              onClick={() => {
                clearPrices();
                toast.success("Prix effacés.");
              }}
            >
              Effacer les prix
            </AlertDialogAction>
          </AlertDialogFooter>
        </AlertDialogContent>
      </AlertDialog>
    </>
  );
}
