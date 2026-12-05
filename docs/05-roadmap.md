# 05 — Phased roadmap

Each phase: design notes and ADR updates → implement → compile → automated tests → manual checklist handed to the owner → **owner reports results** → fixes → marked Verified → commit and tag `v0.N-phaseN`. A later phase never starts by breaking an earlier verified one: earlier phases' regression checklists are re-run (abbreviated) at every phase exit.

Order rationale: the owner's two problems first (1, 2), then the shared engine everything else uses (3), then features ordered by dependency (monitor model → profiles → wallpaper → splits needing taskbars and wallpaper).

| Phase | Name | Matrix rows | Depends on |
|---|---|---|---|
| 0 | Research & architecture | — | — |
| **1** | **Core host + launch-monitor placement** | LAU-01..07, 11–13, GEN-01/02/04/11/12/15/18/19/20/22, MON-12 (model) | 0 |
| **2** | **Tray replication on secondary monitors** | TRY-01..11, 13 | 1 |
| 3 | Function engine, hotkeys, basic window functions | FUN-00..10, 18, 20–23, 25; WM-09..14, 16; SSV-07; GEN-03/05/14 | 1 |
| 4 | Monitor configuration & profiles, audio devices | MON-01..11; AUD-01/02; FUN-15/16 | 3 |
| 5 | Window management extras, snapping, mouse | WM-01..06, 08; LAU-08..10; SNP-01/02/04–06; MOU-01..05 | 3 |
| 6 | Window position & desktop icon profiles | WPP-*, DIP-*, FUN-12/17 | 3 |
| 7 | Wallpaper & lock screen, linked profiles | WAL-*, LCK-01..05, MON-09, AUD-03, GEN-13, FUN-14 | 4 |
| 8 | Monitor fading & mirroring | FAD-01..04, FUN-13/19 | 3 |
| 9 | Triggers & scripted functions | TRG-*, SCR-* | 3, 4 |
| 10 | Multi-monitor replacement taskbars (optional mode) | TBR-*, TBC-*, PRV-*, TRY-14, LAU-14 | 2, 3 |
| 11 | Title-bar buttons + opt-in native hooks | TTB-*, SNP-03, WM-15, FUN-11 | 3 |
| 12 | Monitor splitting & padding | SPL-*, FAD-05, FUN-24 | 7, 10 |
| 13 | Alt+Tab handler | ALT-*, OVR-06 | 3 |
| 14 | Multi-monitor screen savers | SSV-01..04, 06, 08 | 7 |
| 15 | Windows tweaks & admin-only items | OVR-01..05, LCK-06, SSV-05 | 3 |
| 16 | Remote control | REM-01..06 | 3 |
| 17 | Hardening: elevated helper, updates, localisation, administration, installer/uninstaller, 24 h soak | LAU-12 helper, TRY-12, GEN-06..10, 16, 19 | all |

---

## Phase 1 — Core host + launch-monitor placement

### Deliverables
- `Tessera.Core` (AOT): single instance, message loop, tray icon (Enabled toggle, Settings, Open logs, Start with Windows, Exit), logging, settings store with backups, recovery journal skeleton, capability probe skeleton.
- `MonitorService`, `WindowEventHub`, `FullscreenGuard`, `RuleEngine`.
- `launch-placement` module (ADR-0003) with modes: launch origin / cursor / Start-only / off; relative-or-centre placement; exclusions; diagnostic log line per decision (origin source, monitors, timings).
- `Tessera.Settings` (WPF Fluent): General (autostart, logging level), Launch placement (mode, placement style, re-assert, exclusions with app picker), Diagnostics (log folder, export bundle).
- `Tessera.TestApp`: launch behaviours for testing.
- Unit tests: geometry (≥40 cases incl. negative coordinates, portrait, 100–200 % DPI), origin inference via recorded traces (≥25 scenarios), rules, settings migration and corruption recovery.

### Exit criteria (measurable)
1. ≥95 % correct monitor across the app matrix below (each app × {taskbar, Start, Explorer window or desktop shortcut} × {launched from M1, launched from M2}).
2. 0 moved pre-existing windows in a 1 h soak with normal use.
3. p95 placement ≤150 ms after first show (from the log).
4. Core idle < 0.1 % CPU (10 min avg) and < 40 MB private bytes.
5. No admin prompt at any point; autostart works after reboot.
6. Killing Core with Task Manager doesn't affect any window; next start is clean.

### App test matrix (owner to adjust to their real apps)
Notepad, Calculator (packaged), Settings (packaged), File Explorer (new window), Edge, Chrome or Firefox, VS Code, Discord, Steam, Spotify, Word or Excel, Paint, Terminal, Task Manager (elevated → expected limitation), OBS, a game launcher, Photos (packaged), 7-Zip File Manager, Tessera.TestApp ("restores saved position" mode), Tessera.TestApp ("CW_USEDEFAULT" mode).

### Manual testing checklist — Phase 1

> The numbered checklist used for the owner's test run is [testing/phase-1-checklist.md](testing/phase-1-checklist.md). The outline below is the original plan.
**Setup**
- [ ] Record Windows version (`winver`), monitor list (resolution, scale %, refresh, orientation, which is primary).
- [ ] Install per-user; confirm no UAC prompt.
- [ ] Tray icon appears; hover tooltip shows "Tessera — enabled".

**Launch placement: origin**
- [ ] For each matrix app, close it on monitor 1 (so it remembers M1). Launch from the **taskbar on monitor 2** → opens on M2.
- [ ] Same via **Start menu opened on M2** → M2.
- [ ] Same via **desktop shortcut on M2** (double-click) → M2.
- [ ] Same via a **File Explorer window on M2** (double-click a document) → M2.
- [ ] **Win+R on M2** (Run dialog appears on M2) → M2.
- [ ] Keyboard launch with the cursor parked on M1 but the taskbar/Start interaction on M2 → M2 (origin beats cursor).
- [ ] Repeat a sample of 5 apps launching **from M1** after closing them on M2 → M1.
- [ ] Single-instance app already open on M1: open a *new window* via its taskbar jump list on M2 → new window on M2; existing window **not moved**.
- [ ] Slow app (e.g., Steam/Office): launch from M2, then immediately move the cursor to M1 → still opens on M2.

**Window states & geometry**
- [ ] App last closed maximized on M1 → opens **maximized** on M2, filling M2's work area (not covering the taskbar).
- [ ] Mixed DPI: launch a per-monitor-aware app (Edge), a system-aware app (older Win32) and a DPI-unaware app (TestApp unaware mode) on the higher-scale monitor → none oversized, none off-screen, text crisp where the app supports it.
- [ ] Different resolutions: window larger than the target work area → clamped inside.
- [ ] Portrait monitor (if available) → window fully visible.
- [ ] Mixed refresh rates: no flicker or mode change on either monitor.
- [ ] Minimized-on-launch app (start minimized shortcut) → stays minimized; restores onto the origin monitor.

**Fallback & modes**
- [ ] Mode "Cursor monitor": launches follow the cursor only.
- [ ] Mode "Start menu only": taskbar launches not moved; Start launches moved.
- [ ] Mode "Off": nothing moved.
- [ ] Exclusion: add an app via the picker → never moved.
- [ ] Toggle "Enabled" from the tray → takes effect immediately.

**Must NOT happen**
- [ ] Open dialogs (Save As, Properties) in an app on M1 → not moved to another monitor.
- [ ] Tooltips, menus, notification toasts, Start/Search, Alt+Tab, Task View → never moved.
- [ ] Fullscreen game / borderless fullscreen video → never moved; no stutter.
- [ ] Existing windows never move when monitors sleep/wake or when docking.
- [ ] Elevated app (Task Manager): opens wherever Windows puts it; log says "skipped: elevated". Not a crash.

**Resources & robustness**
- [ ] Task Manager → Details: Tessera.Core CPU 0 % at idle over 10 min; memory (private working set) under 40 MB.
- [ ] Settings window opens <1 s; closing it removes the Settings process.
- [ ] Reboot: Tessera starts automatically; no UAC.
- [ ] Turn off "Start with Windows" → reboot → not started.
- [ ] End Tessera.Core in Task Manager → no windows affected; restart works.
- [ ] Corrupt `settings.json` (type garbage) → app starts, restores from backup, logs a warning.
- [ ] Unplug/replug a monitor while running → no crash; placement still correct afterwards.
- [ ] Export diagnostics bundle → zip contains logs + monitor topology, no personal file contents.

**Report back**: matrix results (pass/fail per cell), Windows version, monitor details, any log lines for failures (Settings → Diagnostics → Export).

---

## Phase 2 — System tray replication on secondary monitors

### Deliverables
- Feasibility spike first (1–2 days): relay self-test on the owner's build, a list of seeded vs non-seeded apps, and a click-forwarding check. **Go/no-go report before full implementation.**
- **Owner requirement:** the secondary taskbar must feel as complete as the primary. The spike investigates each item separately and reports how it works or why not, with alternatives: hidden (overflow) icons, network/Wi-Fi, volume, Bluetooth, Quick Settings, clock & date, and third-party tray icons. None of these is treated as optional.
- `TrayRelay` (ADR-0004), `tray-mirror` module: tray strip beside each secondary taskbar's clock, chevron fallback mode, per-icon hide/reorder, tooltips, click forwarding (v0/v3/v4 semantics), Explorer-restart recovery, forwarding watchdog, conflict detection with other shell tools.

### Exit criteria
1. Primary tray unaffected: identical icons and behaviour with Tessera on or off (24 h soak).
2. ≥90 % of running tray apps visible on secondary taskbars within 2 s of start; 100 % of apps started after Tessera.
3. Clicks: action works in 100 % and the menu opens on the clicked monitor in ≥90 % of the tray test matrix.
4. Killing Tessera or restarting Explorer never loses a primary tray icon.
5. Idle budget still met.

### Tray app test matrix (owner to adjust)
OneDrive, Discord, Steam, Teams, Spotify, a VPN client, Dropbox/Google Drive, NVIDIA/AMD software, Logitech/Razer software, Windows Security, Bluetooth (system), Safely Remove Hardware (system), a password manager, Everything search, Tessera.TestApp tray mode (v0, v3, v4 icon versions), an elevated tray app (expected limitation).

### Manual testing checklist — Phase 2
**Baseline (before enabling)**
- [ ] Screenshot the primary tray + overflow; note the icon count.

**Relay safety**
- [ ] Enable tray mirroring → primary tray still identical (count, order, overflow contents).
- [ ] Start a new tray app → appears on both primary and every secondary tray strip.
- [ ] Quit a tray app → disappears from both.
- [ ] `taskkill /f /im explorer.exe`, then `explorer.exe` → primary tray rebuilt as normal; strips recover within 5 s.
- [ ] End Tessera.Core forcibly → primary tray unaffected; new tray apps still register on the primary.
- [ ] Settings window frozen (debug "hang UI" command) → other apps' tray icons still update.

**Appearance (native taskbar preserved)**
- [ ] Strip sits beside the clock on each secondary taskbar, matches light/dark theme and scale.
- [ ] Taskbar auto-hide on → strip hides and shows with the taskbar.
- [ ] Taskbar alignment left/centre → strip doesn't overlap app buttons; if it would, chevron mode engages or is offered.
- [ ] Fullscreen app on the secondary → strip hidden.
- [ ] DPI change of the secondary monitor → strip rescales within 1 s.

**Interaction (per tray matrix app)**
- [ ] Hover → tooltip text matches.
- [ ] Left click → same action as the primary.
- [ ] Double click → same action as the primary.
- [ ] Right click → context menu opens **on the secondary monitor** near the strip; menu items work; menu dismisses on click-away.
- [ ] Animated/updating icons (e.g., Discord unread, OneDrive sync) update within 1 s.
- [ ] TestApp v0/v3/v4 icons each receive the correct message format (TestApp shows a log).
- [ ] Elevated tray app → visible; click shows "requires elevated helper" notice; no crash.

**Options**
- [ ] Hide an icon on secondaries only → hidden there, still on the primary.
- [ ] Reorder icons → persists after restart.
- [ ] Chevron flyout mode → flyout opens on the clicked monitor and lists all icons.
- [ ] Disable mirroring → strips removed; relay released (primary untouched).

**Resources**
- [ ] Idle CPU/memory budget still met with 20+ tray icons.

**Report back**: per-app results, apps that didn't seed until restarted, screenshots of any layout overlap.

---

## Phases 3–17: acceptance gates (detailed checklists written at the start of each phase)

| Phase | Gate highlights |
|---|---|
| 3 | Every function meets AC-GEO/AC-LAT on the rig; hotkey conflicts reported; minimized-to-tray windows restored after forced kill |
| 4 | Profile round-trip reproduces CCD config exactly; auto-revert on unconfirmed changes; audio switching for all 4 roles |
| 5 | Snapping (on-release) exact; mouse wrap/snag on mixed-resolution rig; no interference in fullscreen games |
| 6 | 20-window profile restore within AC-GEO; desktop icons restored ±1 grid after monitor change |
| 7 | Pixel-exact spanned wallpaper across mixed DPI and negative coordinates; slideshow ±1 s; lock screen applied |
| 8 | Fading never blocks input; mirroring uses GPU only while visible |
| 9 | Each trigger event fires once within 100 ms; script host 0 MB at idle; audit gap G1 closed |
| 10 | Replacement taskbars: AppBar work areas correct; grouping matches native for 20 apps; native taskbars restored on exit and crash |
| 11 | Overlay title-bar buttons aligned within 2 px on standard frames; hooks opt-in and absent from games |
| 12 | Maximize-into-split within 1 frame for 20 apps (default mode) |
| 13 | Alt+Tab appears within 100 ms; native fallback when the hook is blocked |
| 14 | Per-monitor savers, input dismisses all, password on resume |
| 15 | Each tweak reversible; admin items use the helper only |
| 16 | Pairing required; unpaired requests rejected; access log complete |
| 17 | Silent install/uninstall clean; updates without admin; 24 h soak within budget; localisation switch |
