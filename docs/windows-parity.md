# Site features in the Windows app

Everything the site does, read from its code, and where it stands in the Windows app. `[x]` works in the app, `[ ]` is still to do. Differences are written next to the feature.

## 1. Suivi des objets (`/ventes`)

- [ ] Three kinds in one form: craft, sale, brisage. Smithmagic comes from its own recorder.
- [ ] Item search limited to craftable items, 8 results, highest level first, from two words in any spelling (accents, `oe`/`œ`, punctuation). Enter picks the first result, Escape closes the list.
- [ ] Craft: total cost suggested from the recipe and saved prices, per unit and for the quantity; missing prices counted, with a link to complete them.
- [ ] Sale: total suggested from the saved HDV price; tax field with a « 2 % » shortcut, rounded up.
- [ ] Price per unit shown under the amount when the quantity is above 1.
- [ ] Validation messages for item, quantity, amount and tax. Zero is a valid amount.
- [ ] After saving, the form empties, keeps its kind and puts the cursor back in the search.
- [ ] Brisage: item among equipment, quantity, unit cost, optional coefficient, runes obtained.
- [ ] Brisage: unit cost filled from the stock's average cost, else the saved price, else the recipe cost, without replacing what was typed.
- [ ] Brisage: item line with level, stock and its unit cost, saved price; note that the unit cost only counts beyond the stock.
- [ ] Brisage: runes found by name with or without « Rune », duplicates added up, Enter on the last quantity adds a row, one empty row always left.
- [ ] Brisage: live cost, rune value, missing prices and profit.
- [ ] Brisage: rune prices frozen at save; an edit keeps the frozen price of runes already there; runes saved without a price take the first price known later.
- [ ] Summary: spent (crafts, FM, purchases), received (net sales, taxes, runes, missing prices), balance, stock and its value at HDV price.
- [ ] Table per item: crafted, sold, shattered, stock, spent, received, margin, balance, with their details, and sales without a noted craft.
- [ ] Per item shortcuts: note a craft, a sale (quantity = stock), a brisage (quantity = stock, cost = stock cost).
- [ ] History: date, kind, item, runes, quantity, amount, tax, per unit; newest first.
- [ ] Every column of both tables sorts both ways, empty values last.
- [ ] Edit and delete any entry, with a confirmation; the entry being edited is highlighted; deleting it empties the form.
- [ ] Click a name to copy it.

### Smithmagic recorder

- [ ] Start and stop; status of the reading; item in the forge; warning when the stocks cannot be read.
- [ ] Optional item chosen before starting; otherwise recognised by its ranges, then its name, a known craft first.
- [ ] Counts runes from the fall of their stocks, with the rules of ADR 10.
- [ ] Sessions kept until saved or removed: change the item, correct a quantity, add a rune by hand (transcendence included), set missing prices.
- [ ] Remove a session with undo, resume it, save it as a smithmagic entry with frozen prices.
- [ ] Resume or edit a saved smithmagic from the history, keeping its id, date and prices.
- [ ] The last reading is still taken for 2 seconds after stopping.

## 2. Calcul de brisage (`/brisage`)

- [ ] Item search among equipment; lines built from the item's effects, maluses without runes.
- [ ] Jets: min, average, max presets; minus and plus buttons; typed value kept inside the item's range.
- [ ] Coefficient (100 by default), remembered per item.
- [ ] Item price, filled with the craft cost only when there is none.
- [ ] Price of each rune editable in the table.
- [ ] Runes and kamas per line, with and without focus; total without focus; three best options ranked.
- [ ] Best result, profit, break-even coefficient, and what is missing to know them.
- [ ] Exos: add, choose among characteristics not used yet, remove.
- [ ] Focus to record: best by default, or chosen.
- [ ] « Noter ce brisage » opens the form with item, cost, coefficient and rounded runes.
- [ ] Read a capture of the item (picked, pasted, dropped, capture key): item, level, jets, exos; unread lines highlighted; choice of the item when it is not recognised.

## 3. Ressources (`/prix`) and Équipements (`/equipements`)

- [x] Search by name or id, by category and type, 50 per page; retry when DofusDB is down.
- [x] Price, craft cost, « ≥ » with missing prices, item detail with its recipe and editable ingredient prices.
- [x] Saved prices alone in one list. Only in the app.
- [ ] Add an item to the craft list from its detail.

## 4. Liste de craft (`/crafts`)

- [ ] Add an item; the same item in the same group adds to its quantity.
- [ ] Quantity, group (typed or picked), split one unit onto its own line, remove.
- [ ] Filter by one or several groups or « Sans groupe »; adding while one group is shown puts the item in it.
- [ ] Clear the list or the groups shown.
- [ ] Total cost, items, different resources; « ≥ » and missing prices; retry failed recipes.
- [ ] Shopping list with editable prices and subtotals.

## 5. Items FM (`/items-fm`)

- [ ] Rune chosen among those with a density, searched by name or effect.
- [ ] Rune cost: bought, or made from 3 of the tier below or 9 simple ones, whichever is cheaper.
- [ ] Items by trade, then type, level range, text; sorted by potential, cost per density, level or name; 40 shown.
- [ ] Jet, number of runes, density, item price, cost per 1 000 density, explanation.

## 6. Élevage (`/elevage`)

### Étable

- [ ] Three families, each with its own stable, plan and settings.
- [ ] Names typed or pasted (words, JSON list, `mounts`/`illisibles`), cut names completed, refused names listed.
- [ ] Stable captures, several at once, picked, pasted or dropped: names repaired, corrections and unreadable rows listed.
- [ ] Inventory by generation and colour, males and females.
- [ ] Objective génétons or succès; obtained colours by generation; only aim at missing colours.
- [ ] Plan without blocking the window, cancelled by a newer one.
- [ ] Pairings by generation of the baby, last pairings apart, done boxes, progress, hide done ones.
- [ ] Parents, target, chance, potion and its reason, names of the baby, off-target warning, other births possible.
- [ ] G1 to capture and why, impure G1 to leave aside, rejected and unmatched counts.
- [ ] Clear the stable.

### Noms à coller

- [ ] Clipboard follows the plan: male, female, baby; Ctrl+V in Dofus moves on, F8 and Shift+F8 step.
- [ ] Births read on screen: name copied, pairing ticked, log of the last 8, twins one after the other, late sex, errors.
- [ ] Clicking a name anywhere copies it and moves the queue there.

### Couples and Carburants

- [ ] Births possible for two parents, chances and names; checks on the name and sex.
- [ ] 13-letter name builder, captured mounts, colour codes of the family.
- [ ] Fuels by category: recharge, cap, ×1 price, kamas per 10 000 points, cost of the tier, best per tier.

## 7. Shared tools

- [x] HDV capture read, matched, reviewed, corrected and undone.
- [x] Paste or pick a capture.
- [ ] Drop a capture on the window.
- [x] Export, import and clear prices.
- [x] Light, dark or system theme.
- [x] Prices, log and coefficients shared with the site.
- [x] Craft list, smithmagic sessions and stables stored in the shared database and followed by the site (ADR 14).
- ShareX import is not needed: the app reads the screen itself.
