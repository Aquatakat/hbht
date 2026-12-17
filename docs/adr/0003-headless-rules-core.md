# 0003. Game rules live in a headless C# library

Status: Accepted · Sep 27, 2026 · Revised Dec 12, 2026

## Context

Combat formulas, AI, flags and dialogue scripts are the parts that must match the original. They are also the hardest to check by eye. Testing them needs fast, repeatable runs with no rendering. They get compared against the original's code and emulator captures ([0006](0006-tick-model-and-rng.md)).

## Decision

All game rules live in `HBHT.Core`, a plain .NET library with no Godot reference. It covers the event-flag network, the Borg13 script VM, character stats, inventory, shops, combat, AI, time and camping, and the RNG.

- **State is plain data.** The whole game state is a serialisable object graph. A save file is a snapshot of it.
- **Presentation goes through a host interface.** The core never draws, plays sound or reads input. Camera cues, actor cues, sounds, fades and UI prompts go out as calls on a host interface, one per subsystem. Player choices come back in as commands. Godot implements the hosts, and tests implement recording ones. [0019](0019-how-the-core-tells-the-views.md) says which of the core's changes go through a host and which a view reads.
- **No hidden inputs.** The core never reads the wall clock, Godot's RNG or any global state. Time advances only through explicit ticks ([0017](0017-the-core-steps-every-tick.md)), randomness comes only from injected streams ([0006](0006-tick-model-and-rng.md)), and the player's settings are handed in with each tick ([0023](0023-the-core-is-handed-its-settings-each-tick.md)).
- **Match the original's numeric types.** Where the original uses 32-bit floats or narrow integers, the core does too, including overflow and truncation behaviour. A bug of the original's is fixed or kept one at a time, with no toggle ([0018](0018-the-port-fixes-bugs-and-sets-enhancements.md)).
- **The boundary is enforced by the build.** `HBHT.Core` references only `HBHT.Plugins` and the base class library.

## Consequences

- Rules get unit tests from the start, and differential tests later (roadmap 2.9).
- The core follows the original's structure as its machine code shows it, which keeps the two easy to compare. [0015](0015-the-port-no-longer-reads-the-decomp.md) replaces what this record first said, that the port stays close to the decomp's structure.
- The host interfaces have to be designed with care. Borg13 mixes rules effects (set a flag, add an item) with presentation cues (pan the camera, walk an actor) in one script. The VM runs both, and it waits on the host where the original waits on an animation.
- Godot-side code stays thin. If Godot code needs a rules answer, that's a sign the logic belongs in the core.
