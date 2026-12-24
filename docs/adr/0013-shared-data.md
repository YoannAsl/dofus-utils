# 13. Data shared by the site and the Windows app

Status: accepted. Replaces the part of [ADR 12](0012-native-windows-app.md) that kept the two apps' data apart. The site's side is replaced by [ADR 18](0018-windows-app-only.md), which removes the site. The app keeps its own: it alone creates and migrates the database, an older price never replaces a newer one, changes made by another program are picked up, and the journal mode stays the default.

## Context

The site kept prices, the shatter log, shatter coefficients and trades in `localStorage`; the Windows app keeps them in `atelier.db`. A price captured by one was unknown to the other until an export and import. Both sides already hold real data.

## Decision

### Who does what

- `atelier.db` holds prices, shatters, coefficients and trades for both. The craft list, smithmagic sessions and Élevage joined them later ([ADR 14](0014-shared-work-in-progress.md)). The theme stays in `localStorage`.
- The Windows app alone creates and migrates the database. The server (`shared_data.py`) opens it read-write, never creates it, and checks `user_version` against `SUPPORTED_SCHEMA_VERSIONS` on every request and again inside each write. Its tests build the database from `Schema.cs`, so adding a schema step fails them until the server supports it.
- If the file is missing or its version is not supported, a site that was never linked keeps working on `localStorage`, and the footer says why.
- `/api/data` uses the Host and `Sec-Fetch-Site` checks of the other private endpoints (ADR 5), and requires a JSON content type on reads too.

### Writing

- The site sends one change per entry, never a collection, so a page open since the morning only writes what the user changes in it. Filling in missing rune prices is its own change: it only fills gaps and cannot bring back a deleted shatter.
- Each price change carries the time it was made. A write or deletion older than the saved price is ignored. A craft cost the site works out is never saved as a price.
- Shatters, trades and coefficients have no modification date: for the same entry, the last write received wins.
- Changes wait in `dofus-shared-outbox-v1` until the server confirms them, so a stopped server or a reload loses nothing. The last state read is kept in `dofus-shared-snapshot-v1`: a linked site never falls back to its old copy, which would show outdated prices.
- The site asks for a backup before an import, and the server makes one before clearing prices or merging. They share the Windows app's folder and its limit of 30.

### Seeing the other side's changes

- The Windows app checks `PRAGMA data_version` every 2 s, and again inside each price write.
- The site asks every 2 s whether the revision changed, and stops while the page is hidden. The revision is SQLite's change counter, read from the file header, plus the file's modification time.
- Text being typed in a price field is kept on both sides, and wins if it is then saved.

### Journal mode

The database keeps SQLite's default rollback journal. Transactions last a few milliseconds and both sides wait up to 5 s, so WAL would bring nothing. It would also break two things: restoring a backup by copying it over `atelier.db`, because a leftover `-wal` file would be applied to it, and the change counter, which WAL does not update on each commit.

### First connection

- Each browser gets an id. Its data is sent once: missing entries are added, log entries are matched by id, and where both sides have a price or a coefficient the database's is kept.
- The site's old prices have no date. They are saved as 1970-01-01, so any dated price replaces them.
- The backup comes first. The additions and the `web-merge:<browser>` row in `settings` are written in one transaction, so an interrupted merge leaves nothing, and a repeated one does nothing: entries deleted since do not come back.
- The browser's old `localStorage` keys are left as they were, and no longer updated.
- Another browser, or the same one on another port, has its own `localStorage`. Once one browser has been merged, the next one with entries the database lacks shows the shared data and asks before adding its own. A test browser or an old profile must not add its data silently, and entries deleted from the shared data could come back. « Ignorer » leaves that copy in place and stops asking.

## Consequences

- The site needs the local server for shared data. The Windows app does not need to be running.
- A tab opened before the update keeps running the old code and writing to `localStorage`. What is entered there after the merge stays in that browser, so old tabs must be reloaded.
- Restoring a backup made before the merge does not merge again: the browser is already linked. Its old copy is still in `localStorage`.
- `npm run dev` goes through the server on port 8765, so it uses the real data. Start a server with `--data-dir` and set `OCR_SERVER` to work on something else.
