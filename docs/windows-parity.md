# Site features in the Windows app

Everything the site does, read from its code, and where it stands in the Windows app. `[x]` works in the app, `[ ]` is still to do. Differences are written next to the feature.

## 1. Suivi des objets (`/ventes`)

- [x] Three kinds in one form: craft, sale, brisage. Smithmagic comes from its own recorder.
- [x] Item search limited to craftable items, 8 results, highest level first, from two words in any spelling (accents, `oe`/`œ`, punctuation). Enter picks the first result, Escape closes the list.
- [x] Craft: total cost suggested from the recipe and saved prices, per unit and for the quantity; missing prices counted, with a link to complete them.
- [x] Sale: total suggested from the saved HDV price; tax field with a « 2 % » shortcut, rounded up.
- [x] Price per unit shown under the amount when the quantity is above 1.
- [x] Validation messages for item, quantity, amount and tax. Zero is a valid amount.
- [x] After saving, the form empties, keeps its kind and puts the cursor back in the search.
- [x] Brisage: item among equipment, quantity, unit cost, optional coefficient, runes obtained.
- [x] Brisage: unit cost filled from the stock's average cost, else the saved price, else the recipe cost, without replacing what was typed.
- [x] Brisage: item line with level, stock and its unit cost, saved price; note that the unit cost only counts beyond the stock.
- [x] Brisage: runes found by name with or without « Rune », duplicates added up, Enter on the last quantity adds a row, one empty row always left.
- [x] Brisage: live cost, rune value, missing prices and profit.
- [x] Brisage: rune prices frozen at save; an edit keeps the frozen price of runes already there; runes saved without a price take the first price known later.
- [x] Summary: spent (crafts, FM, purchases), received (net sales, taxes, runes, missing prices), balance, stock and its value at HDV price.
- [x] Table per item: crafted, sold, shattered, stock, spent, received, margin, balance, with their details, and sales without a noted craft.
- [x] Per item shortcuts: note a craft, a sale (quantity = stock), a brisage (quantity = stock, cost = stock cost).
- [x] History: date, kind, item, runes, quantity, amount, tax, per unit; newest first.
- [x] Every column of both tables sorts both ways, empty values last.
- [x] Edit and delete any entry, with a confirmation; the entry being edited is highlighted; deleting it empties the form.
- [x] Click a name to copy it.

### Smithmagic recorder

- [x] Start and stop; status of the reading; item in the forge; warning when the stocks cannot be read.
- [x] Optional item chosen before starting; otherwise recognised by its ranges, then its name, a known craft first.
- [x] Counts runes from the fall of their stocks, with the rules of ADR 10.
- [x] Sessions kept until saved or removed: change the item, correct a quantity, add a rune by hand (transcendence included), set missing prices.
- [x] Remove a session with undo, resume it, save it as a smithmagic entry with frozen prices.
- [x] Resume or edit a saved smithmagic from the history, keeping its id, date and prices.
- [x] The last reading is still taken for 2 seconds after stopping.

### How it was checked

- `TrackingParityTests` compares ledgers, totals, sorting, amounts, dates, forge labels and stock counting with the site's modules, on random logs ([ADR 15](adr/0015-windows-port-parity.md)).
- `ForgeReadingTests` reads the server's forge screenshots, once with recorded OCR and once with Windows OCR.
- `TrackingTests` covers the forms, the recorder, editing, frozen prices and changes written by the site.
- Screens looked at in the real app with a temporary database, in both themes.
- Not checked: recording a real smithmagic in the game.

### Differences

- The two tables share one place, switched by « Bilan par objet » and « Historique ».
- « Compléter les prix » opens the item in the Prix page.
- The app looks for the forge every second instead of every 0.35 s, and reads at the same pace as the site once it is found.
- A loss under half a kama reads « 0 k »; the site shows « -0 k ».

## 2. Calcul de brisage (`/brisage`)

- [x] Item search among equipment; lines built from the item's effects, maluses without runes.
- [x] Jets: min, average, max presets; minus and plus buttons; typed value kept inside the item's range.
- [x] Coefficient (100 by default), remembered per item.
- [x] Item price, filled with the craft cost only when there is none.
- [x] Price of each rune editable in the table.
- [x] Runes and kamas per line, with and without focus; total without focus; three best options ranked.
- [x] Best result, profit, break-even coefficient, and what is missing to know them.
- [x] Exos: add, choose among characteristics not used yet, remove.
- [x] Focus to record: best by default, or chosen.
- [x] « Noter ce brisage » opens the form with item, cost, coefficient and rounded runes.
- [x] Read a capture of the item (picked, pasted, dropped): item, level, jets, exos; unread lines highlighted; choice of the item when it is not recognised.

### How it was checked

- `ShatterParityTests` compares forecasts, break-even coefficients, lines built from effects, jets, exos and the reading of a tooltip's text with the site, on random inputs.
- `ShatterCalculatorTests` covers the page: focus, coefficient, craft cost, exos, captures, and the form it fills.
- In the real app, on a temporary database: real items, a drawn tooltip read by Windows OCR, both themes.

### Open points

- The site also reads a ShareX capture of the item. In the app, Win+Shift+S then Ctrl+V does it. The app's own capture key still reads the auction house only: finding a tooltip in the whole game window needs real screenshots to be reliable.

## 3. Ressources (`/prix`) and Équipements (`/equipements`)

- [x] Search by name or id, by category and type, 50 per page; retry when DofusDB is down.
- [x] Price, craft cost, « ≥ » with missing prices, item detail with its recipe and editable ingredient prices.
- [x] Saved prices alone in one list. Only in the app.
- [x] Add an item to the craft list from its detail.
- [x] Copy a name from its row or its detail.

### How it was checked

- `CraftListParityTests` compares the cost of random recipes with the site, missing prices included.
- Screens looked at in the real app with real items, in both themes.

### Differences

- The two pages of the site are one page, with a category.

## 4. Liste de craft (`/crafts`)

- [x] Add an item; the same item in the same group adds to its quantity.
- [x] Quantity, group (typed or picked), split one unit onto its own line, remove.
- [x] Filter by one or several groups or « Sans groupe »; adding while one group is shown puts the item in it.
- [x] Clear the list or the groups shown.
- [x] Total cost, items, different resources; « ≥ » and missing prices; retry failed recipes.
- [x] Shopping list with editable prices and subtotals.

### How it was checked

- `CraftListParityTests` plays the same random edits (add, quantity, group, split, remove) on the site's store and on the app's, and compares the list after each one, then the groups, the filter, the costs and the shopping list.
- `CraftListTests` covers the page: groups, undo, wrong quantities, failed recipes and changes written by the site.
- Screens looked at in the real app with real items, in both themes.

### Differences

- The two tables share one place, switched by « Objets à crafter » and « Ressources à acheter ».
- Removing a line and clearing the list can be undone.

## 5. Items FM (`/items-fm`)

- [x] Rune chosen among those with a density, searched by name or effect.
- [x] Rune cost: bought, or made from 3 of the tier below or 9 simple ones, whichever is cheaper.
- [x] Items by trade, then type, level range, text; sorted by potential, cost per density, level or name; 40 shown.
- [x] Jet, number of runes, density, item price, cost per 1 000 density, explanation.

### How it was checked

- `SmithmagicSearchParityTests` compares the runes and trades offered, the rune costs, and the items kept, their values and their order with the site, on random inputs.
- `SmithmagicSearchTests` covers the page, the saved lists, and DofusDB being down.
- Screens looked at in the real app with real items, in both themes.

### Differences

- The site downloads the items again in each session. The app keeps them by type in `equipements`, and downloads a type again only when DofusDB's game version or item count changes. Without a connection it uses the saved ones.
- Changing the rune shows its items at once when the trade is already loaded.
- The site keeps the filters in the page's address. The app forgets them when it closes.

## 6. Élevage (`/elevage`)

Not started. The tables exist and the site already uses them ([ADR 14](adr/0014-shared-work-in-progress.md)), but the app has no store for them yet. `CraftListStore` is a short example of one, and `parity/crafts.mjs` of a comparison that replays edits. The name queue follows [ADR 7](adr/0007-breeding-name-queue.md), the births [ADR 5](adr/0005-local-ocr-server-and-birth-watcher.md). The site's planner runs in a worker, and the app needs the same: planning must not block the window.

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
- [x] Drop a capture on the window. It goes to the calculator on « Calcul de brisage », and to the price reader elsewhere.
- [x] Capture to check: reduce the panel, enlarge the capture, message while an image is being read.
- [x] Export, import and clear prices.
- [x] Light, dark or system theme.
- [x] Prices, log and coefficients shared with the site.
- [x] Craft list, smithmagic sessions and stables stored in the shared database and followed by the site (ADR 14).
- ShareX import is not needed: the app reads the screen itself.

### Differences

- The site shows one capture at a time. The app keeps every capture to check, the latest first, even after a restart.
- An import that is not valid changes nothing in the app and says why.
- As on the site, the export leaves out the craft list, smithmagic sessions and stables. The daily backups hold everything.
