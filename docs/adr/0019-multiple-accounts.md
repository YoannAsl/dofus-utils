# 19. Switch between several accounts

Status: accepted. Extends [ADR 12](0012-native-windows-app.md).

## Context

The user plays several accounts in windows on one PC and switched between them with an AutoHotkey script. To click the same thing in every account, they changed window by hand after each click.

## Decision

- The app only changes which window is in front. It never sends or repeats a key, click or message, not even to be allowed to change the front window.
- The character is the title up to the first " - ". The real format has not been checked. A title that starts with the word « Dofus » has no character: its window is listed last and is not remembered.
- The order is a setting, by character name. Closed characters keep their place and new ones go last.
- Small windows, tool windows and windows owned by another are ignored. A minimized window is judged by its restored size.

### Shortcuts

- Next, previous and « Clic puis fenêtre suivante » work everywhere. A shortcut that is already taken is named on the page and tried again while the page is open.
- Ctrl+Alt+1 to 4 are held only while a listed Dofus window is in front. AltGr is Ctrl+Alt to Windows, so holding them all the time would block `~`, `#` and `{` on French keyboards in every program. They are still blocked in the game's chat.

### Clic puis fenêtre suivante

- A low-level mouse hook exists only while the mode is on. It passes every event on and ignores clicks made by software.
- The next window comes 150 ms after the button is released, so that the game sees the release first. A pointer that moved more than 8 pixels was a drag and does not count.
- Each window gets one click. After the last one, the account of the first click comes back and the mode stops.
- If Windows refuses to change the front window, the mode stops and says so.

## Consequences

- Windows normally gives the right to change the front window to the program that received the last input. A shortcut gives it to the app, but a click goes to the game, so Windows may refuse in this mode.
- Remote control programs often make clicks by software. The mode does not see those.
