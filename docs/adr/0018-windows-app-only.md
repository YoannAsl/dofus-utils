# 18. Keep only the Windows app

Status: accepted. Replaces the coexistence described in [ADR 12](0012-native-windows-app.md), and the site's side of [ADR 13](0013-shared-data.md) and [ADR 14](0014-shared-work-in-progress.md).

## Context

The Windows app has every tool of the site ([windows-parity.md](../windows-parity.md)), and works without the site or its Python server. The user no longer uses them. Keeping them meant changing every shared rule twice.

## Decision

- The web app (`front/`), the local server (`server/`), `start.ps1` and the tools that only served them are removed. Their last version is the release `site-v1.0`.
- The app's behaviour, database schema and import and export stay as they are. The checks for changes made by the site have been removed since: only one app at a time uses a data folder.
- The expected results in `Fixtures/parity` are frozen: they come from the site as released in `site-v1.0`. So does `Fixtures/site-lists.json`, the ids and names of runes and fuels, which catches a wrong edit of the embedded lists. The generators need the site's code, so they are only in that release.
- From now on, a calculation may move away from the site's on purpose. The change then updates the expected results it affects, and says why.
- Older ADRs stay as history. Their status says what no longer applies. Paths under `front/` and `server/`, and names of TypeScript or Python files, refer to `site-v1.0`.

### Unit price of a capture

This rule of the app was only written in the server's README.

- The reference is the cheapest unit price among the lots of more than one unit, or among all lots when there is no other.
- Lots more than 3 % above the reference are ignored. The rest are averaged with weights 0.1 for ×1, 1 for ×10, and 2 for ×100 and ×1000, so a lone unit barely counts.
- Without a readable lot, the « Prix moyen » of the popup is used, except for runes. Fuels use only the ×1 lot (ADR 5).

## Consequences

- The site of `site-v1.0` accepts schema versions 1 to 3. It will refuse the database after the next schema change.
- JSON exports made by the site can still be imported.
- Data entered in a browser that was never linked to the app stays there. It has to be exported from that browser with the site of `site-v1.0`, then imported in the app.
