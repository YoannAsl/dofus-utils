import { toast } from "sonner";
import { create } from "zustand";
import { isBreedingFuel } from "@/lib/breeding";
import { findMarketOcrItems, itemName, type DofusItem } from "@/lib/dofusdb";
import { formatMarketPrice } from "@/lib/format";
import { getOcrApplyPrice, getOcrMarketPrice, type OcrResult } from "@/lib/pricing";
import { parsePrice } from "@/lib/prices";
import { findRuneByOcrName, runeById, type Rune } from "@/lib/runes";
import { readStorageString, writeStorage } from "@/lib/storage";
import { getPrice, setPrice } from "@/stores/prices";

const OCR_API_PATH = "/api/ocr";
const OCR_HEALTH_PATH = "/api/health";
const OCR_CAPTURES_PATH = "/api/captures";
const OCR_CAPTURE_CURSOR_KEY = "dofus-ocr-capture-cursor";

export type OcrTarget = Rune | DofusItem;

interface OcrState {
  collapsed: boolean;
  loading: boolean;
  pending: boolean;
  result: OcrResult | null;
  previewUrl: string | null;
  targetId: string;
  items: DofusItem[];
  priceInput: string;
}

export const useOcrStore = create<OcrState>(() => ({
  collapsed: false,
  loading: false,
  pending: false,
  result: null,
  previewUrl: null,
  targetId: "",
  items: [],
  priceInput: "",
}));

const set = useOcrStore.setState;
let requestToken = 0;
let deferredCaptureId: string | null = null;

interface ImageHandler {
  read: (file: File | Blob) => void;
  captures: boolean;
}

let imageHandler: ImageHandler | null = null;

export function setImagePasteHandler(read: (file: File | Blob) => void, { captures = false } = {}) {
  const handler = { read, captures };
  imageHandler = handler;
  return () => {
    if (imageHandler === handler) imageHandler = null;
  };
}

export function handlePastedImage(file: File | Blob) {
  if (imageHandler) imageHandler.read(file);
  else processOcrImage(file);
}

export function getOcrTarget(state: OcrState): OcrTarget | null {
  return runeById.get(state.targetId) ?? state.items.find((item) => String(item.id) === state.targetId) ?? null;
}

export function getOcrItemPrice(result: OcrResult | null, id: string) {
  if (!isBreedingFuel(id)) return getOcrMarketPrice(result);
  const singleLot = result?.lots?.find((lot) => Number(lot.quantity) === 1);
  return parsePrice(singleLot?.total_price);
}

export function setOcrCollapsed(collapsed: boolean) {
  set({ collapsed });
}

export function setOcrPriceInput(priceInput: string) {
  set({ priceInput });
}

export function changeOcrTarget(id: string) {
  const { result, targetId, priceInput } = useOcrStore.getState();
  const refill = isBreedingFuel(id) !== isBreedingFuel(targetId);
  set({ targetId: id, priceInput: refill ? String(getOcrItemPrice(result, id) ?? "") : priceInput });
}

function acknowledgeCapture() {
  if (!deferredCaptureId) return;
  writeStorage(OCR_CAPTURE_CURSOR_KEY, deferredCaptureId);
  deferredCaptureId = null;
}

function applyPrice(target: OcrTarget, price: number) {
  const id = String(target.id);
  const previous = getPrice(id);
  setPrice(id, price);
  acknowledgeCapture();
  set({ pending: false });
  toast.success(`${itemName(target)} : ${formatMarketPrice(price)} k/u enregistré`, {
    action: { label: "Annuler", onClick: () => setPrice(id, previous) },
  });
}

export function applySelectedOcrPrice() {
  const state = useOcrStore.getState();
  const target = getOcrTarget(state);
  if (state.loading || !target || !state.result) return;
  const price = runeById.has(state.targetId) ? getOcrApplyPrice(state.result) : parsePrice(state.priceInput);
  if (price) applyPrice(target, price);
}

export function associateOcrItem(item: DofusItem) {
  const { result, loading, items } = useOcrStore.getState();
  if (!result || loading) return;
  set({ items: [item, ...items.filter((entry) => entry.id !== item.id)], pending: true, collapsed: false });
  changeOcrTarget(String(item.id));
}

export function dismissOcrCapture() {
  const { previewUrl } = useOcrStore.getState();
  acknowledgeCapture();
  if (previewUrl) URL.revokeObjectURL(previewUrl);
  set({ pending: false, result: null, targetId: "", items: [], previewUrl: null });
}

export function isImageFile(file: File | Blob | null | undefined): file is File | Blob {
  if (!file) return false;
  return file.type.startsWith("image/") || /\.(png|jpe?g|webp|bmp)$/i.test((file as File).name || "");
}

async function readJsonResponse(response: Response) {
  const text = await response.text();
  let payload: Record<string, unknown> | null = null;
  try {
    payload = text ? JSON.parse(text) : {};
  } catch {
    payload = null;
  }
  if (!response.ok) throw new Error(String(payload?.error || `erreur HTTP ${response.status}`));
  if (!payload) throw new Error("reponse OCR invalide");
  return payload;
}

async function assertServerReady() {
  let response: Response;
  try {
    response = await fetch(OCR_HEALTH_PATH, { cache: "no-store" });
  } catch {
    throw new Error("serveur OCR indisponible; relance start.ps1");
  }
  if (!response.ok) throw new Error("serveur OCR obsolète; arrête l'ancien serveur puis relance start.ps1");
  const payload = await readJsonResponse(response);
  if (!payload?.ok) throw new Error("serveur OCR invalide; relance start.ps1");
}

export async function processOcrImage(file: File | Blob) {
  if (!isImageFile(file)) {
    toast.error("Image requise pour lire une capture HDV.");
    return false;
  }

  const token = ++requestToken;
  const { previewUrl } = useOcrStore.getState();
  if (previewUrl) URL.revokeObjectURL(previewUrl);
  set({
    collapsed: false,
    loading: true,
    pending: false,
    result: null,
    targetId: "",
    items: [],
    priceInput: "",
    previewUrl: URL.createObjectURL(file),
  });

  try {
    await assertServerReady();
    const response = await fetch(OCR_API_PATH, {
      method: "POST",
      headers: { "Content-Type": file.type || "application/octet-stream" },
      body: file,
    });
    const result = (await readJsonResponse(response)) as OcrResult;
    if (token !== requestToken) return false;

    const matchedRune = findRuneByOcrName(result.item_name);
    const matchedItems = matchedRune ? [] : await findMarketOcrItems(result.item_name).catch(() => []);
    if (token !== requestToken) return false;

    const target: OcrTarget | null = matchedRune ?? (matchedItems.length === 1 ? matchedItems[0]! : null);
    const targetId = target ? String(target.id) : "";
    const marketPrice = getOcrItemPrice(result, targetId);
    set({
      result,
      pending: true,
      items: matchedItems,
      targetId,
      priceInput: String(marketPrice ?? ""),
    });

    const price = matchedRune ? getOcrApplyPrice(result) : marketPrice;
    if (target && price && !result.warnings?.length) applyPrice(target, price);
  } catch (error) {
    if (token !== requestToken) return false;
    set({ result: null, targetId: "" });
    toast.error(`Capture illisible : ${(error as Error).message}`);
  } finally {
    if (token === requestToken) set({ loading: false });
  }
  return true;
}

export function startCapturePolling() {
  let timer: ReturnType<typeof setTimeout> | undefined;
  let stopped = false;

  async function poll() {
    try {
      const { loading, pending } = useOcrStore.getState();
      if (loading || pending) return;
      acknowledgeCapture();
      const cursor = readStorageString(OCR_CAPTURE_CURSOR_KEY) || "";
      const response = await fetch(`${OCR_CAPTURES_PATH}?after=${encodeURIComponent(cursor)}`, { cache: "no-store" });
      if (response.status !== 200) return;
      const captureId = response.headers.get("X-Capture-Id");
      if (!captureId) return;
      const image = await response.blob();
      if (imageHandler?.captures) {
        writeStorage(OCR_CAPTURE_CURSOR_KEY, captureId);
        imageHandler.read(image);
        return;
      }
      const state = useOcrStore.getState();
      if (!state.loading && !state.pending && (await processOcrImage(image))) {
        deferredCaptureId = captureId;
        if (!useOcrStore.getState().pending) acknowledgeCapture();
      }
    } catch {
    } finally {
      if (!stopped) timer = setTimeout(poll, 1000);
    }
  }

  poll();
  return () => {
    stopped = true;
    clearTimeout(timer);
  };
}
