# Atelier Dofus for Windows

A native Windows app (C#, .NET 10, WPF). It watches the auction house while you play and saves the prices it reads. [`docs/windows-parity.md`](../docs/windows-parity.md) lists its features. See [ADR 12](../docs/adr/0012-native-windows-app.md).

Building needs the .NET 10 SDK. Run the commands from the repository root.

## Run

```powershell
dotnet run --project windows/src/AtelierDofus.App -- --data-dir C:\Temp\atelier-test
```

A development build, from `dotnet run` or an exe under `bin`, needs `--data-dir`. Without it, it writes why to the console and exits with code 2, before touching anything in `%LOCALAPPDATA%\AtelierDofus`. Only a build made with `dotnet publish` opens your real data when started without the option.

Closing the window leaves the app in the tray. Quit from the tray icon's menu.

## Test

```powershell
dotnet test windows
```

Debug builds are optimised because the suite then uses less than half the CPU time. To step through the code in a debugger, run `dotnet build windows --no-incremental -p:Optimize=false`. Run the same command without `-p:Optimize=false` to go back.

The calculations are also compared with those of the former site ([ADR 15](../docs/adr/0015-windows-port-parity.md)). The expected results, in `Fixtures/parity`, were produced from the release `site-v1.0` and are frozen. Its `windows/parity/generate.mjs` can write a larger set to another folder, which the tests read when `PARITY_DIR` names it.

The OCR tests use Windows OCR, so they need Windows with French OCR installed.

GitHub Actions runs the whole suite on Windows after each push to `main`, not on pull requests ([windows-tests.yml](../.github/workflows/windows-tests.yml)). A run takes 2 to 3 minutes when it restores French OCR from the cache, and 12 to 22 minutes when it has to install it. It installs French OCR if the cache is missing or does not work, and stops if Windows cannot read a French sample, so the OCR tests never fall back to another language. The test results are attached to each run as `test-results`.

A push that changes only Markdown files does not start a run, because the tests read none of them.

The matching tests use invented names. Two others use every real item: one simulates misreadings in about 50 seconds, one checks that each name typed in full comes first. They are skipped unless you point them at the list the app downloaded, which must not be committed:

```powershell
$env:ATELIER_CATALOGUE = "$env:LOCALAPPDATA\AtelierDofus\catalogue-objets.json"
dotnet test windows -c Release --logger "console;verbosity=detailed" --filter whole_catalogue
```

## Screenshots

`windows/tools/AtelierDofus.Screenshots` runs the app on a hidden desktop, does the steps you list and saves pictures. It never uses your screen, mouse, keyboard or clipboard, and it refuses the real data folder.

```powershell
dotnet build windows/tools/AtelierDofus.Screenshots
windows/tools/AtelierDofus.Screenshots/bin/Debug/net10.0-windows10.0.19041.0/AtelierDofus.Screenshots.exe --data-dir C:\Temp\atelier-test --out C:\Temp\captures "theme dark" "page Suivi des objets" "press Historique" "shot historique" "theme light" "shot historique-clair"
```

Run it without arguments to list the steps. It waits until the page has finished loading and moving before each step, so do not add pauses. A step that fails is named on the console, and the exit code is not 0. Put the pages, sizes and themes you need in one run, because starting the app takes most of a short run.

A picture shows the window without its title bar. Grey text has clearly more contrast than on screen, so do not judge from a picture whether a faint colour is readable. System dialogs, such as the one that confirms a deletion, are not drawn: a step that opens one fails. Windows refuses every global shortcut on the hidden desktop, so the tool answers for Windows: each shortcut looks accepted, but none works. Add `--taken Ctrl+Alt+D` to see the page when another program holds that one.

## Publish

```powershell
dotnet publish windows/src/AtelierDofus.App -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=embedded -o windows/publish
```

This writes `windows/publish/AtelierDofus.exe`, a single file of about 185 MB that needs no .NET install. Do not compress it: that makes a 78 MB file, but the app then uses about 150 MB more memory, because Windows can no longer read the libraries straight from the file. It is not signed, so SmartScreen may warn on another machine.

## Data

Everything is in `%LOCALAPPDATA%\AtelierDofus`:

- `atelier.db`: the database, with daily backups in `sauvegardes`.
- `a-verifier`: images of the popups waiting for review, 50 at most.
- `catalogue-objets.json`: the item names from DofusDB. The app downloads it on first start, which takes a minute or two, and again after a game update. It can be deleted.
- `equipements`: the equipment listed by Items FM, one file per type, downloaded on the first search. It can be deleted.
- `indices-chasse.json`: the DofusDB answers for treasure hunts, asked again after 30 days. It can be deleted.
- `chasses-a-verifier`: images of hunt panels the app did not understand, 5 at most. They show only the panel.
- `objets-personnages`: the inventory and bank cells seen for each character, one file per character. It can be deleted.
- `tour-de-clics.txt`: what the last « Tour de clics » saw and did, to find out why it did not work. It has times and places in the list, with no names, titles or positions of the pointer. It starts again with each « Tour de clics » and stops at 64 KB. It can be deleted.
- `icones`: the icons of the items searched on the Multicompte page. It can be deleted.

French OCR reads item names best. If Windows does not have it, add French in Settings > Time & language > Language & region.

To restore a backup, quit the app from the tray and copy the backup over `atelier.db`.

To bring data from another machine, or from the former site, export it there, then use « Gérer les prix » on the Prix page. An import only adds the prices you do not have yet, dated from the export. The export holds prices, shatters, coefficients and trades. It leaves out the craft list, open smithmagic sessions, the sales history read in the game and everything from Élevage.
