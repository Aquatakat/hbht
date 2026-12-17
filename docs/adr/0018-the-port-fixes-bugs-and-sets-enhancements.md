# 0018. The port fixes the original's bugs outright, and puts enhancements behind settings

Status: Accepted · Oct 17, 2026 · Revised Dec 12, 2026

## Context

A fidelity toggle or profile would cover three different things: exact N64 reproduction, which isn't a goal; fixed bugs a player could turn back on, which confuse and give little value; and enhancements a player can turn on or off, which make sense. Rain shows the difference: the original's raindrops splash on invisible walls, which is clearly wrong and is fixed, while the console's few raindrops are a limit, and more rain is a setting (`PrecipitationDensity`) defaulting to the original's.

## Decision

- **Exact N64 reproduction is not a goal.** The port plays and feels like the original. Its rules, formulas, timings and content are ported faithfully ([0003](0003-headless-rules-core.md), [0017](0017-the-core-steps-every-tick.md)), and where it departs, it does so on purpose.
- **A bug is fixed outright, with no toggle.** A bug is the original doing something clearly wrong: a splash floating on an invisible wall, or a camera that depends on how the game was loaded.
  - The user decides each fix.
  - The system's doc says what the original does, with its addresses, and that the port fixes it.
  - A bug that is part of how the game plays may be kept instead, decided the same way, one at a time.
  - A bug in the content, the data the importer writes, is fixed by other rules ([0029](0029-content-fixes-wait-for-a-bugfix-mod.md)).
- **1.1's code fixes are bugs like any other.** As each is identified, the user decides whether the port takes it.
- **An enhancement is a setting.** An enhancement changes something the original does correctly, but within the console's limits or by a matter of taste: few raindrops, a short draw distance, a slow pace.
  - It's a property on `Settings` and a row in the options menu ([0013](0013-settings-in-the-options-menu.md)).
  - Its design goes in its system's doc and the roadmap. It needs no ADR.
  - Its default is the user's choice, usually the original's.
  - An enhancement that came early as the default, such as the floating conversation box, can gain a setting for the original's look later.
- **The rules don't branch on a fidelity mode.** Nothing in the core asks which profile it's in. A setting the core needs is handed to it with each tick ([0023](0023-the-core-is-handed-its-settings-each-tick.md)). A preset that changes several settings at once is a convenience the options menu may add, not a mode.
- **Numeric types still match the original's** ([0003](0003-headless-rules-core.md)), including overflow and truncation. Where that truncation is a bug that matters to play, it's decided as any other bug is.

## Consequences

- There's one version of each rule to test. Differential tests (roadmap 2.9) compare against the original where the port is faithful. Where it fixes a bug, the test asserts the port's behaviour and its doc cites the fix.
- A "faithful mode" in a system doc means a setting for the original's look or feel. It never means a switch that restores a bug.
