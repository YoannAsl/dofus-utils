# 16. Record sales from the game's sales history

Status: accepted. Extends [ADR 12](0012-native-windows-app.md) and [ADR 13](0013-shared-data.md).

## Context

The game lists past sales in « Historique des ventes ». Reading them saves typing, but a wrong or repeated sale would falsify the balance without anyone noticing. OCR of this window drops or swaps digits depending on its size.

## Decision

### Reading

- The window is found by the existing hôtel de vente watcher, in the rough reading it already makes. There is no second capture loop, and the detailed reading runs only when the text of the list changes.
- Each value is read three ways, up to three times, and needs two readings that agree and none that contradict.
- When the whole list is visible, the amounts of the sold rows must add up to the game's « Total ». When it is not, each amount needs three identical readings.
- The order of day and month is taken from the rows themselves. If both orders are possible, nothing is saved.
- Each row is sold, unsold or uncertain, from the pixels between « Quantité » and « Prix ». It is sold only if every reading finds that area empty, and unsold only if the red frame of « INVENDU » is there. An uncertain row is not saved.
- The total leaves out unsold items, so their amounts always need three identical readings.
- If more sold or unsold rows are visible than the game counts, nothing is saved.
- A doubtful row is not saved. The next clear reading saves it.

### What is recorded

- Every sold or unsold row read clearly goes into the history: date, item, quantity, price of the lot, state, and the character on which it was first seen, from the title of the game window. The history never changes stock or the balance.
- A row whose name is cut or not in the catalogue keeps the name as read. It is left out if the readings of the name differ. It takes the item once the catalogue knows it.
- Rows repeated within one minute are counted. As the player scrolls, a reading is joined to the previous ones when they share at least four rows, of two kinds or more, without any contradiction. Otherwise only the visible rows count, so a copy may be missed but is never invented.
- The game shares this history between the characters of one account on one server. A row is therefore matched against every record, whatever the character, as for the balance. The character only says where the row was first seen, and is filled in later if it was unknown.
- Rows read on two characters are never joined into one list, because the two histories may differ.
- Only sales of items with a recorded craft go further, with the rules below.
- A game sale matches a typed sale of the same item, quantity and amount, typed from the minute of the sale up to 7 days after it. The closest in time is linked, one to one. A sale typed before the game's time is another sale.
- A sale is added only if the crafted stock covers it at that date. Otherwise it waits for the user, and is never added on its own later, even if stock is freed by an undo.

### Storage

- Handled sales are rows of the `settings` table, named `vente-du-jeu:` followed by date, item, quantity, amount and copy number. The copy number separates identical sales of the same minute.
- The history is the table `game_history`, created when missing and outside the versioned schema. An older app ignores it and keeps working. A later schema step that touches it must expect it to exist.
- « Remis en vente » and « Ignorer » are kept on the record, so the item does not come back when its row is read again.
- Backups hold the history. The export of « Gérer les prix » does not.
- The schema stays at version 3, which the Python server accepts.
- Trades and handled sales of one reading are written in one transaction.
- Undoing or deleting a sale keeps its row, so it does not come back.

## Consequences

- A craft recorded late does not add its waiting sale. The user adds it from « Suivi ».
- More copies of a row in one minute than fit on screen are counted only if the edge of the run is seen while scrolling. The count can be too low.
- Two accounts that have the same item, quantity, price, state and minute count as one. So do two rows whose date or price differ only by digits that OCR confuses, unless both are visible together.
- One unreadable amount in a fully visible list holds back the whole list until it is read clearly.
