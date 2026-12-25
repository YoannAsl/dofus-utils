# 12. Native Windows app

Status: accepted. [ADR 18](0018-windows-app-only.md) ends the coexistence with the web app and the server: only the app remains, and its lists are compared with a frozen copy of the site's.

## Context

The tools run as a web app beside a local Python server. A browser cannot see the game: captures go through ShareX, polling and the clipboard, and data lives in one browser's `localStorage`. A desktop program can watch the screen, show an overlay and stay in the tray.

## Decision

### Platform and coexistence

- The app is C#, .NET 10 and WPF with its Fluent theme. Windows OCR is a Windows API that C# calls directly, and WPF gives control over window styles, which the overlay needs. There is no web view, and neither Python nor Node is needed at run time.
- It lives in `windows/`: `AtelierDofus.Core` holds the rules, storage and watcher with no UI, `AtelierDofus.App` is the WPF shell, and `tests/` covers both.
- The web app and the server stay as they are and keep working. Sections move over one at a time, and the app shows only sections that work.
- The two apps share prices, shatters, coefficients and trades through the app's database ([ADR 13](0013-shared-data.md)). The web app's JSON export still works in both directions.
- The rune and fuel lists are generated from `front/src/data`, and the auction parser is a port of `parser.py`. Tests compare the lists with the front's and run the parser on the server's cases.

### Limits with the game

- The app reads screen pixels only. It never reads the game's memory or network traffic, and never sends it input.

### Storage

- Data is a SQLite file, `%LOCALAPPDATA%\AtelierDofus\atelier.db`, with its schema version in `user_version`. A database from a newer version or a damaged one is refused, not replaced.
- A backup is made once a day at start, and before each migration, import or clearing of prices. The last 30 are kept.
- An import is validated in full, then written in one transaction. A malformed entry rejects the whole file, unlike the web app, which drops it (ADR 6): importing replaces data, so a partial read would lose some silently. Prices are the exception: an import only adds the missing ones, dated from the export, because the file may be older than the saved prices.
- `--data-dir` points the app at another folder. The single instance is per folder, so a test run never touches real data.
- Only a build made with `dotnet publish` may open the default folder. Publishing marks the assembly and builds into its own `bin\published` and `obj\published` folders, so a plain build never reuses a marked one. Any other build exits with code 2 without `--data-dir`, so an agent testing the app cannot open the real data by forgetting the option.

### Watching the auction house

- Watching is on by default and can be switched off in the window, the settings and the tray. A hotkey (Ctrl+F9) reads the same popup by hand. F8, Shift+F8 and Ctrl+V are already used while breeding (ADR 5).
- The app looks only while Dofus is the foreground window, every 400 ms. Dofus is found by process name (ADR 5).
- Frames are compared in 64 px tiles. OCR runs only on an area that changed and then settled, so moving characters and effects rarely cause a read.
- The popup is found by its « ACHETER » buttons at 1×, then only its area is read at 2×. Reading a whole 2560×1440 screen at 2× costs about eight times the CPU of reading the popup.
- « Achète » in the chat looks like a buy button. Every place that could be a popup is therefore read, clear readings first. Trying only the longest column of buttons lost 4 of 31 real popups when the whole screen was read at once.
- When a large area hints at a popup but none is found, it is read again in overlapping parts.
- A change too small or too restless to settle is still read after 10 seconds, so a popup is not lost because something keeps moving. This also runs while a popup is open, to notice a second one beside it.
- A price is saved after two matching looks, and only when the item and price are unambiguous. A popup left open counts once; a new price or another item counts again. An unclear popup saves nothing and waits in the app for review.
- The overlay never takes focus, stays clear of the popup, and is left out of the change check so it does not trigger a read. Undo restores the previous price.

### Memory

- The app stays open all day, so memory must stay flat. A picture of a 2560×1440 window is 14.7 MB. The reader keeps one set of picture buffers and reuses them: with new ones for each read, .NET let up to several GB pile up before collecting them.
- The buffers are released when Dofus has not been in front for 10 seconds, or when watching stops.
- Item icons are decoded once, small, and shared by all rows. A URL bound directly to an `Image` is decoded again at each price change, and that native memory was not given back.
- In an accelerated run of the window and the watcher (5,500 looks, about 37 minutes of play), private memory stayed near 290 MB. The window alone uses about 160 MB. Garbage collector settings changed little, so none is set.

### Reading and recognising item names

- OCR uses the French engine when Windows has it, whatever the profile's language. The English engine does not know « ï », « ç » or « œ »: on 848 real names with such letters it got 177 wrong, the French one 14, with the same results on prices. This is why « Sphénoïde du Kimbo » came out as « SphénoTde ».
- Names are compared with a local list of every item, `catalogue-objets.json`, because a DofusDB search needs the letters the OCR just misread. The list is downloaded page by page (50 items at most per page, about 440 requests with a pause between them) and again only when DofusDB's game version or item count changes, checked every 6 hours. Until the first download ends, the older DofusDB search is used.
- Names are reduced to letters and digits, then compared by edit distance. Usual misreadings (`i l t f j`, `c e o`, `c g s`, `rn m`, `oe c`) cost half an error, and « œ » counts as one letter: this raised recognition from 74 % to 80 % with two of them in a name.
- An exact name wins. Otherwise a name is accepted only within a tolerance that grows with its length (none under 5 characters, half an error under 8, one under 14, two beyond) and one full error ahead of the next name. Digits must match exactly.
- Cut names (« … ») match as a prefix with the same rules. A long name with no match is tried as a cut name whose « … » was lost.
- The level shown in the popup is a second check: a misread name with another level goes to review, and it settles between items that share a cut name.
- Several tradable items with one name, and items that cannot be traded, always go to review.
- The thresholds come from simulated misreadings of all 17,502 tradable names, without the level:

| Reading | Recognised | To review | Wrong item |
| --- | --- | --- | --- |
| Exact, or accents lost | 97.2 % | 2.8 % | 0 |
| One accented letter misread | 92.7 % | 7.3 % | 0 |
| One usual misreading | 91.1 % | 8.9 % | 0 |
| One random character | 90.8 % | 9.2 % | 0.006 % |
| Two usual misreadings | 80.4 % | 19.6 % | 0 |
| Two random characters | 71.8 % | 28.2 % | 0.06 % |
| Cut name | 57.5 % | 42.5 % | 0 |
| Cut name and one random character | 56.5 % | 43.5 % | 0 |
| Cut name whose « … » is lost | 45.0 % | 53.7 % | 1.3 % |

  The last row's errors are names cut exactly where a shorter real name ends. The committed tests run the same simulation on invented near-twin names. The run on real names stays local: DofusDB's list is not published in this repository.

### Trusting prices

- Windows OCR sometimes skips a group of digits: « 3 442 288 » comes out as « 3 » and « 288 » with a hole between them, and joining the words gave 3 288. A price is now incomplete when two groups are too far apart, when a group after the first does not have three digits, when a letter is mixed in, or when it does not end on the same column as the other prices, which the game aligns on the right.
- Words are read by column, not by OCR line, because a long price can share its line with « ACHETER » and was then ignored. A buy button or a quantity without a price makes the popup unclear.
- An incomplete popup is read again at 3×. If that reading is not clear either, it goes to review. On 848 painted popups with random prices, aligned as in the game, wrong prices saved went from 7 to 1.
- The cheapest lot is then checked. A popup goes to review when its unit price is at least 5 times below the next lot's, or 3 times below the average price the popup shows. The second test covers popups with one lot, so the last saved price is not used to raise a doubt: the average is in the same image and does not age.
- The thresholds come from 69 different real popups. The widest normal gaps were 3.9 times between lots and 2.1 times from the average, so none is sent to review for nothing. Removing one digit, or one group of three, from their prices is caught 94 % and 97 % of the time when it would lower the saved price by a third or more. A smaller error, such as 1 900 read as 900, can still pass.
- Only low prices are questioned: lost digits lower a price, while very high lots are common in the game and barely count in the saved price.
- The review panel says why the price is doubted, and confirming it takes one click. A price close to the saved one is not questioned, so a confirmed popup is not asked about again, even after a restart. A corrected or ignored popup stays quiet until the app quits.
- These rules are only in the Windows app; `parser.py` is unchanged.

### Readings to review

- A failed reading is kept with its cropped popup image, OCR text, lots, reason and date, so it survives a restart. Only the popup is kept, so chat and other players' names are not stored. Images are files in `a-verifier`, outside the database, so daily backups stay small.
- Repeats of one name are merged. The last 50 are kept, within 20 MB of images.
- The panel lists the closest names, and the user picks one. The price is saved with the date it was seen and never replaces a newer one. Nothing is learned from the choice.

## Consequences

- A rule that exists on both sides must be changed twice until the web app is retired.
- Recognising items works offline once the item list is downloaded. Recipes, types and icons still need DofusDB.
- The game must run windowed or borderless: exclusive fullscreen can give black frames.
