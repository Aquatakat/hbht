# 0017. The core steps every tick, and per-frame behaviour is matched to a frame each system names

Status: Accepted · Oct 17, 2026 · Revised Dec 12, 2026

## Context

The original runs once per rendered frame, with an integer `delta` of 1–6 ticks ([0006](0006-tick-model-and-rng.md)). Most of it loops over a frame's ticks or scales by `delta`, so stepping one tick at a time gives the same result. The rest acts once a frame, or loops toward a target that only moves once a frame (`AdjustAim`), and so runs faster at a higher frame rate. The console runs at 15–25 fps, varying by scene, so no one frame rate matches it everywhere.

## Decision

- **The core steps one tick at a time.** The runtime calls each system's step once per 60 Hz tick, and so do the tests. Systems that the original advances by `delta`, such as the clock, the clouds, lights and script waits, may take a tick count, and are given 1.
- **The display is smoothed, not the rules.** The frame rate Godot draws at never changes what the core does.
- **Per-frame behaviour is matched to an idealized frame**, a fixed number of ticks. Where the original acts once a frame, or loops toward a target fixed for the frame, the port does what the original does at that frame rate. The frames are named constants in `HBHT.Core.Cadence`, each with its reason: `FrameTicks` (30 fps) is the default, and scrolling textures, rain and the pause menu have frames of their own, which the user chose after comparing with the emulator.
- **Per-frame code goes through `Cadence`.** It either counts ticks to its frame and acts once, or spreads the frame's work over its ticks with `Cadence.PerTick`, `CompoundPerTick` or `FrameShare`. The system's doc says which frame it uses.
- **A new per-frame system takes `FrameTicks`.** It takes another frame only when the user chooses one after comparing with the emulator. That frame becomes a new constant in `Cadence`, with its reason.
- **The frame is not a setting.** A faster pace than the original's is an enhancement with a setting of its own ([0018](0018-the-port-fixes-bugs-and-sets-enhancements.md)), as `BriskPace` is.

## Consequences

- The core and its tests run the same steps as the runtime, at any frame rate, and the same inputs always give the same result.
- Behaviour that the original ties to its varying frame rate, such as a per-frame chance roll or a catch-up toward a target, happens at a fixed rate that matches the original at the chosen frame. It doesn't match the original at every moment, and isn't meant to.
- The core has no single `Step(ticks)`. Each system has its own step, and the game mode calls them in the original's order.
