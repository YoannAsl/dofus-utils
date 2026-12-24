# 14. Craft list, smithmagic sessions and stables in the shared database

Status: accepted. Extends [ADR 13](0013-shared-data.md). The tables and their format still apply; the site's side, `/api/data` and the merge are replaced by [ADR 18](0018-windows-app-only.md).

## Context

ADR 13 moved prices and the log to `atelier.db`, and left the craft list, open smithmagic sessions and Élevage in the browser. The Windows app now has these tools too. Two separate copies would mean retyping a stable or a list, and a session opened on one side would be missing on the other.

## Decision

- Schema step 3 adds `craft_list`, `smithmagic_sessions` and `stables`. The three were added together, so the site has a single second merge to do.
- The theme stays apart on each side: it is a setting of the window, not data. Search filters and the item chosen before recording are not saved anywhere, as on the site.
- Changes go through `/api/data` like the others, one per craft line, session or stable field. Typing in a stable therefore does not send its plan or its obtained births, and cannot overwrite them.
- A craft line carries its position as a number between its neighbours', so splitting a line writes one row.
- `obtained`, `plan` and `done` are JSON columns: they are always read and written whole, and the plan's format belongs to the planner. A plan from before each pairing recorded its target is dropped on reading, as ADR 6 says.
- The snapshot has a `work` section only when the database has these tables. Without it, the site keeps them in `localStorage` and the rest stays shared.

### First connection

- It is a second merge, marked `web-merge-work:<browser>`, because most browsers have already done the first one. It follows the same rules: a backup first, one transaction, once per browser, and a question before a second browser's entries are added.
- Craft lines and sessions are matched by id and added when missing.
- Two stables of one family cannot be added up: names are not unique, and one of them is probably out of date. The shared one is kept if it has names or a plan. The site then offers to use the browser's instead, until the player answers. Obtained births are facts, so both lists are joined.
- The old `localStorage` keys are left as they were.

## Consequences

- A site server started before this change does not know version 3 and reports it until it is restarted. Its changes wait in the browser meanwhile.
- Two recorders running at once, one per side, would each count the same runes. Nothing prevents it.
