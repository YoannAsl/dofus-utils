# 12. Native Windows app

Status: accepted

## Context

The tools run as a web app beside a local Python server. A browser cannot see the game: captures go through ShareX, polling and the clipboard, and data lives in one browser's `localStorage`. A desktop program can watch the screen, show an overlay and stay in the tray.

## Decision

### Platform and coexistence

- The app is C#, .NET 10 and WPF with its Fluent theme. Windows OCR is a Windows API that C# calls directly, and WPF gives control over window styles, which the overlay needs. There is no web view, and neither Python nor Node is needed at run time.
- It lives in `windows/`: `AtelierDofus.Core` holds the rules, storage and watcher with no UI, `AtelierDofus.App` is the WPF shell, and `tests/` covers both.
- The web app and the server stay as they are and keep working. Sections move over one at a time, and the app shows only sections that work.
- The two apps do not share live data. The web app's JSON export is the bridge, in both directions.
- The rune and fuel lists are generated from `front/src/data`, and the auction parser is a port of `parser.py`. Tests compare the lists with the front's and run the parser on the server's cases, so a change on one side fails until the other follows.

### Limits with the game

- The app reads screen pixels only. It never reads the game's memory or network traffic, and never sends it input.

### Storage

- Data is a SQLite file, `%LOCALAPPDATA%\AtelierDofus\atelier.db`, with its schema version in `user_version`. A database from a newer version or a damaged one is refused, not replaced.
- A backup is made once a day at start, and before each migration, import or clearing of prices. The last 30 are kept.
- An import is validated in full, then written in one transaction. A malformed entry rejects the whole file, unlike the web app, which drops it (ADR 6): importing replaces data, so a partial read would lose some silently.
- `--data-dir` points the app at another folder. The single instance is per folder, so a test run never touches real data.

### Watching the auction house

- Watching is on by default and can be switched off in the window, the settings and the tray. A hotkey (Ctrl+F9) reads the same popup by hand. F8, Shift+F8 and Ctrl+V are already used while breeding (ADR 5).
- The app looks only while Dofus is the foreground window, every 400 ms. Dofus is found by process name (ADR 5).
- Frames are compared in 64 px tiles. OCR runs only on an area that changed and then settled, so moving characters and effects rarely cause a read.
- The popup is found by its « ACHETER » buttons at 1×, then only its area is read at 2×. Reading a whole 2560×1440 screen at 2× costs about eight times the CPU of reading the popup.
- A price is saved after two matching looks, and only when the item and price are unambiguous. A popup left open counts once; a new price or another item counts again. An unclear popup saves nothing and waits in the app for review, for this session only.
- The overlay never takes focus, stays clear of the popup, and is left out of the change check so it does not trigger a read. Undo restores the previous price.

## Consequences

- A rule that exists on both sides must be changed twice until the web app is retired.
- Items are identified through DofusDB, so a capture of anything but a rune or fuel needs a connection unless the item was already fetched this session.
- The game must run windowed or borderless: exclusive fullscreen can give black frames.
