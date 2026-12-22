# 16. Record sales from the game's sales history

Status: accepted. Extends [ADR 12](0012-native-windows-app.md) and [ADR 13](0013-shared-data.md).

## Context

The game lists past sales in « Historique des ventes ». Reading them saves typing, but a wrong or repeated sale would falsify the balance without anyone noticing. OCR of this window drops or swaps digits depending on its size.

## Decision

### Reading

- The window is found by the existing hôtel de vente watcher, in the rough reading it already makes. There is no second capture loop, and the detailed reading runs only when the text of the list changes.
- Each value is read three ways, up to three times, and needs two readings that agree and none that contradict.
- When the whole list is visible, the amounts must add up to the game's « Total ». When it is not, each amount needs three identical readings.
- The order of day and month is taken from the rows themselves. If both orders are possible, nothing is saved.
- If the game reports unsold items and the list is not filtered on sold ones, nothing is saved, because an unsold row cannot be told apart.
- A doubtful row is not saved. The next clear reading saves it.

### What is recorded

- Only items with a recorded craft count. The others are ignored.
- A game sale matches a typed sale of the same item, quantity and amount, typed from the minute of the sale up to 7 days after it. The closest in time is linked, one to one. A sale typed before the game's time is another sale.
- A sale is added only if the crafted stock covers it at that date. Otherwise it waits for the user, and is never added on its own later, even if stock is freed by an undo.

### Storage

- Handled sales are rows of the `settings` table, named `vente-du-jeu:` followed by date, item, quantity, amount and copy number. The copy number separates identical sales of the same minute.
- The schema stays at version 3, which the Python server accepts.
- Trades and handled sales of one reading are written in one transaction.
- Undoing or deleting a sale keeps its row, so it does not come back.

## Consequences

- A craft recorded late does not add its waiting sale. The user adds it from « Suivi ».
- One unreadable amount in a fully visible list holds back the whole list until it is read clearly.
