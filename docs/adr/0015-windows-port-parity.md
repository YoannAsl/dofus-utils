# 15. Port the site's tools to the Windows app and compare the results

Status: accepted. Extends [ADR 12](0012-native-windows-app.md) and [ADR 13](0013-shared-data.md). Since [ADR 18](0018-windows-app-only.md), the site and the generators are only in the release `site-v1.0`, and the expected results are frozen.

## Context

The Windows app gets every tool of the site, and works without the Python server. The same calculation then exists in TypeScript and in C#. Both write to the same log, so a difference in rounding or in a rule would show as two different balances for the same item.

## Decision

- Calculations are ported to `AtelierDofus.Core`, away from the screens. Rounding follows JavaScript (`Math.round`, not banker's rounding).
- `node windows/parity/generate.mjs` runs the site's own modules on random inputs and writes inputs and results to `Fixtures/parity`. The C# tests replay the inputs and compare the results. A larger run goes to another folder, read through `PARITY_DIR`.
- Reference tables (effects, forge labels, mount colours) are generated from the site's code by `node windows/parity/reference-data.mjs`, not typed again.
- What the server did is ported too. The forge reader keeps the rules of [ADR 9](0009-smithmagic-forge-reader.md) and the recorder those of [ADR 10](0010-smithmagic-cost-log.md). It reads every 350 ms while a forge is visible, and every second while looking for one. The birth watcher and its keyboard hook keep the rules of [ADR 5](0005-local-ocr-server-and-birth-watcher.md), and the name queue those of [ADR 7](0007-breeding-name-queue.md).
- [`docs/windows-parity.md`](../windows-parity.md) lists each feature of the site and its state in the app.

## Consequences

- A change to a calculation on the site needs the same change in C#, then a new generation. The old fixtures keep passing until then.
- The breeding planner ([ADR 3](0003-breeding-planner.md)) solves a linear program, where several plans can be worth the same. The app follows the site's order of colours and operations, so that both pick the same one.
- Generating needs Node and the front's dependencies. Running the tests does not.
