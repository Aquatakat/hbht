# 0019. How the core tells the views what changed

Status: Accepted · Oct 17, 2026 · Revised Dec 17, 2026

## Context

[0003](0003-headless-rules-core.md) says the core sends presentation out through a host interface and tests implement a recording host. [0012](0012-editor-holds-the-importer.md) keeps the runtime's loops thin: it draws what the core steps and carries out what it asks. Views can learn of the core's changes in five ways: host calls (some carrying typed cue records, as `IScriptHost.Cue`), C# events (`ChunkStreamer.Loaded`, `Settings.Changed`), polling state each frame, getters that clear when read (`FollowCamera.TakeCut`), and booleans polled to learn that something happened. Only host calls give tests a record of what happened in order, and the last two are one-off events in disguise, which miss whatever happens between two reads.

## Decision

- **One-off presentation goes through a host.** Something that happens once and that the runtime must show or carry out is a call on the subsystem's host interface: a camera cut, an animation, a sound, opening a shop or loot window, a battle starting.
  - Where a subsystem sends many kinds of these, they're typed cue records through one method, as `IScriptHost.Cue` does.
  - Tests and the editor implement the host and record the calls.
- **Events are for lifecycle only.** C# events say that something was made or freed, or that a whole configuration changed, so views build or free their parts: chunks loading and unloading, and settings changing.
- **Continuous state is polled.** What a view draws each frame (positions, alphas, the page a menu shows, the popup up) is core state the view reads each frame. It needs no notification.
- **An ending is returned.** A mode or menu that finishes says how from its step, as `TrekStep` does and as the original's exit codes do. Whoever runs the mode acts on it.
- **New code doesn't use getters that clear when read, or booleans polled for an event.** The existing ones become host calls or returned endings when their code is next changed.

## Consequences

- Combat's presentation is cue records through a combat host (`ICombatHost.Cue`), and `Battle.Tick` returns its ending ([combat](../systems/combat.md#what-a-battle-tells-its-host)), so its tests assert the sequence of cues a turn produces.
- A view never has to diff the core's state to find out that something happened, and the core never needs to know which views exist.
- Some code doesn't follow this yet: `Weather.SkyChange` and `FollowCamera.TakeCut`. It changes when it's next touched, not in a sweep.
