# 10. Smithmagic (forgemagie) cost log

Status: accepted. Written for the site; the app follows the same rules ([ADR 15](0015-windows-port-parity.md)) and keeps sessions in its database ([ADR 14](0014-shared-work-in-progress.md)). File names and storage keys refer to `site-v1.0` ([ADR 18](0018-windows-app-only.md)).

## Context

The player wants to know what smithmagicking a crafted item cost, next to what the craft cost. Retyping every rune is too slow, and a failed attempt leaves no trace on the item's lines.

## Decision

### Counting runes by their stock

- The forge shows the player's stock of each rune (simple, Pa, Ra) at the right of each line. Every attempt takes one rune out, whether it succeeds or fails, so runes used are the fall in stock. The history panel was not used: it identifies a failed rune only by a small icon.
- Counting differences, not events, means readings may be skipped: a line scrolled away or unread catches up when it is next read.
- Runes cannot be bought while the forge is open. A rise seen after the forge was closed is a purchase and counts as nothing. A rise while it stays open gives back what was counted, since the fall was a misread or a rune taken back out of the slot. Only the part above the starting stock is treated as bought.
- A change of more than 20 runes, or a fall to 0 or 1 from 5 or more, waits until the next reading agrees or the screen stays unchanged (`settled`). It is forgotten if the forge closes first. A misread rise is undone when the stock falls back to its old level.

### Reading the stocks (`server/src/dofus_ocr/rune_stock.py`)

- Windows OCR skips isolated one or two digit numbers and reads the rune icons behind the digits as characters. The digits are white and in one font, so they are isolated by whiteness and matched against ten glyphs taken from a game screenshot.
- Column positions are proportions of the distance between the `Min` and `Modif.` headers, measured on two screenshots with different interface sizes.
- Columns are split by position: a five digit stock ends a few pixels from the next column.
- The columns are then shifted to where the first digits of the simple runes really start: a few pixels of error moved a digit into the next column, read as 1000 runes more or a stock ten times smaller.
- A number with a hidden first digit, a gap, an unknown glyph or a cut row is returned as null, never guessed.
- While the forge window fades in or out, or is dimmed, digits are misread (19 as 17, 112 as 117) and a small stock looks like an icon without a number. A table whose contrast is below 215 is left unread: the digits were read right down to 85 % opacity and wrong from 80 %.
- A slot with an icon and no number is taken as 1 and a flat slot as 0. Because something covering the cell looks the same, such a fall waits for confirmation.

### Recording (`front/src/stores/smithmagic-log.ts`)

- The player can choose the item before recording; every rune then goes to it. Otherwise the item is recognised.
- The item name is the first line of the history panel and scrolls away after a few runes. The min and max of the lines stay visible and nearly always belong to one item, so they tell items apart when the name is missing, and three of them are enough to look the item up on DofusDB. A candidate needs 70 % of the read ranges and no equal rival; otherwise the player picks the item in the session.
- A title in the history panel is told from a scrolled effect line by its capitals.
- A session is one item in one recording. It is kept in `dofus-fm-sessions-v1` until it is saved or removed, and its rune counts can be corrected. A rune whose count comes back to 0 leaves the session.
- Starting again continues the unsaved session of the same item. A saved forgemagie is resumed from the history: it reopens as a session that keeps its id, start date and frozen prices, and saving replaces the entry. A rune already in the entry keeps its frozen price for the new uses.
- Saving creates a trade of kind `smithmagic` with the runes and their unit prices at that time, so later price changes do not move it. The ledger adds it to the cost of the item, which also lowers the margin of its sales.
- The trade is dated when the session started, so it precedes the sale of the item even if it is saved afterwards.

## Consequences

- A rune that has no line on the item (an exotic one, such as Ga Pa on an item without AP) shows no stock and is not counted. It is added by hand.
- Transcendence runes (Ta, Pata, Rata) are not read from the forge either. They are added by hand, from their own list next to the forge runes, and priced like any resource.
- Two copies of the same item made in one recording share a session.
- Runes used within about a second of leaving the game can be missed.
