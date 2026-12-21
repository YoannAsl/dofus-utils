import type { QueryClient } from "@tanstack/react-query";
import { createRootRouteWithContext, Link, Outlet } from "@tanstack/react-router";
import { useEffect } from "react";
import { CaptureTray, firstImageFile } from "@/components/capture-tray";
import { PriceTools } from "@/components/price-tools";
import { ThemeToggle } from "@/components/theme-toggle";
import { Toaster } from "@/components/ui/sonner";
import { TooltipProvider } from "@/components/ui/tooltip";
import { handlePastedImage, startCapturePolling } from "@/stores/ocr";
import { startSharedSync, useSharedStore, type SharedProblem } from "@/stores/shared-sync";

export const Route = createRootRouteWithContext<{ queryClient: QueryClient }>()({
  component: RootLayout,
});

const TOOLS = [
  { to: "/prix", label: "Ressources" },
  { to: "/equipements", label: "Équipements" },
  { to: "/crafts", label: "Liste de craft" },
  { to: "/items-fm", label: "Items FM" },
  { to: "/elevage", label: "Élevage" },
  { to: "/brisage", label: "Calcul de brisage" },
  { to: "/ventes", label: "Suivi des objets" },
] as const;

const PROBLEMS: Record<SharedProblem, string> = {
  missing: "l’application Windows n’a pas encore créé la base de données",
  version: "la version de la base de données n’est pas prise en charge, mets à jour le site",
  unreadable: "la base de données est illisible",
  busy: "la base de données est occupée",
  server: "le serveur ne répond pas",
};

function StorageNote() {
  const { linked, problem } = useSharedStore();
  if (linked && problem) {
    return (
      <p role="status" className="font-medium text-foreground">
        Données partagées indisponibles : {PROBLEMS[problem]}. Tes changements restent dans ce navigateur et partiront dès leur retour.
      </p>
    );
  }
  if (linked) return <p role="status">Les prix et le suivi sont partagés avec l’application Windows.</p>;
  return <p role="status">Les prix sont enregistrés dans ce navigateur{problem ? ` : ${PROBLEMS[problem]}` : ""}.</p>;
}

function RootLayout() {
  useEffect(() => {
    const onPaste = (event: ClipboardEvent) => {
      const items = Array.from(event.clipboardData?.items ?? []);
      const file =
        items.find((item) => item.kind === "file" && item.type.startsWith("image/"))?.getAsFile() ??
        firstImageFile(event.clipboardData?.files);
      if (!file) return;
      event.preventDefault();
      handlePastedImage(file);
    };
    const carriesFiles = (event: DragEvent) => event.dataTransfer?.types.includes("Files");
    const onDragOver = (event: DragEvent) => {
      if (carriesFiles(event)) event.preventDefault();
    };
    const onDrop = (event: DragEvent) => {
      if (!carriesFiles(event) || event.defaultPrevented) return;
      event.preventDefault();
      const file = firstImageFile(event.dataTransfer?.files);
      if (file) handlePastedImage(file);
    };
    document.addEventListener("paste", onPaste);
    document.addEventListener("dragover", onDragOver);
    document.addEventListener("drop", onDrop);
    return () => {
      document.removeEventListener("paste", onPaste);
      document.removeEventListener("dragover", onDragOver);
      document.removeEventListener("drop", onDrop);
    };
  }, []);

  useEffect(() => {
    if (!["127.0.0.1", "localhost"].includes(window.location.hostname)) return;
    const stopCaptures = startCapturePolling();
    const stopSharing = startSharedSync();
    return () => {
      stopCaptures();
      stopSharing();
    };
  }, []);

  return (
    <TooltipProvider>
      <main className="mx-auto flex w-full max-w-7xl flex-col gap-4 px-4 py-6 sm:px-6">
        <header className="flex items-center justify-between gap-2">
          <h1 className="text-2xl font-semibold tracking-tight">Atelier Dofus</h1>
          <div className="flex items-center gap-2">
            <ThemeToggle />
            <PriceTools />
          </div>
        </header>

        <nav aria-label="Outils" className="-mx-4 overflow-x-auto px-4 sm:mx-0 sm:px-0">
          <div className="inline-flex gap-1 rounded-lg bg-muted p-1">
            {TOOLS.map((tool) => (
              <Link
                key={tool.to}
                to={tool.to}
                className="rounded-md px-3 py-1.5 text-sm font-medium whitespace-nowrap text-muted-foreground transition-colors hover:text-foreground"
                activeProps={{ className: "bg-background text-foreground shadow-sm", "aria-current": "page" }}
              >
                {tool.label}
              </Link>
            ))}
          </div>
        </nav>

        <section className="flex flex-col gap-5">
          <Outlet />
        </section>

        <footer className="mt-4 flex flex-col gap-1 border-t pt-4 text-xs text-muted-foreground">
          <StorageNote />
          <p>Les calculs excluent les taxes HDV.</p>
          <p>Données issues de DofusDB. Utilisation soumise à la LPNC-IA 1.0.</p>
        </footer>
      </main>
      <CaptureTray />
      <Toaster position="bottom-center" />
    </TooltipProvider>
  );
}
