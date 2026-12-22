import { PlayIcon, PlusIcon, SquareIcon } from "lucide-react";
import { useState, type FormEvent } from "react";
import { toast } from "sonner";
import { EmptyRow, ItemIcon, Meta, MissingBadge } from "@/components/common";
import { ItemSearch } from "@/components/item-search";
import { PriceInput } from "@/components/price-input";
import { Button } from "@/components/ui/button";
import { Card, CardContent } from "@/components/ui/card";
import { Field, FieldLabel } from "@/components/ui/field";
import { Input } from "@/components/ui/input";
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from "@/components/ui/table";
import { searchEquipment } from "@/lib/dofusdb";
import type { FmSession } from "@/lib/fm-sessions";
import { formatMoney, formatQuantity, plural } from "@/lib/format";
import { findSmithmagicRuneByName, shortRuneName, smithmagicRuneById, smithmagicRunesByName } from "@/lib/runes";
import type { RuneUse } from "@/lib/smithmagic-log";
import { usePriceReader } from "@/stores/prices";
import { FORGE_STATUS_TEXT } from "@/stores/smithmagic";
import {
  chooseFmItem,
  deleteSession,
  restoreSession,
  resumeSession,
  saveSessionAsTrade,
  setRuneCount,
  setSessionItem,
  startFmRecording,
  stopFmRecording,
  toSessionItem,
  useSmithmagicLogStore,
} from "@/stores/smithmagic-log";

function usePricedRunes(session: FmSession) {
  const readPrice = usePriceReader();
  const rows = session.runes.map((use) => {
    const frozen = session.frozenPrices[use.runeId];
    return { ...use, frozen: frozen !== undefined, unitPrice: frozen ?? readPrice(use.runeId) };
  });
  const used = rows.filter((row) => row.count > 0);
  return {
    rows,
    count: used.reduce((sum, row) => sum + row.count, 0),
    total: used.reduce((sum, row) => sum + row.count * (row.unitPrice ?? 0), 0),
    missing: used.filter((row) => row.unitPrice === null).length,
  };
}

export function SmithmagicRecorder() {
  const { recording, status, chosenItem, target, itemInForge, stocksRead, sessions } = useSmithmagicLogStore();
  const [search, setSearch] = useState(chosenItem?.name ?? "");
  const reading = recording && status === "watching";
  const item = target?.item?.name || itemInForge || (reading && stocksRead ? "objet non reconnu" : "");

  return (
    <Card>
      <CardContent className="flex flex-col gap-4">
        <div className="flex flex-wrap items-center justify-between gap-3">
          <div>
            <h3 className="font-semibold">Suivi de forgemagie</h3>
            <p className="text-sm text-muted-foreground" role="status">
              {recording ? (
                <>
                  {FORGE_STATUS_TEXT[status]}
                  {item ? ` · ${item}` : ""}
                  {reading && !stocksRead ? " · stocks de runes illisibles" : ""}
                </>
              ) : (
                "Compte les runes que tu passes en lisant leurs stocks dans l’atelier."
              )}
            </p>
          </div>
          {recording ? (
            <Button type="button" variant="outline" onClick={stopFmRecording}>
              <SquareIcon />
              Arrêter
            </Button>
          ) : (
            <Button type="button" onClick={startFmRecording}>
              <PlayIcon />
              Lancer le suivi
            </Button>
          )}
        </div>
        {recording ? null : (
          <Field className="max-w-sm">
            <FieldLabel htmlFor="fmChosenItem">Objet à forgemager</FieldLabel>
            <ItemSearch
              id="fmChosenItem"
              scope="equipment"
              search={searchEquipment}
              emptyLabel="Aucun équipement trouvé."
              placeholder="Vide : reconnu dans l’atelier"
              value={search}
              onValueChange={(value) => {
                setSearch(value);
                chooseFmItem(null);
              }}
              onSelect={(found) => chooseFmItem(toSessionItem(found))}
            />
          </Field>
        )}
        {sessions.map((session) => (
          <SessionCard key={session.id} session={session} canResume={!recording} />
        ))}
      </CardContent>
    </Card>
  );
}

function SessionCard({ session, canResume }: { session: FmSession; canResume: boolean }) {
  const { rows, count, total, missing } = usePricedRunes(session);
  const [search, setSearch] = useState(session.readName);
  const name = session.item?.name || session.readName || "Objet inconnu";

  function discard() {
    deleteSession(session.id);
    toast("Session retirée.", { action: { label: "Annuler", onClick: () => restoreSession(session) } });
  }

  function save() {
    saveSessionAsTrade(session);
    toast.success(`Forgemagie enregistrée · ${name} · ${formatMoney(total)} k`);
  }

  return (
    <section aria-label={`Forgemagie · ${name}`} className="flex flex-col gap-3 rounded-lg border p-3">
      {session.item ? (
        <div className="flex items-center gap-2">
          {session.item.iconId ? <ItemIcon item={{ iconId: session.item.iconId }} /> : null}
          <div>
            <strong>{session.item.name}</strong>
            {session.item.level !== null ? <Meta>Niv. {session.item.level}</Meta> : null}
          </div>
          <Button
            type="button"
            variant="ghost"
            size="xs"
            onClick={() => {
              setSearch(name);
              setSessionItem(session.id, null);
            }}
          >
            Changer
          </Button>
        </div>
      ) : (
        <Field className="max-w-sm">
          <FieldLabel htmlFor={`fmItem-${session.id}`}>Objet forgemagé</FieldLabel>
          <ItemSearch
            id={`fmItem-${session.id}`}
            scope="equipment"
            search={searchEquipment}
            emptyLabel="Aucun équipement trouvé."
            value={search}
            onValueChange={setSearch}
            onSelect={(item) => setSessionItem(session.id, toSessionItem(item))}
          />
        </Field>
      )}

      <Table aria-label={`Runes passées · ${name}`}>
        <TableHeader>
          <TableRow>
            <TableHead>Rune</TableHead>
            <TableHead>Quantité</TableHead>
            <TableHead>Prix unitaire</TableHead>
            <TableHead className="text-right">Coût</TableHead>
          </TableRow>
        </TableHeader>
        <TableBody>
          {rows.length ? (
            rows.map((row) => <RuneRow key={row.runeId} sessionId={session.id} row={row} />)
          ) : (
            <EmptyRow colSpan={4}>Aucune rune.</EmptyRow>
          )}
        </TableBody>
      </Table>

      <AddRune session={session} />

      <div className="flex flex-wrap items-center justify-between gap-3">
        <p>
          {formatQuantity(count)} {plural(count, "rune")} · <strong className="tabular-nums">{formatMoney(total)} k</strong>
          <MissingBadge missing={missing} />
        </p>
        <div className="flex flex-wrap gap-2">
          <Button type="button" variant="ghost" onClick={discard}>
            Retirer
          </Button>
          {canResume ? (
            <Button type="button" variant="outline" onClick={() => resumeSession(session)}>
              <PlayIcon />
              Reprendre le suivi
            </Button>
          ) : null}
          <Button type="button" disabled={!session.item || !count || missing > 0} onClick={save}>
            Enregistrer la forgemagie
          </Button>
        </div>
      </div>
    </section>
  );
}

function RuneRow({ sessionId, row }: { sessionId: string; row: RuneUse & { unitPrice: number | null; frozen: boolean } }) {
  const rune = smithmagicRuneById.get(String(row.runeId))!;
  return (
    <TableRow>
      <TableCell>
        <div className="flex items-center gap-2">
          <ItemIcon src={rune.img} className="size-6" />
          {shortRuneName(rune)}
        </div>
      </TableCell>
      <TableCell>
        <Input
          type="number"
          min={0}
          step={1}
          inputMode="numeric"
          aria-label={`Quantité · ${rune.name}`}
          className="h-8 w-20 tabular-nums"
          value={row.count}
          onChange={(event) => {
            const count = Number(event.currentTarget.value);
            if (Number.isInteger(count) && count >= 0) setRuneCount(sessionId, row.runeId, count);
          }}
        />
      </TableCell>
      <TableCell>
        {row.frozen ? (
          <span className="tabular-nums">{formatMoney(row.unitPrice!)} k</span>
        ) : (
          <PriceInput itemId={row.runeId} aria-label={`Prix unitaire · ${rune.name}`} />
        )}
      </TableCell>
      <TableCell className="text-right tabular-nums">{row.unitPrice === null ? "–" : `${formatMoney(row.count * row.unitPrice)} k`}</TableCell>
    </TableRow>
  );
}

function AddRune({ session }: { session: FmSession }) {
  const [name, setName] = useState("");
  const rune = findSmithmagicRuneByName(name);

  function add(event: FormEvent) {
    event.preventDefault();
    if (!rune) return;
    const current = session.runes.find((use) => use.runeId === rune.id)?.count ?? 0;
    setRuneCount(session.id, rune.id, current + 1);
    setName("");
  }

  return (
    <form onSubmit={add} className="flex items-center gap-2">
      <Input
        list={`fmRunes-${session.id}`}
        aria-label="Rune à ajouter"
        placeholder="Ajouter une rune : Ga Pa, Ta Fo…"
        className="h-8 max-w-72"
        value={name}
        onChange={(event) => setName(event.currentTarget.value)}
      />
      <datalist id={`fmRunes-${session.id}`}>
        {smithmagicRunesByName.map((option) => (
          <option key={option.id} value={option.name} />
        ))}
      </datalist>
      <Button type="submit" variant="outline" size="sm" disabled={!rune}>
        <PlusIcon />
        Ajouter
      </Button>
    </form>
  );
}
