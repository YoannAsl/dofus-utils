# 9. Smithmagic (forgemagie) forge reader

Status: accepted. Written for the site; the app follows the same rules ([ADR 15](0015-windows-port-parity.md)). The reader is now in `AtelierDofus.Core/Smithmagic`; the Python file and `/api` refer to `site-v1.0` ([ADR 18](0018-windows-app-only.md)).

## Context

The smithmagic cost log (ADR 0010) needs the item and its lines as the Dofus forge shows them. The game offers no way to read them other than the screen.

## Decision

The reader is `server/src/dofus_ocr/smithmagic.py`, served on `/api/smithmagic`.

- The watcher OCRs the whole Dofus frame only to find the forge: the `Min`, `Max`, `Effets` and `Modif.` headers, the item name level with them on the left, `reliquat :` above and `Vider l'historique` below. After that it OCRs only that region, and only when at least 4 pixels of it changed: a single digit changing moves the mean frame difference too little.
- `Vider l'historique` is often missed when the frame is only doubled (a 2560 px window). The region then runs to the bottom of the frame, and the rows stop at the first gap wider than 2.5 times the usual row spacing, which drops the HUD below the forge.
- Small isolated numbers (the min and max columns) are missed on the full frame but read on the cropped, upscaled region.
- Rows are grouped by height. The min and max columns are split halfway between their headers. The effect value is the last number before the label, since OCR reads the effect icon as `a`, `0`, `@` or `G)`.
- The server returns raw rows; the front matches labels to characteristics (fuzzy, with the `%` flag deciding between fixed and percent resistances).

## Consequences

- The capture reads screen pixels, so nothing may cover the forge window and Dofus must be in front.
- An overlay showing the odds of each rune was built on this reader and dropped before merging. Its code and formulas are in PR #17.
