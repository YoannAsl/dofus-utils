import { toast } from "sonner";
import { create } from "zustand";
import type { MountFamilyId } from "@/lib/mounts/types";
import { countEntries, countWork, describeCounts, type EntryCounts, type SharedData, type WorkCounts } from "@/lib/shared-data";
import { loadStoredBrisages, priceUnpricedRunes, replaceBrisages } from "@/stores/brisage";
import { loadStoredPrices, replacePrices } from "@/stores/prices";
import { acknowledgeChanges, pendingChanges, readLink, saveSharedSnapshot, updateLink, whenRecorded } from "@/stores/shared-outbox";
import { browserWork, publishWork, shareStableOfThisBrowser } from "@/stores/shared-work";
import { loadStoredTrades, replaceTrades } from "@/stores/trades";

const DATA_PATH = "/api/data";
const MERGE_PATH = "/api/data/merge";
const POLL_MS = 2000;
const UNAVAILABLE_POLL_MS = 10000;
const REQUEST_TIMEOUT_MS = 15000;
const FLUSH_LOCK = "atelier-dofus-shared-data";

export type SharedProblem = "missing" | "version" | "unreadable" | "busy" | "server";

interface SharedState {
  linked: boolean;
  problem: SharedProblem | null;
}

type DataAnswer = { available: true; revision: string; data?: SharedData } | { available: false; reason: SharedProblem };
type MergePart = "log" | "work";
type MergeAnswer = { state: "merged"; added: Partial<EntryCounts & WorkCounts>; skipped: number; kept?: MountFamilyId[] } | { state: "confirm"; added: Partial<EntryCounts & WorkCounts> } | { state: "already" };

export const useSharedStore = create<SharedState>(() => ({ linked: readLink().linked, problem: null }));

class Unavailable extends Error {
  constructor(readonly reason: SharedProblem) {
    super(reason);
  }
}

async function request<T>(path: string, body?: unknown): Promise<T> {
  let response: Response;
  try {
    response = await fetch(path, {
      method: body === undefined ? "GET" : "POST",
      headers: { "Content-Type": "application/json" },
      body: body === undefined ? undefined : JSON.stringify(body),
      cache: "no-store",
      signal: AbortSignal.timeout(REQUEST_TIMEOUT_MS),
    });
  } catch {
    throw new Unavailable("server");
  }
  const answer = await response.json().catch(() => null);
  if (answer?.available === false) throw new Unavailable(answer.reason);
  if (!response.ok || !answer) throw new Unavailable("server");
  return answer as T;
}

function browserData(): SharedData {
  return { prices: loadStoredPrices(), ...loadStoredBrisages(), trades: loadStoredTrades() };
}

function isEmpty(data: SharedData) {
  return Object.values(countEntries(data)).every((count) => count === 0);
}

function warnAboutSkipped(count: number) {
  const subject = count > 1 ? `${count} données de ce navigateur n’ont pas pu être partagées` : "Une donnée de ce navigateur n’a pas pu être partagée";
  toast.warning(`${subject}. L’ancienne copie reste dans ce navigateur.`, { duration: Infinity });
}

async function merge(confirmed: boolean, part: MergePart) {
  const { browser } = updateLink(part === "log" ? { merging: true } : { workMerging: true });
  const answer = await request<MergeAnswer>(MERGE_PATH, { browser, confirmed, part, data: part === "log" ? browserData() : browserWork() });
  if (answer.state === "merged" && answer.skipped) warnAboutSkipped(answer.skipped);
  if (answer.state === "merged" && answer.kept?.length) {
    updateLink({ stablesToOffer: answer.kept });
    offerStables();
  }
  return answer;
}

function offerStables() {
  for (const family of readLink().stablesToOffer ?? []) {
    const settle = () => updateLink({ stablesToOffer: readLink().stablesToOffer?.filter((id) => id !== family) });
    toast(`L’étable de ${family}s de ce navigateur est différente de l’étable partagée, qui est gardée.`, {
      id: `shared-stable-${family}`,
      duration: Infinity,
      action: {
        label: "Mettre celle-ci",
        onClick: () => {
          shareStableOfThisBrowser(family);
          settle();
        },
      },
      cancel: { label: "Ignorer", onClick: settle },
    });
  }
}

function offerRest(added: Partial<EntryCounts & WorkCounts> | null) {
  toast(`Ce navigateur garde aussi ${added ? describeCounts(added) : "des données"} absents des données partagées.`, {
    id: "shared-data-offer",
    duration: Infinity,
    action: { label: "Ajouter", onClick: () => void addRest() },
    cancel: { label: "Ignorer", onClick: () => updateLink({ hasMoreToOffer: false }) },
  });
}

async function addRest() {
  try {
    const answers = [await merge(true, "log")];
    if (readLink().workLinked) answers.push(await merge(true, "work"));
    updateLink({ hasMoreToOffer: false });
    const added = answers.flatMap((answer) => (answer.state === "merged" ? [describeCounts(answer.added)] : [])).filter(Boolean);
    toast.success(added.length ? `Ajouté aux données partagées : ${added.join(", ")}.` : "Ces données étaient déjà ajoutées.");
    void sync();
  } catch {
    toast.error("Ajout impossible : les données partagées sont indisponibles. Réessaie plus tard.");
    offerRest(null);
  }
}

async function connect() {
  await request<DataAnswer>(`${DATA_PATH}?after=`);
  if (readLink().linked) return;
  if (isEmpty(browserData())) {
    updateLink({ linked: true, merging: false });
    return;
  }
  const answer = await merge(false, "log");
  updateLink({ linked: true, merging: false, hasMoreToOffer: answer.state === "confirm" });
  if (answer.state === "confirm") offerRest(answer.added);
  if (answer.state === "merged" && describeCounts(answer.added)) {
    toast.success(`Données de ce navigateur partagées avec l’application Windows : ${describeCounts(answer.added)}.`);
  }
}

async function connectWork() {
  const work = browserWork();
  if (!Object.values(countWork(work)).some(Boolean)) {
    updateLink({ workLinked: true, workMerging: false });
    return;
  }
  const answer = await merge(false, "work");
  updateLink({ workLinked: true, workMerging: false, ...(answer.state === "confirm" ? { hasMoreToOffer: true } : {}) });
  if (answer.state === "confirm") offerRest(answer.added);
  if (answer.state === "merged" && describeCounts(answer.added)) toast.success(`Partagé avec l’application Windows : ${describeCounts(answer.added)}.`);
}

async function flush() {
  for (let sent = pendingChanges(); sent.length; sent = pendingChanges()) {
    const { rejected } = await request<{ rejected: number[] }>(DATA_PATH, { changes: sent.map(({ change }) => change) });
    acknowledgeChanges(sent);
    if (rejected.length) toast.error("Une modification a été refusée par la base de données et n’est pas enregistrée.");
  }
}

let revision = "";
let sharesWork = false;

async function pull() {
  const answer = await request<Extract<DataAnswer, { available: true }>>(`${DATA_PATH}?after=${encodeURIComponent(revision)}`);
  if (answer.data) sharesWork = answer.data.work !== undefined;
  if (!answer.data || pendingChanges().length) return;
  saveSharedSnapshot(answer.data);
  replaceTrades(answer.data.trades);
  replaceBrisages(answer.data);
  replacePrices(answer.data.prices);
  priceUnpricedRunes();
  if (answer.data.work && readLink().workLinked) publishWork(answer.data.work);
  revision = answer.revision;
}

function oneTabAtATime(work: () => Promise<void>) {
  return navigator.locks ? navigator.locks.request(FLUSH_LOCK, work) : work();
}

let running: Promise<void> | null = null;
let runAgain = false;

async function run() {
  do {
    runAgain = false;
    try {
      await oneTabAtATime(async () => {
        if (!readLink().linked) await connect();
        await flush();
      });
      if (!document.hidden) await pull();
      if (sharesWork && !readLink().workLinked) {
        await oneTabAtATime(async () => {
          if (!readLink().workLinked) await connectWork();
          await flush();
        });
        revision = "";
        await pull();
      }
      useSharedStore.setState({ linked: true, problem: null });
    } catch (error) {
      const problem = error instanceof Unavailable ? error.reason : "server";
      if (!(error instanceof Unavailable)) console.error(error);
      useSharedStore.setState({ linked: readLink().linked, problem });
      runAgain = false;
    }
  } while (runAgain);
}

export function sync() {
  runAgain = true;
  running ??= run().finally(() => {
    running = null;
  });
  return running;
}

export function startSharedSync() {
  let timer: ReturnType<typeof setTimeout> | undefined;
  let stopped = false;

  async function poll() {
    if (!document.hidden || pendingChanges().length) await sync();
    if (!stopped) timer = setTimeout(poll, useSharedStore.getState().problem ? UNAVAILABLE_POLL_MS : POLL_MS);
  }

  const onVisible = () => {
    if (!document.hidden) void sync();
  };
  const stopListening = whenRecorded(() => queueMicrotask(() => void sync()));
  document.addEventListener("visibilitychange", onVisible);
  if (readLink().hasMoreToOffer) offerRest(null);
  offerStables();
  void poll();
  return () => {
    stopped = true;
    clearTimeout(timer);
    stopListening();
    document.removeEventListener("visibilitychange", onVisible);
  };
}
