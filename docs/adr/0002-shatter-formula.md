# 2. Shatter (brisage) formula and rune values

Status: accepted. Written for the site; the app follows the same rules, checked by `ShatterParityTests` ([ADR 15](0015-windows-port-parity.md)). File names and `/api` refer to `site-v1.0` ([ADR 18](0018-windows-app-only.md)).

## Context

The Brisage calculator predicts the runes an item gives when shattered, with and without a focus. Community tools disagree on details, and DofusDB stores item effects in ways that need interpreting.

## Decision

- Each positive line weighs `3 × jet × characteristic weight × level / 200 + 1`. The weight times the coefficient turns into runes of that line, each worth `characteristic weight × rune value`.
- A focus keeps the focused line's weight and adds half the weight of every other positive line, all paid out in the focused rune. Maluses give nothing. Exotic lines add weight but cannot be focused, and have no roll bounds.
- We do not copy DoFocus, which divides each line by its own rune value before pooling. That inflates the focus on runes worth more than one point (Vi ×5, Ini ×10, Pod ×10).
- Expected rune counts are rounded to whole runes, as the game drops them.
- A characteristic shatters into its smallest rune. The other tiers only matter for prices.
- Rune value uses the current HDV prices. A rune without a price is reported as missing, never counted as zero kamas.
- The break-even coefficient is the one at which the best outcome exactly pays back the item cost, once the 2 % sale tax is taken off the runes, assuming runes scale linearly with the coefficient.
- Since December 2026, the app takes the 2 % sale tax off the value of the runes wherever it advises: in Calcul de brisage as in Prix. The site did not, and Calcul de brisage first followed it. `ItemVerdict` holds the calculation for both pages. The log of shatters keeps the value before tax.
- DofusDB stores a malus as its own effect with a positive range (for example 157 "-# Force"). An effect that is not a rune effect is treated as negative.
- Items FM offers an item for a rune when the item rolls the rune's characteristic with a positive value.

### Reading jets from a capture

- A capture of the item (pasted, dropped, picked or taken with the capture key while on Brisage) goes through `/api/ocr/text`. Lines shaped as a value then a characteristic are read as jets; the item is found by its name, and by its level when several items share it.
- The image is read twice, enlarged three then two times, and a line missing from the first reading is taken from the second: on game tooltips each size loses different lines. The OCR reads the icon before a value as a stray character or two and some digits as letters (`IO` for 10); both are tolerated, and the `[min à max]` range after the label is ignored.
- A read characteristic the item does not roll becomes an exo. A rolled line that was not read keeps its jet and is highlighted, never guessed. A fixed line (same min and max) is not flagged.
- Windows OCR drops very short lines such as `+1 PA` or `+1 PM`. On the item they are fixed lines, so nothing is lost; an exo PA or PM is missed and must be added by hand.

## Consequences

Results match the in-game shatter for single focuses but can differ from DoFocus on high-value runes. Tests in `front/src/lib/calculations.test.ts` pin the formula.
