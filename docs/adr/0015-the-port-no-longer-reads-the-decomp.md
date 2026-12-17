# 0015. The port doesn't read the decomp

Status: Accepted · Oct 4, 2026 · Revised Dec 17, 2026 · Replaces part of [0003](0003-headless-rules-core.md) (porting close to the decomp's structure) and part of [0009](0009-code-organisation.md) (citing the decomp's names in new code)

## Context

[blackgamma7/Aidyn](https://github.com/blackgamma7/Aidyn) is a hand-cleaned decompilation of the original, with no licence. Its author has said he wouldn't approve of a project written by LLMs, which this one is. The project used it early on as a map of the original's code, and the debt to it is large; the port never copied its code, and every fact the port relies on was settled from 1.0's machine code.

## Decision

- **The project doesn't read the decomp.** No session, subagent or tool reads its code, headers, symbol tables or history: don't clone, fetch or search it, and tell subagents the same.
- **What's already ported stays, and so does every citation of its names** (the `<c>` names in the code, the docs' notes of where it reads differently), as credit.
- **New work names the original's code by its 1.0 address,** with a name from the project's own symbol map or from the ROM's own strings, as the debug build's are (`Entity::GetSpell()`, `./src/gamecombat.cpp`). New code follows the original's structure as the machine code shows it.
- **What the project reads:** the ROMs' machine code and data (1.0 first, the debug build for its strings), the emulator and the user's checkpoints, its own docs and symbol map ([reference rig](../reference-rig.md#finding-the-originals-code)), [TiberGuy/AidynEditor](https://github.com/TiberGuy/AidynEditor) (MIT), and other community work only where its licence allows, after checking how its author feels about this project's use of LLMs, and with credit.
- **The project's README credits the decomp** for its part in the early research, and says its author has no part in this project.

## Consequences

- Research starts from the docs and the symbol map, finds code by its strings, data references and call graph, then the emulator, and adds the names it settles to the symbol map.
