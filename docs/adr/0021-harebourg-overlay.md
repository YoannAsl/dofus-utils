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

### Following the mouse

- The pointer is polled every 30 ms while Dofus is in front and every 250 ms otherwise. A mouse hook would run on every movement and could slow the pointer. Nothing is drawn again while the hovered cell is the same.
- The timer and the shortcut exist only while the help is on.

## Consequences

- If the game places the room differently in other proportions, the grid is wrong there and another capture is needed.
- The user gives their cell, life and melee hits by hand. A forgotten step gives a wrong answer.
