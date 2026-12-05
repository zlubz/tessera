# ADR-0003: Launch-origin inference for new-window placement

- Status: Proposed
- Date: 2026-12-04

## Context
Owner problem #1: apps launched from the secondary monitor open on the primary. Cursor-only placement (DisplayFusion's "current monitor") fails for keyboard launches and when the cursor has moved since launch. Windows' own monitor hint (`SEE_MASK_HMONITOR`) is ignored by apps that restore saved positions, by single-instance apps and by packaged apps.

## Decision
Infer the launch origin from a history of user-interaction surfaces (foreground changes: taskbar, Start, desktop, Explorer windows, Run, Search). Match it against the new process's creation time, or the window's first-show time for single-instance and packaged apps. Use the parent process's window as an extra signal, and fall back to the cursor monitor. Place each eligible new top-level window once, with one bounded re-assert. Details: [03-technical-feasibility.md §2](../03-technical-feasibility.md).

Modes (settings):
1. **Launch origin**, with cursor fallback (default)
2. **Cursor monitor** (DisplayFusion-equivalent behaviour)
3. **Start Menu launches only** (DisplayFusion option)
4. Off

## Consequences
+ Correct for taskbar clicks, keyboard launches and slow-starting apps.
+ Purely out-of-process events; no hooks, no admin.
− Heuristic: the residual error cases are listed in known issues, and per-app rules exist to override them.
