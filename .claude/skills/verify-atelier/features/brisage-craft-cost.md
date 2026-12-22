# Brisage › Coût de craft par défaut

When the user picks an item in the Brisage calculator or log and has no HDV price for it, the app fetches its recipe and, if every ingredient has a price, uses the craft cost instead. The calculator counts the profit and the break-even coefficient against it, without saving it as the item's price. The log form only fills `Coût unitaire (k)`.

## Sub-features

- `craft-calc` shows `Par rapport au coût de craft : … k.` under `Bénéfice`. `#shatterPrice` stays empty and nothing is saved in `localStorage["dofus-fm-item-prices-v1"]`. A typed price is saved and replaces the craft cost.
- `craft-log` fills `Coût unitaire (k)` in the log form, without saving a price for the item.
- `craft-incomplete` leaves the price empty when an ingredient has no price.
- `craft-keep` does not overwrite a price the user already has or typed before the recipe arrived.

## How to get to it (user POV)

- Price the ingredients in `Équipements` (`/equipements`): search the item, open it, and fill `Prix unitaire · <ingrédient>`.
- Then pick the item in `Objet à briser` on `/brisage` or `Objet brisé` on `/ventes`.

## Driving it with Playwright

Preconditions:

- Baseline from the README, with internet access to `api.dofusdb.fr` (items and recipes).

- **Incomplete.** Pick `Bottes Lunaires` in `Objet à briser` and wait for the `recipes/<id>` response. `#shatterPrice` stays empty and the item price store stays empty.
- **Price ingredients.** On `/equipements`, fill `#marketSearch` with `Bottes Lunaires`, open it from `Catalogue des objets`, set every `Prix unitaire · …` to `100`. The status reads `Coût de craft · 13 500 k` (8 ingredients at commit 4d329e9).
- **Log.** On `/ventes`, choose `Brisage (runes)` and pick it in `Objet brisé`. `Coût unitaire (k)` becomes `13500`, and no price is saved for the item.
- **Calculator.** Pick it in `Objet à briser`. Once the runes have a price, `Bénéfice` reads `Par rapport au coût de craft : 13 500 k.`, `#shatterPrice` is empty and `dofus-fm-item-prices-v1[21226]` is missing. Type `1234`: it is saved and the craft cost line goes away.
- Journey: `brisage-craft-cost` covers `craft-calc`, `craft-log` and `craft-incomplete`. `craft-keep` is not driven yet.

## Gotchas

- The prefill is asynchronous, after the recipe request. Wait for the input value or the craft cost line, never a fixed delay. The incomplete case waits for the recipe response first.
- The craft cost changes if DofusDB changes the recipe. Read it from the `/equipements` status instead of hard-coding it.
