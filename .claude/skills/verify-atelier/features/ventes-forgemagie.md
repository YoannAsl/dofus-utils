# Suivi des objets: smithmagic cost log

Route `/ventes`, journey `ventes-forgemagie`. Decisions are in `docs/adr/0010-smithmagic-cost-log.md`.

- **Lancer le suivi** follows the rune stocks served by `/api/smithmagic` and opens a session per item once a rune is used.
- **Objet à forgemager** fixes the item before recording. Left empty, the item comes from a recorded craft with the same name, or from DofusDB by its min and max ranges, then its name.
- Quantities can be corrected and a rune added by hand. Saving needs an item and a price for every rune.
- Saving writes a `smithmagic` trade in `dofus-trade-log-v1` with frozen rune prices. **Modifier** reopens it as a session and saving again replaces it.
- **Reprendre le suivi**, on a history entry or an unsaved session, counts further runes into it. Starting normally also continues an unsaved session of the same item.
- The ledger shows craft and FM costs apart, and the margin is net of both.

The journey answers `/api/smithmagic` itself, since there is no game window. Reading the stocks off the screen is covered by `server/tests/test_rune_stock.py`.
