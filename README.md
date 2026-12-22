# Dofus utils

Tools for Dofus: market prices and crafting costs, shattering, and breeding (Élevage).

- [`front/`](front/README.md): the web app (Vite, React, TypeScript).
- [`server/`](server/README.md): the local Python server. It serves the built front, reads screenshots with Windows OCR, receives ShareX captures, and watches the game while breeding.
- [`windows/`](windows/README.md): the native Windows app. It watches the auction house and shares its prices with the web app; the other sections are still only in the web app.

## Run

```powershell
.\start.ps1
```

It rebuilds `front/dist` when the front sources changed, then starts the server on `http://127.0.0.1:8765/`. Extra arguments go to the server, for example `.\start.ps1 --port 9000`.

Once the Windows app has run, both apps use the same prices, shatters and trades ([ADR 13](docs/adr/0013-shared-data.md)). To try the server without your real data, add `--data-dir` with another folder.

Design decisions are recorded in [`docs/adr/`](docs/adr). Code comments are banned; `node scripts/comments.mjs check` enforces it.
