# Features of the Windows app, compared with the former site

The app replaced a web app, whose last version is the release `site-v1.0` ([ADR 18](adr/0018-windows-app-only.md)). This page lists what the app does. « The site » is that release, and the differences are kept as a record of deliberate choices. `[x]` works in the app.

## 1. Suivi des objets (`/ventes`)

- [x] Three kinds in one form: craft, sale, brisage. Smithmagic comes from its own recorder.
- [x] Item search limited to craftable items, 8 results: the exact name first, then the names that start with the text, then the others, each time with the highest level first. It works from two words in any spelling (accents, `oe`/`œ`, punctuation). Up and Down highlight a result. Enter picks the highlighted result, or the first one. Escape closes the list.
- [x] Craft: total cost suggested from the recipe and saved prices, per unit and for the quantity; missing prices counted, with a link to complete them.
- [x] Sale: total suggested from the saved HDV price; tax field with a « 2 % » shortcut, rounded up.
- [x] Price per unit shown under the amount when the quantity is above 1.
- [x] Validation messages for item, quantity, amount and tax, each under its field. The cursor goes to the first wrong field. Zero is a valid amount.
- [x] After saving, the form empties, keeps its kind and puts the cursor back in the search.
- [x] Brisage: item among equipment, quantity, unit cost, optional coefficient, runes obtained.
- [x] Brisage: unit cost filled from the stock's average cost, else the saved price, else the recipe cost, without replacing what was typed.
- [x] Brisage: item line with level, stock and its unit cost, saved price; note that the unit cost only counts beyond the stock.
- [x] Brisage: runes found by name with or without « Rune », duplicates added up, Enter on the last quantity adds a row, one empty row always left.
- [x] Brisage: live cost, rune value, missing prices and profit.
- [x] Brisage: rune prices frozen at save; an edit keeps the frozen price of runes already there; runes saved without a price take the first price known later.
- [x] Summary: balance, stock and its value at HDV price, received (net sales, taxes, runes, missing prices), spent (crafts, FM, purchases).
- [x] Table per item: crafted, sold, shattered, stock, spent, received, margin, balance, with their details, and sales without a noted craft.
- [x] Per item shortcuts: note a craft, a sale (quantity = stock), a brisage (quantity = stock, cost = stock cost).
- [x] History: date, kind, item, runes, quantity, amount, tax, per unit; newest first.
- [x] Every column of both tables sorts both ways, empty values last.
- [x] Edit and delete any entry, with a confirmation; the entry being edited is highlighted; deleting it empties the form. While an entry is edited, no « Noter » button is selected: pressing one starts a new entry and leaves the edited one as it was.
- [x] Copy a name with the button beside it.

### Smithmagic recorder

- [x] Start and stop; status of the reading; item in the forge; warning when the stocks cannot be read.
- [x] Optional item chosen before starting; otherwise recognised by the exact name of a known craft, then on DofusDB by its ranges and its name, then by the close name of a known craft.
- [x] Counts runes from the fall of their stocks, with the rules of ADR 10.
- [x] Sessions kept until saved or removed: change the item, correct a quantity, add a rune by hand (transcendence included), set missing prices.
- [x] Remove a session with undo, resume it, save it as a smithmagic entry with frozen prices.
- [x] Resume or edit a saved smithmagic from the history, keeping its id, date and prices.
- [x] The last reading is still taken for 2 seconds after stopping.

### Sales history of the game (app only)

- [x] While the hôtel de vente is watched, opening « Historique des ventes » adds the sales of crafted items, with the game's date, quantity, amount and the 2 % tax ([ADR 16](adr/0016-game-sales-history.md)).
- [x] A sale is never added twice, and an undone or deleted one does not come back.
- [x] A sale already typed after it happened is linked, not added; « + » in « Historique » adds it anyway.
- [x] Sales that the crafts did not cover at the date of the sale wait in « Suivi », to add or ignore. They are folded into one line, which opens to show them and disappears when none is left.
- [x] The whole batch can be undone from the overlay or the app.
- [x] The list can mix sold and unsold items. Every clear row is kept for later, crafted or not, with the character on which it was first seen. There is no page for this history yet.
- [x] The history is shared by the characters of an account, so opening it on another character adds nothing and does not bring back a handled item.
- [x] « invendus à remettre en vente » folds the unsold items into one line, with their lot price, date and « vu sur » the character. It says when the price asked was higher than the saved HDV price. « Remis en vente », « Ignorer » and « Tout ignorer » can be undone. The balance does not change.

### How it was checked

- `TrackingParityTests` compares ledgers, totals, sorting, amounts, dates, forge labels and stock counting with the site's modules, on random logs ([ADR 15](adr/0015-windows-port-parity.md)).
- `ForgeReadingTests` reads forge screenshots, once with recorded OCR and once with Windows OCR.
- `TrackingTests` covers the forms, the recorder, editing, frozen prices and changes written by the site.
- Screens looked at in the real app with a temporary database, in both themes.
- `SalesHistoryTests` reads a real sales history window, with made-up dates, prices and total, with Windows OCR, and covers scrolling, filtering, doubtful readings, matching and undo.
- `GameHistoryTests` reads three windows with unsold items with Windows OCR. They are real windows whose dates, quantities, prices and counters were replaced by made-up ones, drawn with digits of the same pictures. The third is at the usual Windows scale, with rows copied and « INVENDU » badges pasted in. It also covers scrolling, sorting, filters, two characters, restarts and backups.
- Not checked: recording a real smithmagic in the game, and reading the sales history in the game itself.

### Differences

- The two tables share one place, switched by « Bilan par objet » and « Historique ». The choice lasts until the app closes.
- The totals and the table come first. « Noter » is a row of buttons beside the title.
- The form is closed until a kind is chosen under « Noter », and « Fermer » closes it. It opens in a panel beside the results and scrolls by itself. The tables leave out some columns while it is open (except in a wide window), and in a narrow window also the shortcuts of « Bilan par objet » and the dates of « Historique ».
- Beside the tabs, a note says that « Marge » covers only the items sold or shattered, and that « Solde » also deducts the stock.
- Each item has one amount per column. The parts of an amount, the level and the sales without a noted craft open under the row. With unpriced runes, the income, the margin and the balance start with « ≥ », in the table, the totals and « Historique », and have no gain or loss colour. So does the stock value when an item in stock has no price. All of them are lower bounds, because a missing price can only add to them.
- A brisage being noted with an unpriced rune shows its runes and its profit with « ≥ ».
- Craft, sale and brisage say what was saved and can be undone.
- A smithmagic that cannot be saved says why.
- In a smithmagic being recorded, emptying a quantity and leaving the box removes the rune, with undo.
- « Compléter les prix », or a click on a name, opens the item in the Prix page. The site copies the name on click.
- The app looks for the forge every second instead of every 0.35 s, and reads at the same pace as the site once it is found.
- A loss under half a kama reads « 0 k »; the site shows « -0 k ».

## 2. Calcul de brisage (`/brisage`)

- [x] Item search among equipment; lines built from the item's effects, maluses without runes.
- [x] Jets: min, average, max presets; minus and plus buttons; typed value kept inside the item's range.
- [x] Coefficient (100 by default), remembered per item.
- [x] Item price; without one, the profit is counted against the craft cost.
- [x] Price of each rune editable in the table.
- [x] Runes and kamas per line, with and without focus; total without focus; three best options ranked.
- [x] A coefficient that is not above 0 is marked and says why.
- [x] Best result, profit, break-even coefficient, and what is missing to know them.
- [x] Exos: add, choose among characteristics not used yet, remove.
- [x] Focus to record: best by default, or chosen.
- [x] « Noter ce brisage » opens the form with item, cost, coefficient and rounded runes.
- [x] Read a capture of the item (picked, pasted, dropped): item, level, jets, exos; unread lines highlighted; choice of the item when it is not recognised.

### How it was checked

- `ShatterParityTests` compares forecasts, break-even coefficients, lines built from effects, jets, exos and the reading of a tooltip's text with the site, on random inputs.
- `ShatterCalculatorTests` covers the page: focus, coefficient, craft cost, exos, captures, and the form it fills.
- In the real app, on a temporary database: real items, a drawn tooltip read by Windows OCR, both themes.

### Differences

- With a rune price missing, the site shows no result. The app shows what is known with « ≥ » (« ≤ » for the break-even coefficient), names the missing runes, and ranks nothing until every price is there.
- The coefficient is saved only when it was typed. The site also saves the default 100 when the field is left without a change.
- The 2 % sale tax is taken off the runes in the best result, the profit and the break-even coefficient, with the same calculation as the detail in Prix (`ItemVerdict`). The site does not count it. The value of each line, the total without focus and the « Focus noté » list stay before tax.
- The answer comes first, under the fields: « Si tu l’achètes » against the item price, « Si tu le craftes » against the recipe, as in the detail of Prix. It gives no verdict that a missing price could reverse, nor with the coefficient of 100 % shown by default, until that one is typed. Until then the profit has no colour and the break-even coefficient is only to be compared with the one of the game.
- « Suivi des objets » and « Noter ce brisage » still count the runes before tax. The form says so under « Runes obtenues ».
- A malus shows its sign in its value and its range, lowest first (-20 to -16). The site shows « 18 » between « -16 » and « -20 ». Both count a malus as giving no rune.

### Open points

- The site also reads a ShareX capture of the item. In the app, Win+Shift+S then Ctrl+V does it. The app's own capture key still reads the auction house only: finding a tooltip in the whole game window needs real screenshots to be reliable.
- The label « Le coefficient actuel est rentable. » compares with the rounded break-even coefficient. At 100 %, an item that costs 1 004 k and yields 1 000 k after tax needs 100.4 %, rounded to 100 %, so it is called profitable. The profit shown is right.
- ADR 2 says that rune counts are rounded to whole runes. The forecast keeps hundredths, and « Noter ce brisage » rounds them: 75.5 runes at 10 k are worth 755 k in the calculator and 760 k in the log.

## 3. Ressources (`/prix`) and Équipements (`/equipements`)

- [x] Search by name or id, by category and type, 50 per page; retry when DofusDB is down.
- [x] Price, craft cost, « ≥ » with missing prices, item detail with its recipe and editable ingredient prices.
- [x] Saved prices alone in one list. Only in the app. A search there offers to go on in the whole catalogue, for the items that have no price yet.
- [x] Add an item to the craft list from its detail.
- [x] Sale, brisage and craft compared in the item's detail. Only in the app.
- [x] Copy a name with the button beside it, in its row or its detail.
- [x] A click on an item name in any page opens its detail here, with or without a saved price. « Retour à … » leads back to the page, its tab, its place and the item. « Calculer le brisage » offers « Retour à « Prix » » in the same way, until another item is chosen. A name of the Prix table opened with no detail on screen has no way back. Only in the app.

### How it was checked

- `CraftListParityTests` compares the cost of random recipes with the site, missing prices included.
- Screens looked at in the real app with real items, in both themes.

### Differences

- The two pages of the site are one page, with a category.
- Each price says when it was seen, in a sortable column. A price older than 7 days is greyed.
- An item's detail compares selling it, shattering it and its craft cost, and says what pays most for an item already owned and for one to craft. The site only shows the recipe there.
  - « Noter la vente » opens the sale form with the item, one unit and its saved price.
  - The brisage is the best result of « Calcul de brisage » with average jets and the saved coefficient. The 2 % tax is taken off it as off the sale, on both pages.
  - The advice comes right under the name. The recipe is in two columns, with the quantity and the cost under each name.
  - Without a saved coefficient, no result is shown: the detail gives the coefficient above which the brisage beats the sale.
  - An answer that rests on a price older than 7 days says so.
  - With a missing price, amounts carry « ≥ » or « ≤ », and a choice is marked only when it holds whatever the missing prices are. Crafting is advised as soon as one way of using the item is sure to pay.
- The search field says what it searches. « Type d’objet » only shows in the categories of the catalogue.
- When a category cannot be loaded, the table is emptied, says so and offers to try again.
- A search that finds no saved price offers to search the whole catalogue.

## 4. Liste de craft (`/crafts`)

- [x] Add an item; the same item in the same group adds to its quantity.
- [x] Quantity, group (typed or picked), split one unit onto its own line, remove.
- [x] Filter by one or several groups or « Sans groupe »; adding while one group is shown puts the item in it.
- [x] Clear the list or the groups shown.
- [x] Total cost, items, different resources; « ≥ » and missing prices; retry failed recipes.
- [x] Shopping list with editable prices and subtotals.
- [x] For each item to craft: its HDV price, editable and shared with Prix, its craft cost and the difference, per unit. Only in the app.

### How it was checked

- `CraftListParityTests` plays the same random edits (add, quantity, group, split, remove) on the site's store and on the app's, and compares the list after each one, then the groups, the filter, the costs and the shopping list.
- `CraftListTests` covers the page: groups, undo, wrong quantities, failed recipes and changes written by the site.
- Screens looked at in the real app with real items, in both themes.

### Differences

- The two tables share one place, switched by « Objets à crafter » and « Ressources à acheter ». The choice lasts until the app closes.
- The missing prices are a link to « Ressources à acheter », with the unpriced resources first and the cursor in the first price. That order holds until the link is used again or « Objets à crafter » is opened, so a row does not move once its price is typed.
- Removing a line and clearing the list can be undone.
- « Coût de craft (k/u) » is the site's « Coût unitaire ». « Différence (k/u) » is the HDV price minus this cost. It leaves out the 2 % tax, which only matters when an item is sold. Without an HDV price or any ingredient price, it shows « – ».
- With some ingredient prices missing, the craft cost starts with « ≥ » and the difference with « ≤ ». The difference then has no gain colour, but a loss keeps its colour, because the missing prices can only make it worse.
- In a narrow window, « Objets à crafter » leaves out « Sous-total ».

## 5. Items FM (`/items-fm`)

- [x] Rune chosen among those with a density, searched by name or effect.
- [x] Rune cost: bought, or made from 3 of the tier below or 9 simple ones, whichever is cheaper.
- [x] Items by trade, then type, level range, text; sorted by any column, both ways; 40 shown.
- [x] Jet, number of runes, density, item price, cost per 1 000 density, explanation.

### How it was checked

- `SmithmagicSearchParityTests` compares the runes and trades offered, the rune costs, and the items kept, their values and their order with the site, on random inputs.
- `SmithmagicSearchTests` covers the page, the saved lists, and DofusDB being down.
- Screens looked at in the real app with real items, in both themes.

### Differences

- The site downloads the items again in each session. The app keeps them by type in `equipements`, and downloads a type again only when DofusDB's game version or item count changes. Without a connection it uses the saved ones.
- The explanation is the tooltip of the cost, not a column.
- Changing the rune shows its items at once when the trade is already loaded.
- The sort list has the names of the columns, and a click on a heading does the same. « Runes » is the site's potential and stays the first order. « Jet » and « Prix item » are new. Items without a price come last both ways.
- The page says how many shown items have no price and leads to the first empty field. A rune without a price has a link to its detail in Prix, with a way back.
- The site keeps the filters in the page's address. The app forgets them when it closes.

## 6. Élevage (`/elevage`)

### Étable

- [x] Three families, each with its own stable, plan and settings.
- [x] Names typed or pasted (words, JSON list, `mounts`/`illisibles`), cut names completed, refused names listed.
- [x] Stable captures, several at once, picked, pasted or dropped: names repaired, corrections and unreadable rows listed.
- [x] Inventory by generation and colour, males and females.
- [x] Objective génétons or succès; obtained colours by generation; only aim at missing colours.
- [x] Plan without blocking the window, cancelled by a newer one.
- [x] Pairings by generation of the baby, last pairings apart, done boxes, progress, hide done ones.
- [x] Parents, target, chance, potion and its reason, names of the baby, off-target warning, other births possible.
- [x] G1 to capture and why, impure G1 to leave aside, rejected and unmatched counts.
- [x] Clear the stable.

### Noms à coller

- [x] Clipboard follows the plan: male, female, baby; Ctrl+V in Dofus moves on, F8 and Shift+F8 step.
- [x] Births read on screen: name copied, pairing ticked, log of the last 8, twins one after the other, late sex, errors.
- [x] Clicking a name anywhere copies it and moves the queue there.

### Couples and Carburants

- [x] Births possible for two parents, chances and names; checks on the name and sex.
- [x] 13-letter name builder, captured mounts, colour codes of the family.
- [x] Fuels by category: recharge, cap, ×1 price, kamas per 10 000 points, cost of the tier, best per tier.

### How it was checked

- `BreedingParityTests` compares with the site, on random stables of the three families: plans with both objectives and their potions, the order of the pairings, the births of a couple, built names, typed lists, repaired names, stable captures, births read on a card and fuel costs. It also replays whole listening sessions (births, twins, late sexes, pastes, F8, copied names, ticked rows, busy clipboard) and compares the clipboard, the queue, the ticked rows and the log after each event.
- About 7,200 generated plans were identical, up to 400 names each, before the page was built. The later comparisons ran on the committed set and on three larger ones.
- `BirthScreenTests` reads birth screenshots, with recorded OCR and with Windows OCR. `StableStoreTests` covers changes made by the site to another field. `StablePageTests` covers the page.
- A plan written by the app was read back with the server's and the site's own code.
- Screens looked at in the real app with a temporary database: all four tabs in both themes.
- Not checked: a real stable capture, a real birth, and Ctrl+V and F8 pressed in a window in front. Only the choice of keys and what follows them are tested.

### Open points

- A small birth card in a 2560 px wide window can be missed, on the site as in the app: at that width the picture is only enlarged twice before Windows reads it.
- A stable capture is read enlarged, then at its own size if a row is unreadable, and only the reading with the most names is kept. A name read only by the other one is lost.
- Clearing the stable cancels the plan being computed, but not a capture being read: its names are still added.
- ADR 3 leaves aside impure G1, such as a Pourpre born of Pourpre × Orchidée. The planner only looks for them among the mounts left after pairing, so it can pair FPOPOPOPOOROR with MININSAUVSAUV.

### Differences

- « Étable » follows the order of work: the captures, the mounts by colour, then the objective with « Calculer les reproductions ». The list of names is folded. « Corriger les noms », beside the mounts that could not be used, opens it on the first refused name.
- The family is a list beside the title, hidden on « Carburants ».
- The pairings and « Noms à coller » have their own tab, « Reproductions », opened after the calculation. « Noms à coller » is shown once the family has a plan, or while the names are being followed.
- The plan says when the stable or the objective changed since it was made, and offers to compute it again. The app keeps a fingerprint of the request in `settings`. For a plan made by the site, it only sees that a mount of a pairing is gone.
- The G1 to capture are also counted above the pairings.
- The report of a capture belongs to its family and covers every capture read together. On the site it stays on screen when the family changes, and only shows the last capture.
- The rows marked `illisibles` in a pasted list are shown. The site reads them and says nothing.
- Clearing the stable can be undone.
- A new plan or another family restarts the names at the first male. The site keeps the old row highlighted and gives it to the next birth.
- Every name of the page moves the queue. On the site, those of the baby in a pairing row, of the impure G1 and of Couples are only copied.
- When a second reading picks another row, the first one is always unticked. The site switches its box, so it ticks a row the player had already unticked.
- If the clipboard is busy when a twin's name should follow, the app keeps the name and says so. The site loses it and says it was copied.
- The fuel page has no link to DofusDB.

## 7. Shared tools

- [x] HDV capture read, matched, reviewed, corrected and undone.
- [x] Paste or pick a capture.
- [x] Drop a capture on the window. It goes to the calculator on « Calcul de brisage », and to the price reader elsewhere.
- [x] Capture to check: « Captures à vérifier » in the menu counts them and opens or reduces the panel. The new and saved prices are side by side. The item list opens with « Changer d’objet », or by itself when the item is not recognised; enlarge the capture, message while an image is being read.
- [x] Export, import and clear prices.
- [x] Light, dark or system theme.
- [x] A click outside a text box, on any page, leaves the box and saves its value as Tab does.
- [x] Prices, log, coefficients, craft list, smithmagic sessions and stables stored in one database ([ADR 13](adr/0013-shared-data.md), [ADR 14](adr/0014-shared-work-in-progress.md)).
- Changes made to the database by another program are not picked up while the app runs. Only one app at a time uses a data folder.
- ShareX import is not needed: the app reads the screen itself.

### Differences

- In a window under 1500 px, the capture to check opens over the page, from its button in the menu. Under 1100 px the menu only shows icons (the eye and the flag are crossed out when their reading is off), and tables leave out some columns: type in Prix, runes and kamas without focus in Calcul de brisage (still in a tooltip), and crafted, sold and shattered counts in Suivi. In a wide window, pages use up to 2000 px and tables share the extra width between their columns. From about 1650 px (or 2000 px with the capture panel beside the page), Prix shows the item beside its table, Élevage puts its cards side by side, and Items FM has its filters on one line. From about 1750 px, Suivi keeps all its columns with the form open.
- An ignored capture can be put back.
- The site shows one capture at a time. The app keeps every capture to check, the latest first, even after a restart.
- An import that is not valid changes nothing in the app and says why.
- As on the site, the export leaves out the craft list, smithmagic sessions and stables. The daily backups hold everything.

## Treasure hunts (app only)

- [x] The « CHASSE LÉGENDAIRE » panel is read wherever it is, and `/travel x y` for the next clue is copied once ([ADR 17](adr/0017-treasure-hunt-helper.md)).
- [x] The overlay and the « Chasse au trésor » page show the clue, distance, direction and target, and can copy again.
- [x] Any found clue can have its position corrected.
- [x] Clues validated during a step, with a blue marker and « VALIDÉ », count as found and keep their positions.
- [x] A target that DofusDB gives off the straight line is used, with the number of maps to cross.
- [x] A Phorreur found off the line, for example after a bridge, starts the next clue from the player's position. When a position is asked for, the player's last one is offered.
- [x] A switch at the top of the page turns the reading on and off, like « Suivre les chasses au trésor » in the menu and the tray. When it is off, the page says what to do.
- [x] DofusDB answers are kept on disk and reused without network.
- `TreasureHuntTests` reads crops of real panels with Windows OCR, and covers the chain, the clipboard, doubtful readings and the kept answers.
- Not checked: a hunt followed live in the game, and the look of a failed attempt.

## Multicompte (app only)

- [x] The open Dofus windows are listed by character, in an order the user chooses with « Réordonner » and the app keeps ([ADR 19](adr/0019-multiple-accounts.md)). A click brings the window forward.
- [x] Each character shows when its inventory and its bank were last read. Characters that were read but are not open come last, marked « Pas ouvert ».
- [x] Ctrl+Alt+D and Ctrl+Alt+Maj+D bring the next and previous account forward. From another program, both go back to the last active account. After « Tour de clics », they start from the account on screen, even when Windows has left another one active.
- [x] Ctrl+Alt+1 to 4 go straight to the first four accounts, only while Dofus is in front.
- [x] « Tour de clics » brings the next account forward after each click, and stops after one round. Ctrl+Alt+C starts and stops it. The last round is described in `tour-de-clics.txt`, without names.
- [x] The shortcuts can be turned off in Réglages. One taken by another program is marked « Déjà pris » on the page.
- [x] The app keeps the pictures, quantities and times of the cells shown in « Inventaire » and « Banque », by character, and joins scrolled views ([ADR 20](adr/0020-find-an-item-among-characters.md)). An option in Réglages turns this off.
- [x] « Retrouver un objet » lists the characters where an item was seen, with the quantity or « Quantité non lue », the place and the age of the reading. Close pictures show « À vérifier ». A character that is not open is marked « Pas ouvert ». A click on another brings its window forward.
- `InventoryTests` covers quantities, cut and covered cells, joined and filtered views, damaged files and uncertain matches, on crops of real grids.
- `MultiAccountTests` covers names, order, switching, rounds and their log with invented windows. `WindowChangeTests` covers how a window is raised when Windows refuses to activate it. `MultiAccountPageTests` covers what the page says about characters, results, shortcuts and options.
- Not checked: the title of a real window, and everything that needs the real game, mouse or keyboard.

## Comte Harebourg (app only)

- [x] The « Comte Harebourg » page turns on help drawn over Dofus, off by default ([ADR 21](adr/0021-harebourg-overlay.md)). It explains the steps of the fight.
- [x] The cell of the character who is playing is found by itself, from the green tile with white brackets the game draws under them, and followed when they move or the turn changes. When the tile disappears, the last cell stays.
- [x] Ctrl+Alt+P marks the cell under the mouse when the one found is wrong. That mark holds until another cell is found. The shortcut is held only while the help is on, and the page says when another program has taken it.
- [x] A panel over the game has the five life ranges and the count of melee hits. It can be moved, and the game keeps the keyboard. Choosing a range sets the count back to 0.
- [x] With the mouse over a cell, « VISE » marks the cell to aim at to hit it, and « TOMBE » marks where the spell goes if it is aimed at. The panel says when that is outside the room, in a wall or in a hole.
- [x] Each Dofus window keeps its own cell, life and hits until it closes. Only the switch is saved.
- `HarebourgTests` covers the rotation, the cells of the capture, several window sizes and the texts of the panel.
- `TurnMarkerTests` finds the tile on a crop of a real fight, at several sizes and compressed, and finds nothing on a crop without it.
- Not checked: the tile followed live in the fight, its look on an enemy's turn or under the mouse, clicks passing to the real game, and window proportions other than the one of the only capture. Range, line of sight and life are not read.
