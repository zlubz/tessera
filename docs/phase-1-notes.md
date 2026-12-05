# Phase 1 — implementation notes (architectural decisions)

Status: **Implemented, awaiting owner testing.** Nothing here is Verified.

## What was built

| Component | Project | Notes |
|---|---|---|
| Pure logic | `src/Tessera.Engine` | Geometry, placement maths, workspace coordinates, launch-origin inference, interaction history, rules, settings store (atomic writes, 10 rolling backups, corruption recovery), recovery journal, logger, diagnostics report model. Unit-tested (79 tests), OS-independent. |
| Windows interop | `src/Tessera.Platform` | Source-generated P/Invoke only (AOT-safe). Monitor/DPI/refresh/orientation via `EnumDisplayMonitors`, `GetDpiForMonitor`, `EnumDisplaySettingsEx`; topology, names, EDID and HDR via the CCD API. Diagnostics collector, autostart (HKCU Run), Core link (window-message commands). |
| Background app | `src/Tessera.Core` | Headless Win32, Native AOT, per-monitor-v2 DPI aware, single instance, tray icon/menu (theme-aware icons), WinEvent hub, fullscreen guard, launch-placement module, crash restart (`RegisterApplicationRestart`), recovery journal session. No console window (WinExe). |
| Settings window | `src/Tessera.Settings` | WPF with the built-in Fluent (Windows 11) theme, light/dark/system, single instance, auto-saves, tells Core to reload. Pages: General, Launch placement, Diagnostics, About. |
| Installer / uninstaller | `src/Tessera.Setup`, `src/Tessera.Uninstall` | Native task dialogs, Native AOT, per-user (no admin). Registers in Settings → Apps, Start-menu shortcut, optional autostart; uninstall stops Tessera, runs `Tessera.Core --recover`, removes every trace, optional purge of settings/logs. Silent switches for automation. |
| Test tool | `tools/TesseraTestApp` | Reproduces app behaviours: CW_USEDEFAULT, restore-saved-position, late restore, slow start, single-instance new windows, DPI awareness modes, owned dialogs. |
| CI | `.github/workflows/build.yml` | Windows runner: unit tests, build, AOT publish, installer packaging, artifact upload, then a silent install → verify → silent uninstall smoke test. |

## Decisions taken in this phase

1. **New vs. existing windows.** All top-level windows present when placement starts are recorded as pre-existing. Afterwards, "new" means *the first time a window becomes visible or uncloaked*. Activating, restoring or switching to an existing window never raises that event, so existing apps are never relocated. Windows that appear while hooks are suspended (fullscreen game) are re-learned as pre-existing when hooks resume.
2. **Launch origin** = newest foreground interaction before the process start (young processes) or the window's first show (single-instance apps, packaged apps); then the parent process's window; then the cursor. A just-launched app's own windows (splash screens) are ignored. An already-running app's own windows count, because explorer.exe hosts both the taskbar and File Explorer windows, and Ctrl+N in a browser should stay put. A click on an ordinary app window more than 5 s old is weaker than the cursor when they disagree; shell surfaces (taskbar, Start, Search, desktop, Explorer) always win. Matches ADR-0003; covered by 41 replayed-trace unit tests.
3. **Placement mechanics.** Normal windows are moved with `SWP_NOSIZE` to a position computed for the expected post-DPI size, using DWM's visible frame (ignoring invisible resize borders). After 80 ms a fit pass uses the real size and clamps into the work area. Maximized and minimized windows are re-homed with `SetWindowPlacement` (workspace coordinates), with a restore/move/maximize fallback.
4. **At most one correction** (at 0.6 s or 1.5 s) for apps that restore their own position late; cancelled the moment the user starts moving the window.
5. **Gaming.** Window-show hooks are removed whenever a fullscreen game, video or presentation is in front (`SHQueryUserNotificationState`, plus borderless-covers-monitor detection on foreground change). The only hook left is the foreground hook, which fires once per focus change. No timers run at idle; nothing is injected into any process.
6. **Settings ↔ Core.** Shared JSON file plus window-message commands (`ReloadSettings`, `Exit`, `OpenSettings`, `CreateDiagnostics`). No sockets, no polling. Settings polls Core's presence every 2 s only while its window is open.
7. **Distribution.** Core, Setup and Uninstall are Native AOT (small, no runtime needed). Settings is a self-contained single file (no .NET install needed by the user), so the installer is larger (~70 MB). This trade-off is noted in KI-22.
8. **Menus follow dark mode** through the undocumented uxtheme ordinals 135/136, guarded so a missing entry point is harmless (added to the undocumented-API register).
9. **Test framework.** The engine tests use a built-in, dependency-free runner, so they also run in offline environments. CI runs them on Windows.

## Launch-origin audit (owner request, Phase 1)

| Risk | Finding | Resolution | Tests |
|---|---|---|---|
| **Race: new window's own activation** | A running app (e.g. a browser) can show its new window on the old monitor and activate it before Tessera handles the show event. That activation was the newest interaction, so the window would have been "launched from" the wrong monitor. | Interactions carry the foreground window handle; the new window's own handle is always excluded. | `NewWindowsOwnActivation_IsNotItsOrigin` |
| **Simultaneous launches** | Two apps launched seconds apart from different monitors, finishing in the opposite order. | Each app is matched against its own process-creation time (not the time its window appears), so each gets the click that preceded it. A 250 ms tolerance covers clock granularity; two clicks 300 ms apart still resolve correctly. | `SimultaneousLaunches_EachGetsItsOwnOrigin`, `BackToBackClicks_WithinTolerance_UsesLatestBeforeStart` |
| **Stale interactions** | An old click on an ordinary app window could outvote the mouse position, and an old shell click could cause windows that open by themselves to be moved. | App-window clicks older than 5 s lose to the cursor when they disagree. Launches with no keyboard/mouse input in the 5 s before them (updaters, reminders, autostart) are not placed at all (`GetLastInputInfo`). Shell clicks (taskbar/Start/Search/desktop/Explorer) stay valid for a slow app's whole start-up. | `StaleAppInteraction_…`, `AutomaticLaunch_…`, `AutomaticWindowFromRunningApp_…`, `SlowAppWithIdleUser_StillPlaced` |
| **Sign-in** | Autostart apps activate each other's windows while signing in; those activations looked like launch origins. | When Tessera itself was started at sign-in, for 60 s only explicit shell launches are placed. | `SignInGrace_OnlyShellLaunchesPlaced` |
| **Reused window handles** | Windows reuses handle values. (a) The "seen" set could hide a new window that reused an old handle. (b) A delayed fit/verify could act on a different window that reused the handle. | (a) The seen set stores the process id with the handle; a different process means a new window. (b) Fit/verify check that the process id and window class still match before touching the window, and a newer candidate is never removed by an older one's timer. Interaction history never merges entries from different windows. | `ReusedHandle_…`, `HistoryCollapse_DoesNotMergeDifferentWindows` |
| **Cursor mode and automatic launches** | Cursor mode would have moved autostart apps to wherever the mouse was. | The automatic-launch rule applies in every mode. | `CursorMode_AlsoSkipsAutomaticLaunches` |

## Crash recovery: exit classification

The recovery journal records why the previous run ended, and the next start reports it in the log:

| Situation | Recorded as | How |
|---|---|---|
| Tray → Exit | Clean (`user-exit`) | Orderly shutdown |
| Installer or uninstaller stops Tessera | Clean (`installer`) | Dedicated exit command |
| Another process sends `Tessera.Core --exit` | Clean (`exit-command`) | Exit command |
| Windows signs out or shuts down | Clean (`sign-out`) | `WM_ENDSESSION` |
| Unhandled error | **Crashed** (exception type) | Crash handler records it, undoes journaled changes, removes hooks and the tray icon; Windows restarts Tessera if it had run for at least 60 s |
| Task Manager "End task", power loss, fatal fault | **Terminated** | No chance to record anything; detected on the next start because the session was never closed |

Leftover journaled changes are undone on the next start in both unclean cases, and also by the uninstaller (`Tessera.Core --recover`). CI verifies clean exit, forced termination and a simulated crash on every build.

## Diagnostics privacy
Reports never contain window titles, document names or command-line arguments. The user-profile path, the user name and the computer name are replaced with `%USERPROFILE%`, `<user>` and `<computer>`. Title fragments typed into exclusion rules are redacted in the bundled settings. Logs name app processes (e.g. `chrome`), which is needed to diagnose placement. CI checks every build's diagnostics bundle for the runner's user and computer names.

## No dependencies for the user
Tessera.Core, the installer and the uninstaller are Native AOT executables (no .NET runtime needed). The Settings window is a self-contained single file that carries its own .NET runtime. Nothing else (no .NET, Visual Studio or redistributables) has to be installed.

## Owner testing: Batch 1 (build e056e70)

| Step | Result | Root cause | Fix |
|---|---|---|---|
| 5. Settings opens from the tray | **Failed**: Settings exited before showing its window | Captured by the new CI launch test and `settings.log`: `XamlParseException: Cannot find non-neutral culture related to 'en-us'`, thrown from `BindingExpressionBase.GetCulture → XmlLanguage.GetSpecificCulture` while the main window's templates bound data. The Settings project had `InvariantGlobalization=true` (a size optimisation applied to all projects), and WPF does not support it. | Disabled for Settings only (`c3c6dba`). Core, Setup and Uninstall are not WPF and keep it. |

Why CI missed it: the earlier smoke tests installed and started Tessera.Core but never launched the Settings window. Added in response:
- **Settings startup log** (`%LOCALAPPDATA%\Tessera\logs\settings.log`): every startup stage, plus any unhandled exception, captured even before App.xaml loads (static constructor hook). A fatal error now shows a message box instead of failing silently.
- **Core logs** when Settings exits with an error shortly after being launched.
- **CI: Settings window test.** Launches Settings directly and through Tessera.Core. Requires a visible, on-screen, responsive main window that stays responsive, and checks single-instance behaviour. On failure it prints settings.log, tessera.log and the Windows Application event log.
- **CI: every page test.** Opens General, Launch placement, Diagnostics and About through UI Automation, checks each page's content is visible and the app stays responsive, screenshots each page (`ci-screenshots` artifact), and fails if settings.log contains a FATAL entry.

## Not in Phase 1 (tracked in the matrix)
Child-dialog-to-parent placement (LAU-08..10, Phase 5); elevated helper (LAU-12, Phase 17); settings export/import UI (GEN-03, Phase 3); per-machine installer and winget (GEN-09, Phase 17); ARM64 build (CI is x64 only for now).
