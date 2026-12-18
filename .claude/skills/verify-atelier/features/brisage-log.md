# Suivi des objets › Brisages

The user logs each batch of broken items in the same page as crafts, forgemagies and sales: the item, how many, the unit cost, an optional coefficient, and the runes obtained. A brisage takes the items out of stock at their craft + FM cost. Only units beyond the stock count as bought at the unit cost. The rune value, at the prices saved with the entry, counts as income in the item's row (`Brisés`, `Encaissé`, `Marge`, `Solde`) and in the page totals.

## Sub-features

- `log-form` appears when the `Brisage (runes)` radio is chosen in the form's type picker. Fields: `Objet brisé` (DofusDB search), `#brisageQuantity`, `Coût unitaire (k)`, `#brisageCoefficient`, and rune rows (`Rune Fo` placeholder, `brisageRuneQty-*` quantities, `Ajouter une rune`, `Retirer cette rune`). Its live preview in a `status` reads `Coût … · Runes … · Bénéfice …`. Picking an item that is in stock fills `Coût unitaire (k)` with the stock's cost per item.
- `log-from-row` is `Noter un brisage de <item>` on a row of `Bilan par objet`. It fills the form with the item, its stock as quantity and its stock cost.
- `log-save` uses `Enregistrer le brisage` to add a `Brisage` row to `Historique des crafts, forgemagies, brisages et ventes` and the entry to `localStorage["dofus-brisage-log-v1"]`.
- `log-edit` uses `Modifier · <item>` on a `Brisage` history row, then `Mettre à jour le brisage` / `Annuler la modification`.
- `log-delete` uses `Supprimer · <item>` on a `Brisage` history row, then the alert dialog `Supprimer ce brisage ?`, then `Supprimer`.
- `log-backup` is the log's part of the `Gérer les prix` export and import.

## How to get to it (user POV)

- `/ventes` (`Suivi des objets`), `Brisage (runes)` in the form.
- `Noter ce brisage` in the calculator on `/brisage` opens `/ventes` with this form filled.

## Driving it with Playwright

Preconditions:

- Baseline from the README, with internet access to `api.dofusdb.fr`. Storage is empty.

- **Craft.** Pick `Bottes Lunaires` in `Objet`, set `#tradeQuantity` to `2`, `Coût total (k)` to `60000`, click `Enregistrer le craft`.
- **From the row.** Click `Noter un brisage de Bottes Lunaires`. `#brisageQuantity` is `2` and `Coût unitaire (k)` is `30000`.
- **Fill.** Set `#brisageCoefficient` to `120`, the first `Rune Fo` input to `Rune Fo`, and the first `brisageRuneQty-*` input to `30`. The status reads `Coût 60 000 k`.
- **Save.** Click `Enregistrer le brisage`. The item row shows 2 crafted, 2 broken, 0 in stock, and no purchase.
- **Persist.** Reload. `localStorage["dofus-brisage-log-v1"]` has one entry with quantity 2, unitCost 30000, coefficient 120, and one rune with quantity 30.
- **Delete.** On the `Brisage` history row, click `Supprimer · Bottes Lunaires`, then `Supprimer` in `Supprimer ce brisage ?`. The stored log is `[]` and the stock is 2 again.
- Journey: `brisage-log` covers `log-form`, `log-from-row`, `log-save` and `log-delete`. `log-edit` and `log-backup` are not driven yet.

## Gotchas

- Delete asks for confirmation in an in-page alert dialog, not a browser `confirm()`. A Playwright `dialog` handler never fires.
- Rune names come from a `<datalist>`, so typing the exact name is enough. Rune quantity inputs have generated ids. Select them with `input[id^="brisageRuneQty-"]`.
- `Quantité` labels both the item quantity and the rune quantity. Use `#brisageQuantity` for the item.
- Craft and brisage history rows of one item share their button names. Filter the row by its `Brisage` badge first.
