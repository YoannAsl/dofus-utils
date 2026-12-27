# 19. Switch between several accounts

Status: accepted. Extends [ADR 12](0012-native-windows-app.md).

## Context

The user plays several accounts in windows on one PC and switched between them with an AutoHotkey script. To click the same thing in every account, they changed window by hand after each click.

## Decision

- The app only changes which window is in front or on top. It never sends or repeats a key, click or message, not even to be allowed to change the front window.
- The character is the title up to the first " - ". The real format has not been checked. A title that starts with the word « Dofus » has no character: its window is listed last and is not remembered.
- The order is a setting, by character name. Closed characters keep their place and new ones go last.
- Small windows, tool windows and windows owned by another are ignored. A minimized window is judged by its restored size.

### Shortcuts

- Next, previous and « Tour de clics » work everywhere. A shortcut that is already taken is marked « Déjà pris » where the page shows it, and tried again while the page is open.
- Next and previous start from the account on screen. After « Tour de clics » it may not be the active one. If the account to show is already active but covered, it is only raised, as in the mode.
- Ctrl+Alt+1 to 4 are held only while a listed Dofus window is in front. AltGr is Ctrl+Alt to Windows, so holding them all the time would block `~`, `#` and `{` on French keyboards in every program. They are still blocked in the game's chat.

### Page

- A click on a character brings its window forward. Changing the order is a separate mode, « Réordonner », with buttons that also work from the keyboard.
- Each shortcut is written next to what it does. The option that turns them off is in Réglages. When it is off, the page says so and links there.

### Tour de clics

- A low-level mouse hook exists only while the mode is on. It passes every event on and ignores clicks made by software.
- The next window comes 150 ms after the button is released, so that the game sees the release first. A pointer that moved more than 8 pixels was a drag and does not count.
- Each window gets one click. After the last one, the account of the first click comes back and the mode stops.
- If Windows refuses to make the next window active, the app only raises it above the others: it makes the window topmost, then not topmost, without activating it (`SetWindowPos`). The next click activates it. This needs no right and sends no input to the game. A window that was already topmost stays so, and a minimized one is restored without activating it.
- The step succeeds when no other game window covers the clicked point in the next window. The first account comes back the same way at the end.
- A click counts once its window is in front. The app waits up to about 300 ms for that. If the front window has not changed by then, the click does not count and the round stays where it was.
- If the window cannot be raised either, the mode stops and says so.
- The mode writes `tour-de-clics.txt` in the data folder: what it saw and did, with places in the list instead of names.

## Consequences

- Windows normally gives the right to change the front window to the program that received the last input. A shortcut gives it to the app, but a click goes to the game. Windows can then refuse with no time limit: on the user's PC the foreground lock time-out is 2147483647 ms, although the registry says 0. The app does not change this setting, because it applies to every program.
- After a raise, the keyboard still goes to the window clicked before, until the next click.
- During that time the window in front is not the one on screen. `DofusWindow.InForeground` then answers that no game can be read, so that the items of one character are never saved under the name of another. Prices, hunts and the other readings pause too.
- Sharing input with the front window (`AttachThreadInput`) was tried in the game: Windows still refused. `HWND_TOP` alone does nothing to a window of another program without the same right.
- The hidden desktop of the screenshot tool never has a front window, so the refusal is certain there. The order of the windows can be tested on it.
- Remote control programs often make clicks by software. The mode does not see those.
