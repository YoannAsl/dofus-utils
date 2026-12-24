# Dofus utils

Atelier Dofus is a Windows app for Dofus: market prices and crafting costs, shattering, smithmagic, breeding (Élevage) and treasure hunts. It reads the game's screen with Windows OCR and never sends it input.

[`windows/README.md`](windows/README.md) explains how to run, test and publish it.

The project used to include a web app and a local Python server. Their last version is the release [`site-v1.0`](https://github.com/YoannAsl/dofus-utils/releases/tag/site-v1.0) ([ADR 18](docs/adr/0018-windows-app-only.md)).

Design decisions are recorded in [`docs/adr/`](docs/adr). Code comments are banned; `node scripts/comments.mjs check` enforces it.
