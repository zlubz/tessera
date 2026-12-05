# Phase 1 — implementation notes (architectural decisions)

Status: **Implemented, awaiting owner testing.** Nothing here is Verified.

## What was built

| Component | Project | Notes |
|---|---|---|
| Pure logic | `src/Tessera.Engine` | Geometry, placement maths, workspace coordinates, launch-origin inference, interaction history, rules, settings store (atomic writes, 10 rolling backups, corruption recovery), recovery journal, logger, diagnostics report model. Unit-tested (65 tests), OS-independent. |
| Windows interop | `src/Tessera.Platform` | Source-generated P/Invoke only (AOT-safe). Monitor/DPI/refresh/orientation via `EnumDisplayMonitors`, `GetDpiForMonitor`, `EnumDisplaySettingsEx`; topology, names, EDID and HDR via the CCD API. Diagnostics collector, autostart (HKCU Run), Core link (window-message commands). |
| Background app | `src/Tessera.Core` | Headless Win32, Native AOT, per-monitor-v2 DPI aware, single instance, tray icon/menu (theme-aware icons), WinEvent hub, fullscreen guard, launch-placement module, crash restart (`RegisterApplicationRestart`), recovery journal session. No console window (WinExe). |
| Settings window | `src/Tessera.Settings` | WPF with the built-in Fluent (Windows 11) theme, light/dark/system, single instance, auto-saves, tells Core to reload. Pages: General, Launch placement, Diagnostics, About. |
| Installer / uninstaller | `src/Tessera.Setup`, `src/Tessera.Uninstall` | Native task dialogs, Native AOT, per-user (no admin). Registers in Settings → Apps, Start-menu shortcut, optional autostart; uninstall stops Tessera, runs `Tessera.Core --recover`, removes every trace, optional purge of settings/logs. Silent switches for automation. |
| Test tool | `tools/TesseraTestApp` | Reproduces app behaviours: CW_USEDEFAULT, restore-saved-position, late restore, slow start, single-instance new windows, DPI awareness modes, owned dialogs. |
| CI | `.github/workflows/build.yml` | Windows runner: unit tests, build, AOT publish, installer packaging, artifact upload, then a silent install → verify → silent uninstall smoke test. |

## Decisions taken in this phase

1. **New vs. existing windows.** All top-level windows present when placement starts are recorded as pre-existing. Afterwards, "new" means *the first time a window becomes visible or uncloaked*. Activating, restoring or switching to an existing window never raises that event, so existing apps are never relocated. Windows that appear while hooks are suspended (fullscreen game) are re-learned as pre-existing when hooks resume.
2. **Launch origin** = newest foreground interaction before the process start (young processes) or the window's first show (single-instance apps, packaged apps); then the parent process's window; then the cursor. A just-launched app's own windows (splash screens) are ignored. An already-running app's own windows count, because explorer.exe hosts both the taskbar and File Explorer windows, and Ctrl+N in a browser should stay put. A click on an ordinary app window more than 5 s old is weaker than the cursor when they disagree; shell surfaces (taskbar, Start, Search, desktop, Explorer) always win. Matches ADR-0003; covered by 31 replayed-trace unit tests.
3. **Placement mechanics.** Normal windows are moved with `SWP_NOSIZE` to a position computed for the expected post-DPI size, using DWM's visible frame (ignoring invisible resize borders). After 80 ms a fit pass uses the real size and clamps into the work area. Maximized and minimized windows are re-homed with `SetWindowPlacement` (workspace coordinates), with a restore/move/maximize fallback.
4. **At most one correction** (at 0.6 s or 1.5 s) for apps that restore their own position late; cancelled the moment the user starts moving the window.
5. **Gaming.** Window-show hooks are removed whenever a fullscreen game, video or presentation is in front (`SHQueryUserNotificationState`, plus borderless-covers-monitor detection on foreground change). The only hook left is the foreground hook, which fires once per focus change. No timers run at idle; nothing is injected into any process.
6. **Settings ↔ Core.** Shared JSON file plus window-message commands (`ReloadSettings`, `Exit`, `OpenSettings`, `CreateDiagnostics`). No sockets, no polling. Settings polls Core's presence every 2 s only while its window is open.
7. **Distribution.** Core, Setup and Uninstall are Native AOT (small, no runtime needed). Settings is a self-contained single file (no .NET install needed by the user), so the installer is larger (~70 MB). This trade-off is noted in KI-22.
8. **Menus follow dark mode** through the undocumented uxtheme ordinals 135/136, guarded so a missing entry point is harmless (added to the undocumented-API register).
9. **Test framework.** The engine tests use a built-in, dependency-free runner, so they also run in offline environments. CI runs them on Windows.

## Not in Phase 1 (tracked in the matrix)
Child-dialog-to-parent placement (LAU-08..10, Phase 5); elevated helper (LAU-12, Phase 17); settings export/import UI (GEN-03, Phase 3); per-machine installer and winget (GEN-09, Phase 17); ARM64 build (CI is x64 only for now).
