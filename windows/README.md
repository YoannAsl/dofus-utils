# Atelier Dofus for Windows

The native Windows app (C#, .NET 10, WPF). It watches the auction house while you play and saves the prices it reads. The site's tools are being added to it; [`docs/windows-parity.md`](../docs/windows-parity.md) lists what is there. See [ADR 12](../docs/adr/0012-native-windows-app.md).

Building needs the .NET 10 SDK. Run the commands from the repository root.

## Run

```powershell
dotnet run --project windows/src/AtelierDofus.App
```

To keep your real data out of a test run, use another folder:

```powershell
dotnet run --project windows/src/AtelierDofus.App -- --data-dir C:\Temp\atelier-test
```

Closing the window leaves the app in the tray. Quit from the tray icon's menu.

## Test

```powershell
dotnet test windows
```

The calculations are also compared with the site's ([ADR 15](../docs/adr/0015-windows-port-parity.md)). After changing one on the site, generate the expected results again:

```powershell
node windows/parity/generate.mjs
```

The OCR tests use Windows OCR, so they need Windows with French OCR installed.

GitHub Actions runs the whole suite on Windows for every pull request and every push to `main` ([windows-tests.yml](../.github/workflows/windows-tests.yml)). It installs French OCR first and stops if Windows does not list it, so the OCR tests never fall back to another language. The test results are attached to each run as `test-results`.

The matching tests use invented names. Another one simulates misreadings of every real item in about 50 seconds. It is skipped unless you point it at the list the app downloaded, which must not be committed:

```powershell
$env:ATELIER_CATALOGUE = "$env:LOCALAPPDATA\AtelierDofus\catalogue-objets.json"
dotnet test windows -c Release --logger "console;verbosity=detailed" --filter whole_catalogue
```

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

French OCR reads item names best. If Windows does not have it, add French in Settings > Time & language > Language & region.

To restore a backup, quit the app from the tray and copy the backup over `atelier.db`.

The web app reads and writes the same database through its local server ([ADR 13](../docs/adr/0013-shared-data.md)), so prices, shatters, coefficients, trades, the craft list, open smithmagic sessions and stables are the same on both sides. A new schema version must also be added to `SUPPORTED_SCHEMA_VERSIONS` in `server/src/dofus_ocr/shared_data.py`.

To bring data from another machine's web app, export it there, then use « Gérer les prix » on the Prix page. The export holds prices, shatters, coefficients and trades. It leaves out the craft list, open smithmagic sessions and everything from Élevage.
