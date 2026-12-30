# 21. Help for the Comte Harebourg fight, drawn over the game

Status: accepted. Extends [ADR 12](0012-native-windows-app.md).

## Context

In this fight, spells are turned around the caster by quarter turns that depend on their life at the start of the turn and on melee hits. The user wants to see where a spell will go before casting it. They play four characters in four windows.

## Decision

### Geometry

- The room and its grid come from one capture of the fight, 2000 x 1070 pixels. The fit is within about one pixel of the tiles there.
- The room is assumed to scale with the height of the game area and to stay centred on its width. The grid is drawn until the player's cell is marked, so that the user sees whether this holds in their window.

### Windows over the game

- The marks are in a window that lets every click through. The panel takes clicks but is never activated, so the game keeps the keyboard. The app sends nothing to the game.
- Both windows are left out of screen captures (`WDA_EXCLUDEFROMCAPTURE`), so the app's own readings never see them. As a result, they are also missing from the user's screenshots.
- They are hidden when no Dofus window is in front, or when another Dofus window covers the one in front, as `DofusWindow.InForeground` does.

### Finding the character who is playing

- The game draws a green tile with white corner brackets under that character. For each floor cell, the app looks at a few points of the left, right and bottom corners. The character hides the rest.
- A corner counts when its bracket is white at three points and the tile beside it is green. A cell needs two corners of three, so that one can be hidden. Green movement cells have no brackets. If several cells match, nothing changes.
- The same cell must be seen twice in a row, 250 ms apart. A mark made by hand holds until a cell other than the last one found is seen.
- If Windows refuses to leave the marks out of captures, they could be read as brackets. The search is then off and the panel asks for the shortcut.
- The tile is under the character whose turn it is, whichever window shows it. Between their turns, a window can therefore mark the cell of another character.

### Following the mouse

- The pointer is polled every 30 ms while Dofus is in front and every 250 ms otherwise. A mouse hook would run on every movement and could slow the pointer. Nothing is drawn again while the hovered cell is the same.
- The timer and the shortcut exist only while the help is on.

## Consequences

- If the game places the room differently in other proportions, the grid is wrong there and another capture is needed.
- The user gives their life and melee hits by hand. A forgotten step gives a wrong answer.
