import { create } from "zustand";
import { trackReading, type FmReading, type TrackedItem } from "@/lib/smithmagic";

const SMITHMAGIC_PATH = "/api/smithmagic";
const RETRY_MS = 3000;

export type ForgeStatus = "connecting" | "watching" | "no-window" | "no-forge" | "offline" | "error";

interface SmithmagicState {
  status: ForgeStatus;
  detail: string;
  item: TrackedItem | null;
}

export const useSmithmagicStore = create<SmithmagicState>(() => ({ status: "connecting", detail: "", item: null }));

function toStatus(status: string): ForgeStatus {
  if (status === "watching" || status === "no-window" || status === "no-forge") return status;
  if (status.startsWith("error")) return "error";
  return "connecting";
}

export interface ForgeUpdate {
  status: ForgeStatus;
  detail: string;
  reading: FmReading | null;
}

export function watchForge(onUpdate: (update: ForgeUpdate) => void) {
  const controller = new AbortController();
  void (async () => {
    let cursor = "";
    while (!controller.signal.aborted) {
      try {
        const response = await fetch(`${SMITHMAGIC_PATH}?after=${encodeURIComponent(cursor)}`, { cache: "no-store", signal: controller.signal });
        if (!response.ok) throw new Error(`HTTP ${response.status}`);
        const payload = (await response.json()) as { cursor: string; status: string; reading: FmReading | null };
        if (controller.signal.aborted) return;
        cursor = payload.cursor;
        onUpdate({ status: toStatus(payload.status), detail: payload.status, reading: payload.reading });
      } catch (error) {
        if (controller.signal.aborted) return;
        onUpdate({ status: "offline", detail: (error as Error).message, reading: null });
        await new Promise((resolve) => setTimeout(resolve, RETRY_MS));
      }
    }
  })();
  return () => controller.abort();
}

export const FORGE_STATUS_TEXT: Record<ForgeStatus, string> = {
  connecting: "Connexion…",
  watching: "Lecture en cours",
  "no-window": "Dofus n’est pas au premier plan",
  "no-forge": "Atelier de forgemagie introuvable",
  offline: "Serveur injoignable",
  error: "Erreur de lecture",
};

export function startForgeWatch() {
  return watchForge(({ status, detail, reading }) =>
    useSmithmagicStore.setState((state) => ({ status, detail, item: reading ? trackReading(state.item, reading) : state.item })),
  );
}
