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

- Next, previous and « Tour de clics » work everywhere. A shortcut that is already taken is marked « Déjà pris » where the page shows it, and tried again while the page is open.
- Ctrl+Alt+1 to 4 are held only while a listed Dofus window is in front. AltGr is Ctrl+Alt to Windows, so holding them all the time would block `~`, `#` and `{` on French keyboards in every program. They are still blocked in the game's chat.

### Page

- A click on a character brings its window forward. Changing the order is a separate mode, « Réordonner », with buttons that also work from the keyboard.
- Each shortcut is written next to what it does. The option that turns them off is in Réglages. When it is off, the page says so and links there.

### Tour de clics

- A low-level mouse hook exists only while the mode is on. It passes every event on and ignores clicks made by software.
- The next window comes 150 ms after the button is released, so that the game sees the release first. A pointer that moved more than 8 pixels was a drag and does not count.
- Each window gets one click. After the last one, the account of the first click comes back and the mode stops.
- If Windows refuses to change the front window, the app asks a second time while it shares its input with the front window (`AttachThreadInput`). This sends nothing to the game. It is not tried when either window has stopped responding, and it runs on its own thread with a time limit so that the game cannot freeze the app. The same second try serves the shortcuts and the page.
- If Windows still refuses, the mode stops and says so.
- The mode writes `tour-de-clics.txt` in the data folder: what it saw and did, with places in the list instead of names.

## Consequences

- Windows normally gives the right to change the front window to the program that received the last input. A shortcut gives it to the app, but a click goes to the game. Windows can then refuse with no time limit: on the user's PC the foreground lock time-out is 2147483647 ms, although the registry says 0. The app does not change this setting, because it applies to every program.
- Microsoft does not list shared input among the conditions that allow the change, so a Windows update may stop it. `SwitchToThisWindow` was rejected because Microsoft says it is not for general use.
- The hidden desktop of the screenshot tool never has a front window, so neither the refusal nor the second try can be reproduced there. Only a trial in the game proves them.
- Remote control programs often make clicks by software. The mode does not see those.
