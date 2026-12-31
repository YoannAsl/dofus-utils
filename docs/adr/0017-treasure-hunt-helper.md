# 17. Follow treasure hunts and copy the travel command

Status: accepted. Extends [ADR 12](0012-native-windows-app.md).

## Context

A legendary hunt gives a start, an arrow and a clue. The player looks the clue up on DofusDB and types `/travel x y`. The app can read the panel and do the lookup, but a wrong position costs an attempt, so a doubtful reading must never be copied.

## Decision

### Reading

- The hôtel de vente watcher also finds the « CHASSE LÉGENDAIRE » panel in the frames it already takes. There is no second capture loop. The panel is read again only when it changes.
- Two readings must agree. Coordinates are also checked against the shapes of the glyphs, because OCR reads the closing bracket as a 1.
- The marker at the right of a clue says whether it is found: white is not found, yellow is found. A blue marker with a « VALIDÉ » tag is a found clue that the game has confirmed, after the player pressed « VALIDER » during the step. Another colour, or a blue marker without its tag, is an unknown state. « EN COURS » is on every line and does not mark the current clue.
- A panel that does not fit these rules is refused. The app keeps a crop of the panel alone, 5 at most, so that the unknown state can be studied.

### Chain of positions

- Each clue starts from the position of the previous one, the first from « Départ ». The chain is rebuilt from the visible lines, so the app can start in the middle of a step.
- The target is the nearest map that has the clue in the direction of the arrow. DofusDB follows the paths of the game, so its maps can be off the line: from [13,-65] downwards, the eighth map is [12,-57]. « Nearest » and the number of maps shown are its `distance`, the number of maps to cross.
- If the nearest map with the clue is behind the start, or farther aside than ahead, nothing is copied. An answer with no map in the direction of the arrow is refused.
- A « Phorreur » has no fixed place. The next clue starts from the player's map when its marker is clicked, if that map is on the line. If the app started later, the player's current map is used only if it is on the line, and the app says it is an assumption. Otherwise the user types the position.
- The path can leave the line, for example over a bridge in Pandala: from [23,-28] to the left, a Phorreur was at [16,-26]. When DofusDB does not know the found clue, the player's map at the click is also used off the line, if it is ahead in the direction of the arrow and not farther aside than ahead. For the rest of the step, or until a later position is typed, the app shows that position and says that the start is off the line, so that a wrong one can be corrected.
- When the app has to ask for a position, it offers the last one it saw for the player, but only for the last found clue and never a position seen before that clue was found. After a late start, a map off the line is only offered, never used without a click.
- A typed position needs a second confirmation only if it breaks the same limit.
- After a failed attempt or with an unknown marker, nothing is copied until a position is corrected. An attempt that is used up while every found marker turns blue has not failed, unless a found clue was taken back.

### Clipboard

- The command is copied once per clue, only while Dofus is in the foreground. The app never sends keys, clicks or messages to the game.

### DofusDB answers

- Answers are kept in `indices-chasse.json`, outside the database, by start and direction. Those kept before the distances were saved hold only maps on the line, and are still read. One answer holds every clue on the line.
- An answer is never reused for another start on the same line. DofusDB does not return the maps that have no clue, so a missing map cannot be told from an empty one, and a farther match could be chosen.
- An answer older than 30 days is asked again. If DofusDB is silent, the old one is used and its date is shown.
- A clue missing from a kept answer is asked for once more before the app says it is missing.

## Consequences

- Following hunts has its own switch. Until it is used, it starts in the same state as the hôtel de vente watching.
- The look of a failed attempt, of marker colours other than white, yellow and blue, and of long clue names has not been seen. They are refused or shown as unknown.
- If DofusDB refuses requests made outside its site, the lookup stops and the app says DofusDB does not answer.
