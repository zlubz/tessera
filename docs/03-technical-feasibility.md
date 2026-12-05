# 03 — Technical feasibility assessment

## 1. Summary

| Verdict | Share of matrix rows | Notes |
|---|---|---|
| Feasible with documented APIs, no admin | ~80 % | Window management, functions, triggers, wallpaper, profiles, fading, mouse, Alt+Tab, taskbars (mostly), screen savers, remote |
| Feasible, depends on undocumented APIs/formats (**U**) | ~7 % | Audio default device, Aero Peek, jump-list tasks, per-monitor DPI, animated wallpaper layer, classic context menu |
| Feasible, depends on Explorer internals (**X**) | ~6 % | Tray relay, secondary-taskbar tracking, native pins, hiding native taskbars, Start button |
| Needs in-process injection (**I**) for full fidelity | ~3 % | Live snapping, prevent deactivation, true maximize-into-split, title-bar buttons on custom frames. **Each has a non-injection default that is documented as lower fidelity** |
| Needs admin | ~3 % | Logon-screen image/saver, hide lock screen, elevated-app helper, ETW process trigger, firewall rule for remote |
| Not applicable to Windows 11 | 3 rows | Win+X at cursor, Store apps to desktop, (licensing: N/A by design) |

No feature is dropped. Rows with lower fidelity or a parity gap are flagged in the matrix and in [known-issues.md](known-issues.md).

## 2. Owner priority #1: apps from the secondary monitor open on the primary

### Why it happens
When Explorer launches a program (taskbar, Start, file window), it can pass the target monitor (`SEE_MASK_HMONITOR` → `STARTUPINFO`). Windows applies it **only** to windows created with `CW_USEDEFAULT`. Many popular apps ignore it:
- **They restore a saved position** (browsers, chat apps, launchers, Office, most Electron apps), so they reopen wherever they last closed, usually the primary.
- **Single-instance apps** forward the request to an already-running process, which creates the window without the monitor hint.
- **Packaged apps** are created by `ApplicationFrameHost`, a long-lived process.
- **Splash then main window** patterns: the hint applies to the splash only.

### Design (ADR-0003)
1. **Event source**: `SetWinEventHook` out of context for `EVENT_OBJECT_SHOW`, `EVENT_OBJECT_UNCLOAKED`, `EVENT_SYSTEM_FOREGROUND` and `EVENT_OBJECT_DESTROY`. These are push events: no polling, no injection, no admin, and no effect on games.
2. **Interaction history**: a ring buffer of `(timestamp, monitor, surface)` recorded on every foreground change. Taskbars (`Shell_TrayWnd`, `Shell_SecondaryTrayWnd`) map exactly to their monitor. For the desktop (`Progman`/`WorkerW`), which spans monitors, the cursor's monitor at that moment is used. Start/Search map through their window's monitor.
3. **Origin inference** for a newly shown top-level window:
   - If its process started within the last N s (default 30 s), the reference time is the *process creation time* (`GetProcessTimes`); otherwise it is the *window's first-show time* (single-instance/UWP case).
   - Origin = latest interaction **before** the reference time, excluding the new window's own process.
   - Secondary signal: if the parent process (Toolhelp snapshot) owns a visible window and is not Explorer, use that window's monitor (apps launched from terminals, launchers, IDEs).
   - Fallback: cursor monitor.
4. **Eligibility filter**: visible, unowned, has a caption or thick frame, not a tool window, not cloaked, not ours, not shell classes, not fullscreen, not excluded by rules, and **never seen before**.
5. **Placement**: preserve the relative position inside the work area, or centre (an option). Maximized windows use `SetWindowPlacement` so they maximize on the target. Normal windows are moved first; `WM_DPICHANGED` lets per-monitor-aware apps rescale; then the rect is clamped to the target work area. At most **one re-assert** within 750 ms covers apps that reposition themselves after showing.
6. **Timing**: placement is scheduled 30–80 ms after first show. That is long enough for apps that restore their position in `WM_SHOWWINDOW`, and short enough to avoid a visible jump in most cases.

**Residual risks**: apps that restore their position several seconds after show (rare; the per-app "delayed re-assert" rule covers them); elevated apps (UIPI), which need the optional helper; keyboard launches with no foreground change (cursor fallback).

## 3. Owner priority #2: system tray on secondary monitors

### Constraints
- Windows 11 draws notification icons only on the primary taskbar, and Microsoft documents no setting or API to change that.
- **No public API enumerates other apps' notification icons.** The Win10-era technique of reading Explorer's `ToolbarWindow32` with cross-process `TB_GETBUTTON` relies on a window chain that the Win11 XAML tray no longer uses as its source of truth. It is **not** a dependable Win11 path; we will verify it on the test rig and use it only as an optional extra seed.
- Brief constraints: don't modify system files, don't destabilise Explorer, keep the native taskbar look.

### Options evaluated

| Option | How it works | Explorer risk | Fidelity | Verdict |
|---|---|---|---|---|
| A. Inject into Explorer (hook the XAML tray) | DLL in explorer.exe | **High**: crashes take down the shell; breaks with every update | High | Rejected (brief) |
| B. UI Automation scrape of the native tray | Read button names/rects; screen-capture pixels; simulate clicks on the primary | Low | Low: overflow icons hidden, menus open on the primary, the cursor jumps | Rejected as primary path; kept as a diagnostic tool |
| **C. Tray relay window** | A hidden top-most window of class `Shell_TrayWnd` is found first by `Shell_NotifyIcon`. It records every `NIM_*` message and **forwards each message unchanged to Explorer's real tray**. Clicks go straight to the owning app via its callback message. This is the technique the open-source ManagedShell library uses to run alongside Explorer | **Low**: Explorer is never modified; if we die, our window disappears and lookups go to Explorer again | High: real icons, live updates, menus anchored on the secondary monitor | **Chosen** (ADR-0004) |
| D. Replace the taskbars entirely (DF-style) | Our taskbars with our tray (from C) | Low | High, but changes the look | Offered later as optional mode (Phase 10) |

### Known risks with C, and mitigations
- **It relies on undocumented behaviour**: `Shell_NotifyIcon` locates the tray with a top-level window-class lookup, which returns the window highest in z-order. Mitigation: verify on 23H2, 24H2 and 25H2 at startup with a self-test icon; if the self-test fails, disable the relay and fall back to option B diagnostics with a notice.
- **A hung relay would block apps** calling `Shell_NotifyIcon`. Mitigation: the relay runs on a dedicated thread with no I/O or locks; forwarding uses Explorer's own semantics; a watchdog suspends the relay if forwarding latency exceeds 50 ms.
- **Seeding**: icons registered before we started appear only if their app handles `TaskbarCreated`. Most do, since Windows needs it after Explorer restarts; the exceptions go in known issues.
- **Z-order fights** with other shell tools (RetroBar, Cairo, StartAllBack, ExplorerPatcher) are detected, and the relay is disabled with a notice.
- **System icons** (network, volume, battery) are not notification icons in Win11. We can offer buttons that open the native flyouts, but those flyouts may still open on the primary monitor.
- **Elevated owners**: clicks need the optional elevated helper.

### Rendering on the native secondary taskbar
A small borderless tool window (our tray strip) is positioned beside the clock region of each `Shell_SecondaryTrayWnd`. It follows it via `EVENT_OBJECT_LOCATIONCHANGE` on that window (auto-hide, move, DPI change) and hides when the taskbar hides or a fullscreen app is in front. We do **not** reparent into Explorer's window, because cross-process `SetParent` is unsupported. If the layout conflicts (for example, the user's taskbar is crowded), a chevron flyout mode is available.

## 4. Undocumented API register

| Area | API / format | Fallback if it breaks |
|---|---|---|
| Default audio device | `IPolicyConfig` COM | Open Sound settings; feature disabled with notice |
| Aero Peek | `DwmpActivateLivePreview` (dwmapi ordinal) | Our own fade overlay |
| Jump-list tasks | `*.customDestinations-ms`, `*.automaticDestinations-ms` | Recent/frequent only via `IApplicationDocumentLists` |
| Per-monitor DPI in profiles | `DisplayConfigGet/SetDeviceInfo` undocumented types | Profiles exclude DPI, with notice |
| Animated/website wallpaper layer | Progman message `0x052C` → WorkerW | Static wallpaper only |
| Classic context menu | HKCU CLSID override | Toggle hidden |
| Process command line | `NtQueryInformationProcess(ProcessCommandLineInformation)` | Filter by filename only |
| Tray relay | `Shell_TrayWnd` class lookup order | Diagnostics-only mode |
| Dark tray menu (Phase 1) | uxtheme ordinals 135/136 (`SetPreferredAppMode`, `FlushMenuThemes`) | Light menus |
| Native pins | Taskband registry/folder layout | Our own pins only |

Every undocumented call sits behind a capability probe at startup, and failures are logged and surfaced in Settings → Diagnostics. **No undocumented call can crash the core process.** Each is wrapped and runs with a timeout where it is cross-process.

## 5. In-process injection policy (ADR-0002)

Injection (a `SetWindowsHookEx` with a native hook DLL, in x64, x86 and ARM64 builds) is the only way to get:
- live snapping during drag (`WM_MOVING`)
- prevent-deactivation for games
- a true maximized state inside a split (`WM_GETMINMAXINFO`)
- title-bar buttons drawn inside custom frames

Injection is **off by default** and per-feature opt-in, with a clear warning. It never targets processes with exclusive-fullscreen or known anti-cheat modules (block list plus fullscreen guard), and it is excluded per app. It ships in a separate native component (`Tessera.Hooks`) written in C++, because hook procedures that run inside foreign processes must not load the CLR. This is the only place native C++ is justified.

## 6. Admin-required items

Logon-screen image (LCK-06), lock-screen screen saver (SSV-05), hide lock screen (OVR-02), lock-screen monitor timeout (OVR-04), elevated helper for elevated apps (LAU-12, TRY-12), ETW process trigger option (TRG-07), firewall rule for remote control (REM-01), per-machine install (GEN-09). Each runs through a separate, explicit elevation step (`runas` of a small helper verb) and never makes the main process elevated.

## 7. Gaming & anti-cheat

- The default build injects nothing into any process.
- Low-level mouse/keyboard hooks are installed only while a feature needing them is enabled. They run on a dedicated high-priority thread, and their handlers do O(1) work (the hook timeout is respected).
- Fullscreen guard: `SHQueryUserNotificationState` (`QUNS_RUNNING_D3D_FULL_SCREEN`, `QUNS_BUSY`) plus a check for borderless windows covering the monitor. While it is active, overlays hide and input hooks pass through untouched.
- Windows Graphics Capture (mirroring) is used only on explicit user action.

## 8. Platform matrix
Windows 11 23H2, 24H2 and 25H2, on x64 and ARM64. Windows 10 is not a target, although most code will run there.
