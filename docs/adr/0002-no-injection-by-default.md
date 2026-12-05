# ADR-0002: No code injection by default; opt-in native hooks only

- Status: Proposed
- Date: 2026-12-04

## Context
A few DisplayFusion features (live snapping, prevent deactivation, true maximize into splits, title-bar buttons on custom frames) are only fully achievable by running code inside other processes. Injection risks anti-cheat flags, crashes in host apps, and Explorer instability.

## Decision
- The default configuration injects into **no** process. Each such feature ships a non-injection default (on-release snapping, resize-after-maximize, overlay buttons), and its lower fidelity is documented.
- Full-fidelity variants use `Tessera.Hooks` (C++, no CRT dependencies beyond static, x64/x86/ARM64). They are enabled per feature with a warning, never load into exclusive-fullscreen processes or a block list of anti-cheat-protected games, and are excluded per app.
- **Explorer is never injected.**

## Consequences
+ Safe for games and the shell out of the box.
− Some features are slightly lower fidelity by default; this is tracked as known limitations, not hidden.
