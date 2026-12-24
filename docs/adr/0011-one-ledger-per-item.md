# 11. One ledger per item for crafts, forgemagies, sales and brisages

Status: accepted. Written for the site; the app follows the same rules ([ADR 15](0015-windows-port-parity.md)). Page addresses and storage keys refer to `site-v1.0` ([ADR 18](0018-windows-app-only.md)).

## Context

Crafts, forgemagies and sales were totalled per item in Crafts & ventes, while brisages had their own page and totals. A crafted and smithmagicked item that was then broken showed its cost in one place and its runes in another, so its profit was never shown.

## Decision

- `Suivi des objets` (`/ventes`) records all four operations. The brisage form is one of the form's types. The Brisage page keeps only the calculator, and `Noter ce brisage` opens the form there.
- Brisages stay in `dofus-brisage-log-v1` with their own shape and frozen rune prices. `summarizeTrades` reads them next to the trades, so backups and stored data are unchanged.
- A brisage leaves stock like a sale. Units taken from stock cost the stock's average cost, which includes the forgemagie. Units beyond the stock are counted as bought at the entry's unit cost, so a brisage of an item that was never crafted still shows its cost.
- The value of the runes is income: it adds to the item's margin and balance next to net sales.
- Old brisages without an item id are grouped by name.

## Consequences

- A brisage's unit cost no longer matters for units taken from stock. The form fills it with the stock cost so its preview agrees with the ledger.
- A rune without a saved price counts as zero in the margin and is flagged as missing.
