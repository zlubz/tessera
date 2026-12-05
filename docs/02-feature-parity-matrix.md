# 02 — Feature parity matrix

Every publicly documented DisplayFusion Pro capability, one row each. This matrix is the authoritative tracker.

Status values: `Not started` → `Implemented (untested)` → `Verified` (only after the owner's test report) · `Partial` · `Documented limitation` · `N/A`. **No row is Verified yet.**

### Legend

- **API class**: **D** documented Win32/COM/WinRT · **U** undocumented API or format · **X** depends on Explorer's internal window layout or behaviour · **I** needs code injected into other processes (native hook DLL; opt-in only, see ADR-0002) · **N/A** not applicable
- **Admin**: **No** means it works as a standard user · **Opt** means admin is only for an optional part · **Yes** means admin is required
- **Risk**: **L**ow, **M**edium, **H**igh (fragility across Windows updates, or stability/anti-cheat risk)
- **Ph**: roadmap phase ([05-roadmap.md](05-roadmap.md))
- Shared criteria referenced below:
  - **AC-GEO**: the result rect is within ±2 physical px of expected on every monitor of the test rig (mixed DPI 100/125/150/175 %, mixed resolutions, portrait and landscape).
  - **AC-LAT**: the action completes within 150 ms of its trigger at the 95th percentile.
  - **AC-FS**: inactive and skipped while a fullscreen or exclusive game is in front of the monitor; zero hooks or overlays on that game.
  - **AC-IDLE**: the feature enabled but unused adds less than 0.05 % average CPU and less than 2 MB private bytes over 10 min.

---

## 1. Monitor-specific application launching (owner priority #1)

| ID | Feature | DF | Implementation approach | API | Admin | Risk | Ph | Acceptance criteria | Status |
|---|---|---|---|---|---|---|---|---|---|
| LAU-01 | New app windows open on the monitor they were launched from (taskbar, Start, Explorer window, desktop, Run, Search, jump list) | Pro ("move newly opened windows to current monitor") | WinEvent `EVENT_OBJECT_SHOW`/`UNCLOAKED` out of context; launch origin = latest user interaction before process creation (or window show) from a foreground history; parent-process window as another signal (ADR-0003) | D | No | M | 1 | ≥95 % correct monitor across the 20-app test matrix × 3 launch surfaces × 2 monitors; AC-LAT measured from first show | Implemented (untested) |
| LAU-02 | Cursor monitor as fallback when origin unknown | Pro | `GetCursorPos` → `MonitorFromPoint` | D | No | L | 1 | With history disabled, 100 % land on the cursor monitor | Implemented (untested) |
| LAU-03 | Option: only move windows launched from Start Menu | Pro | Origin classifier tags `StartMenuExperienceHost`/`SearchHost` foreground | D/X | No | M | 1 | With the option on, taskbar and Explorer launches are not moved and Start launches are | Implemented (untested) |
| LAU-04 | Maximized windows open maximized on the target monitor | — (implied) | `SetWindowPlacement` with normal rect on target + `SW_SHOWMAXIMIZED` | D | No | L | 1 | Maximized state preserved; fills the target work area; no restore flash longer than 1 frame in 90 % of runs | Implemented (untested) |
| LAU-05 | Correct size across mixed DPI/resolution (PMv2, system-aware, unaware apps) | — | Move then re-fit: move to target origin, let `WM_DPICHANGED` resize, then clamp to work area | D | No | M | 1 | AC-GEO; the window is never larger than the target work area | Implemented (untested) |
| LAU-06 | Never move pre-existing windows; one placement per window | — | Seen-window set; at most 1 re-assert within 750 ms if the app moves itself back | D | No | L | 1 | 0 moves of windows that existed before launch, over a 1 h soak | Implemented (untested) |
| LAU-07 | Per-app exclusion ("ignore moving new windows") | Free (compat) | Rule engine by process, class and title | D | No | L | 1 | Excluded app never moved | Implemented (untested) |
| LAU-08 | Child dialogs move to the parent's monitor | Pro | Owned window → owner's monitor; centre over parent | D | No | L | 5 | Dialogs of a parent on monitor 2 open on monitor 2 (10 apps) | Not started |
| LAU-09 | Centre non-overlapping child windows over parent; option for overlapping too | Pro | Same, with overlap test | D | No | L | 5 | Matches the option on 10 apps | Not started |
| LAU-10 | Move only modal child windows option | Pro | Owner disabled (`IsWindowEnabled(owner)==false`) heuristic | D | No | M | 5 | Modeless tool windows untouched | Not started |
| LAU-11 | Packaged/UWP apps (cloaked `ApplicationFrameWindow`) | — | Handle `EVENT_OBJECT_UNCLOAKED`, `DWMWA_CLOAKED` | D | No | M | 1 | Calculator, Settings and Photos land on the origin monitor | Implemented (untested) |
| LAU-12 | Elevated apps | — | UIPI blocks moving them from a standard process; optional elevated helper | D | Opt | M | 1 (doc) / 17 (helper) | Limitation documented; with helper, elevated apps placed | Documented limitation (detects and logs; helper in Phase 17) |
| LAU-13 | Fullscreen/game windows never moved | — | Skip borderless windows covering the monitor and `QUNS_RUNNING_D3D_FULL_SCREEN` | D | No | L | 1 | AC-FS | Implemented (untested) |
| LAU-14 | Taskbar shortcuts "launch on same monitor" | Pro (taskbar) | Provided by our taskbar launcher (`SEE_MASK_HMONITOR` + placement engine) | D | No | L | 10 | 100 % for shortcuts on each taskbar | Not started |

## 2. System tray replication (owner priority #2)

| ID | Feature | DF | Implementation approach | API | Admin | Risk | Ph | Acceptance criteria | Status |
|---|---|---|---|---|---|---|---|---|---|
| TRY-01 | Capture all notification-icon registrations without touching Explorer | Pro | Hidden top-most window of class `Shell_TrayWnd` receives `Shell_NotifyIcon` `WM_COPYDATA` first; records it and **forwards every message to Explorer's tray unchanged** (ADR-0004) | X | No | H | 2 | Primary tray identical before/after (icon count, order, behaviour) over a 24 h soak | Not started |
| TRY-02 | Seed icons that existed before we started | Pro | Broadcast `TaskbarCreated` so apps re-register; apps that ignore it are listed in known issues | D | No | M | 2 | ≥90 % of running tray apps appear within 2 s of start | Not started |
| TRY-03 | Tray icons shown on every secondary monitor, keeping the native Win11 taskbar | Pro | Tray strip window that follows `Shell_SecondaryTrayWnd` (location events), placed beside the clock | X | No | M | 2 | Icons visible on each secondary taskbar; follows auto-hide, taskbar moves and DPI changes within 100 ms | Not started |
| TRY-04 | Left, right, double and middle clicks plus context menus work from the secondary tray | Pro | Post the icon's callback message per `NOTIFYICON_VERSION` 0/3/4 with anchor coordinates on the secondary monitor; `AllowSetForegroundWindow` | D | No | M | 2 | 20-app matrix: menu opens on the clicked monitor in ≥90 % and the action works in 100 % | Not started |
| TRY-05 | Tooltips | Pro | Our own tooltip from the recorded `szTip` | D | No | L | 2 | Tooltip text matches the primary within 1 s of update | Not started |
| TRY-06 | Show all icons, including the primary "hidden icons" overflow | Pro (DF help) | Our strip has no overflow by default; per-icon hide/reorder | D | No | L | 2 | All captured icons visible unless the user hides them | Not started |
| TRY-07 | Icon updates/animations (`NIM_MODIFY`), removal (`NIM_DELETE`), owner crash cleanup | Pro | Apply on receipt; drop icons whose owner `hWnd` is gone | D | No | L | 2 | Updates within 100 ms; no orphans after owner kill | Not started |
| TRY-08 | Survive Explorer restarts | — | Detect `TaskbarCreated`/new `Shell_TrayWnd`, re-assert relay | X | No | M | 2 | After `taskkill /f /im explorer.exe` + restart, the strip recovers within 5 s | Not started |
| TRY-09 | Fail-safe: if Tessera crashes or hangs, the Windows tray keeps working | — | Relay on its own thread with no blocking work; on crash the window is destroyed and lookups fall back to Explorer | X | No | M | 2 | Killing Tessera does not lose a single primary-tray icon; a frozen UI thread does not block `Shell_NotifyIcon` | Not started |
| TRY-10 | Balloon/notification info (`NIF_INFO`) | Pro | Forwarded to Explorer (toasts appear natively) | D | No | L | 2 | Native toasts still appear | Not started |
| TRY-11 | System controls on secondary taskbars: network/Wi-Fi, volume, Bluetooth, Quick Settings, clock & date, notification centre | Pro (as icons) | **Required, not optional (owner).** Phase 2 investigates every route: native flyouts opened on the clicked monitor (shell commands, `ms-settings`/`ms-actioncenter` URIs, simulated hotkeys with the secondary taskbar focused), our own controls via documented APIs (Core Audio `IAudioEndpointVolume`, WinRT `Windows.Devices.Radios`/`WiFi`/`Bluetooth`, `Windows.Networking.Connectivity`), and native Win11 clock/notification support on secondary taskbars | X/U/D | No | H | 2 | Each control reachable from every secondary taskbar; opens or operates on the clicked monitor, or a documented Windows limitation with our own replacement control | Not started |
| TRY-12 | Icons of elevated apps clickable | — | UIPI blocks posting; optional elevated helper | D | Opt | M | 17 | Documented; works with helper | Not started |
| TRY-13 | Fallback "tray flyout" (chevron popup) mode | — | Popup panel if the inline strip conflicts with the taskbar layout | D | No | L | 2 | Toggle works on all secondary monitors | Not started |
| TRY-14 | Tray position left/right on replacement taskbars; disable tray | Pro | Taskbar layout option | D | No | L | 10 | Matches the option | Not started |

## 3. Multi-monitor taskbars (replacement taskbars, optional mode)

| ID | Feature | DF | Implementation approach | API | Admin | Risk | Ph | Acceptance criteria | Status |
|---|---|---|---|---|---|---|---|---|---|
| TBR-01 | Taskbar on each monitor | Pro | AppBar (`SHAppBarMessage`) per monitor; WPF/Win32 UI | D | No | M | 10 | Work area reserved correctly on each monitor; maximized windows respect it | Not started |
| TBR-02 | Mode: all windows on every taskbar / only that monitor's windows | Pro | Task list from `RegisterShellHookWindow` + WinEvents; monitor filter | D | No | L | 10 | Window appears on the right taskbar within 100 ms of moving | Not started |
| TBR-03 | Windows visual style / native Win11 look (Mica, rounded, dark/light) | Pro | `DwmSetWindowAttribute` (system backdrop), theme colours from `UISettings` | D | No | L | 10 | Side-by-side visual review; follows theme switch within 1 s | Not started |
| TBR-04 | Button grouping by application | Pro | Group by AppUserModelID (`SHGetPropertyStoreForWindow`, `GetApplicationUserModelId`) | D | No | M | 10 | Grouping matches native for 20 apps | Not started |
| TBR-05 | Button style: icons only / icons + text | Pro | Layout option | D | No | L | 10 | Matches the option | Not started |
| TBR-06 | Pinned items; merged with running buttons or separate | Pro | Read the User Pinned\TaskBar `.lnk` folder plus our own pins; packaged-app pins via AUMID | X/U | No | M | 10 | Native pins appear; launching works | Not started |
| TBR-07 | Middle-click: new instance / close / move to next / move to previous monitor | Pro | Shell launch by AUMID or path; `WM_CLOSE`; window functions | D | No | L | 10 | Each option works on 10 apps | Not started |
| TBR-08 | Focus window when dragging over its button | Pro | Hover timer during drag | D | No | L | 10 | Activates after 500 ms hover | Not started |
| TBR-09 | Show taskbar in front of fullscreen apps when they lose focus | Pro | Z-order on foreground change | D | No | L | 10 | Matches the option | Not started |
| TBR-10 | Allow taskbar reloading while fullscreen apps run | Pro | Option gate | D | No | L | 10 | Matches the option | Not started |
| TBR-11 | Start button (native Start and third-party Start menus: Open-Shell, StartIsBack, Start11, etc.) | Pro | Open Start via the documented shell command or simulated Win key; third-party via their documented hooks | X | No | M | 10 | Start opens on that monitor where Windows allows; behaviour documented per Start menu | Not started |
| TBR-12 | Show Desktop button | Pro | `IShellDispatch::ToggleDesktop` | D | No | L | 10 | Matches native | Not started |
| TBR-13 | Clock matching Windows; opens calendar/notification centre | Pro | Own clock; opens native panel (`Win+N` equivalent) | D/X | No | L | 10 | Format follows regional settings | Not started |
| TBR-14 | Opacity, and disable transparency on all taskbars including native | Pro | Own: layered alpha. Native: no public API, needs a shell setting or is a gap | D/X | No | M | 10 | Own taskbars honour opacity; native support documented | Not started |
| TBR-15 | Hide native secondary taskbars when replacement taskbars are enabled | Pro (implied) | Hide `Shell_SecondaryTrayWnd` with `ShowWindow` + re-assert, restore on exit or crash | X | No | H | 10 | Restored 100 % on exit and on crash recovery | Not started |
| TBR-16 | Flashing (attention) and progress indicators | Pro (implied) | Flash via `HSHELL_FLASH`; **other apps' `ITaskbarList3` progress has no public read API** | D/X | No | H | 10 | Flash works; progress is a known gap or uses UIA from the native taskbar | Not started |
| TBR-17 | Window context menu on taskbar button | Pro | System menu via `GetSystemMenu` + `TrackPopupMenu` + `WM_SYSCOMMAND` | D | No | M | 10 | Restore/Move/Close work | Not started |
| TBR-18 | Shortcuts to run as administrator | Pro | `ShellExecuteEx` "runas" (UAC prompt) | D | No | L | 10 | UAC prompt appears; app elevated | Not started |
| TBR-19 | Taskbar right-click menu (size, position, auto-hide, clock, tray, Start, Show Desktop, alignment, style, grouping) | Pro | Context menu bound to per-taskbar settings | D | No | L | 10 | Each item changes only that taskbar | Not started |

## 4. Independent taskbar configuration & shortcuts

| ID | Feature | DF | Implementation approach | API | Admin | Risk | Ph | Acceptance criteria | Status |
|---|---|---|---|---|---|---|---|---|---|
| TBC-01 | Position per taskbar (match Windows or any edge) | Pro | AppBar edge | D | No | L | 10 | All 4 edges work on each monitor | Not started |
| TBC-02 | Size per taskbar (match Windows or custom) | Pro | AppBar thickness | D | No | L | 10 | Custom size honoured at all DPIs | Not started |
| TBC-03 | Auto-hide per taskbar | Pro | AppBar autohide (`ABM_SETAUTOHIDEBAREX`) | D | No | M | 10 | Reveals on edge hover within 200 ms | Not started |
| TBC-04 | Button alignment left/right/top/bottom/centre | Pro | Layout | D | No | L | 10 | Matches the option | Not started |
| TBC-05 | Application shortcut with arguments, same-monitor launch, admin launch, packaged-app support | Pro | `ShellExecuteEx` + `SEE_MASK_HMONITOR`; packaged via `shell:AppsFolder\<AUMID>` | D | No | L | 10 | Each property works | Not started |
| TBC-06 | File and folder shortcuts (folder opens on same monitor) | Pro | Shell launch + placement engine | D | No | L | 10 | Opens on the taskbar's monitor | Not started |
| TBC-07 | Website shortcuts with favicon | Pro | Default browser; favicon fetched once and cached | D | No | L | 10 | Favicon shown; opens URL | Not started |
| TBC-08 | Edit, remove, rename, custom icon, reorder, copy to other taskbars | Pro | Settings UI | D | No | L | 10 | Each operation persists across restart | Not started |

## 5. Window previews & jump lists

| ID | Feature | DF | Implementation approach | API | Admin | Risk | Ph | Acceptance criteria | Status |
|---|---|---|---|---|---|---|---|---|---|
| PRV-01 | Live thumbnail previews (modern style) | Pro | `DwmRegisterThumbnail` | D | No | L | 10 | Preview appears within 300 ms; live updates | Not started |
| PRV-02 | Classic preview style | Pro | Alternate template | D | No | L | 10 | Matches the option | Not started |
| PRV-03 | Aero Peek on hover | Pro | `DwmpActivateLivePreview` (undocumented ordinal); fallback: fade other windows with our overlay | U | No | H | 10 | Peek or fallback works; failure path never crashes | Not started |
| PRV-04 | Jump lists: recent/frequent items | Pro | `IApplicationDocumentLists` (documented) | D | No | M | 10 | Matches native recent list for 10 apps | Not started |
| PRV-05 | Jump lists: app tasks/custom categories/pinned items | Pro | Parse `CustomDestinations`/`AutomaticDestinations` files (undocumented formats) | U | No | H | 10 | Matches native for 10 apps; parser failure falls back to recent-only | Not started |
| PRV-06 | Add Tessera functions to jump lists | Pro | Our own menu section | D | No | L | 10 | Functions run on the target window | Not started |
| PRV-07 | Option "Use Jump Lists"; management buttons to clear | Pro | Settings | D | No | L | 10 | Toggle works | Not started |

## 6. Monitor configuration & profiles

| ID | Feature | DF | Implementation approach | API | Admin | Risk | Ph | Acceptance criteria | Status |
|---|---|---|---|---|---|---|---|---|---|
| MON-01 | Resolution, colour depth, refresh rate, orientation | Free | CCD `QueryDisplayConfig`/`SetDisplayConfig`, `ChangeDisplaySettingsEx` | D | No | M | 4 | Each mode change applies and reverts on test rig | Not started |
| MON-02 | Enable/disable monitors | Free | CCD topology paths | D | No | M | 4 | Toggle applies; re-enable restores position | Not started |
| MON-03 | Change primary monitor | Free | CCD source positions (primary at 0,0) | D | No | M | 4 | Primary changes without layout drift | Not started |
| MON-04 | Arrange monitors by drag; set exact X/Y | Free | CCD source mode positions | D | No | M | 4 | Arrangement persists after reboot | Not started |
| MON-05 | Identify monitors overlay; refresh detection | Free | Topmost numbered overlays; `WM_DISPLAYCHANGE` | D | No | L | 4 | Numbers match settings UI | Not started |
| MON-06 | Live preview of changes with revert timer | Free | Apply + 15 s confirm dialog + rollback | D | No | L | 4 | Auto-revert works if unconfirmed | Not started |
| MON-07 | Save/overwrite/load/rename/delete monitor profiles | Pro | Serialize CCD paths/modes keyed by monitor EDID identity | D | No | M | 4 | Profile round-trip reproduces config exactly | Not started |
| MON-08 | Load profile by hotkey, tray menu, title-bar button, function, trigger | Pro | Function registry | D | No | L | 4 | Each entry point loads the profile | Not started |
| MON-09 | Link wallpaper, desktop icon and window position profiles plus audio devices to a monitor profile | Pro | Profile composition | D/U | No | M | 7 | All linked items applied after load | Not started |
| MON-10 | Per-monitor DPI scaling in profiles | — (implied by "monitor settings") | `DisplayConfigSetDeviceInfo` with undocumented type | U | No | H | 4 | Works on test rig; feature-flagged off if detection fails | Not started |
| MON-11 | Load next/previous monitor profile (alphabetical) | Pro | Functions | D | No | L | 4 | Cycles in order | Not started |
| MON-12 | Mixed refresh rates, orientations, resolutions supported by all features | Brief | Monitor model stores physical rects, DPI, rotation and refresh; all geometry via that model | D | No | M | 1+ | AC-GEO on rig incl. portrait | Implemented (untested) |

## 7. Monitor splitting & padding

| ID | Feature | DF | Implementation approach | API | Admin | Risk | Ph | Acceptance criteria | Status |
|---|---|---|---|---|---|---|---|---|---|
| SPL-01 | Split a monitor into virtual monitors (horizontal/vertical, presets) | Pro | Our virtual monitor model (no OS virtual monitors); all modules query it | D | No | M | 12 | Splits shown in config UI and used by all modules | Not started |
| SPL-02 | Maximize into a split | Pro | Default: intercept maximize (location events) and size to split rect. Opt-in: in-process `WM_GETMINMAXINFO` hook for true maximized state | D / I | No | H | 12 | Default mode: window fills split within 1 frame of maximize for 20 apps; known flicker documented | Not started |
| SPL-03 | Per-split taskbar, wallpaper, screen saver, fading, window management | Pro | Modules consume split model | D | No | M | 12 | Each module honours splits | Not started |
| SPL-04 | Auto-split for Eyefinity/nVidia Surround spanned displays | Pro | Detect spanned surface by resolution/EDID; preset splits | D | No | M | 12 | Correct split suggestion on spanned rig (needs tester) | Not started |
| SPL-05 | Padding (bezel compensation, reserved margins) | Pro | Virtual work area reduced by padding | D | No | L | 12 | Maximized windows respect padding | Not started |
| SPL-06 | Auto-fill all splits, delete, reset, show preview | Pro | Config UI | D | No | L | 12 | Each control works | Not started |
| SPL-07 | Monitor selector when dragging over split monitors | Pro | Move/size events + overlay | D | No | M | 12 | Drop into split snaps window to it | Not started |
| SPL-08 | Fullscreen video/games not constrained to splits | Pro (documented limitation) | Same limitation | N/A | — | — | 12 | Documented | Not started |
| SPL-09 | "Maximize window (ignore monitor splits)" function | Pro | Function | D | No | L | 12 | Fills whole physical monitor | Not started |

## 8. Window management

| ID | Feature | DF | Implementation approach | API | Admin | Risk | Ph | Acceptance criteria | Status |
|---|---|---|---|---|---|---|---|---|---|
| WM-01 | Drag maximized windows between monitors | Free | Native Win11 already allows; plus our monitor selector | D | No | L | 5 | Window re-maximizes on drop monitor | Not started |
| WM-02 | Monitor selector while dragging | Free | `EVENT_SYSTEM_MOVESIZESTART/END` + overlay per monitor | D | No | M | 5 | Selector appears within 100 ms; drop maximizes on chosen monitor | Not started |
| WM-03 | Middle-click title bar → next monitor (Shift = previous) | Free | Low-level mouse hook only while enabled; `WM_NCHITTEST` via `SendMessageTimeout` | D | No | M | 5 | Works on 20 apps; never swallows middle-click elsewhere | Not started |
| WM-04 | Size & position tooltip while moving/resizing | Pro | Move/size events + location change + tooltip window | D | No | L | 5 | Values match actual rect | Not started |
| WM-05 | Win+M minimizes windows on all screens | Free | Native behaviour plus enforcement option | D | No | L | 5 | All monitors minimized | Not started |
| WM-06 | Enable/disable Aero Shake | Free | HKCU `DisallowShaking` | D | No | L | 5 | Shake disabled/enabled after toggle | Not started |
| WM-07 | Move newly opened windows to current monitor | Pro | = LAU-01/02 | D | No | M | 1 | See LAU | Implemented (untested) |
| WM-08 | Move child dialogs to parent window | Pro | = LAU-08..10 | D | No | L | 5 | See LAU | Not started |
| WM-09 | Minimize to system tray | Pro | Hide window + our notify icon; hidden-window journal for crash recovery | D | No | M | 3 | Window restored from icon; restored automatically after Tessera crash | Not started |
| WM-10 | Rollup to title bar / to icon / to "hat" | Pro | Resize to caption height, `SetWindowRgn` fallback for min-size apps; icon/hat variants as small proxy windows | D | No | M | 3 | Rollup + unroll restores exact rect on 10 apps | Not started |
| WM-11 | Always on top toggle | Free | `SetWindowPos(HWND_TOPMOST)` | D | No | L | 3 | Toggles | Not started |
| WM-12 | Window transparency toggle | Free | `WS_EX_LAYERED` + `SetLayeredWindowAttributes` | D | No | M | 3 | Toggles; apps with own layering excluded via compat | Not started |
| WM-13 | Send window to back | Pro | `SetWindowPos(HWND_BOTTOM)` | D | No | L | 3 | Window goes behind others | Not started |
| WM-14 | Highlight window / disable all highlights | Pro | Coloured border overlay tracking window | D | No | L | 3 | Border tracks moves | Not started |
| WM-15 | Prevent window deactivation (games) | Pro | Requires in-process hook ignoring deactivation messages | I | No | H | 11 | Opt-in, off by default; anti-cheat warning in UI | Not started |
| WM-16 | Lock cursor to window / monitor | Pro | `ClipCursor` re-applied on focus/display change | D | No | L | 3 | Cursor confined; released on unlock or exit | Not started |

## 9. Window snapping

| ID | Feature | DF | Implementation approach | API | Admin | Risk | Ph | Acceptance criteria | Status |
|---|---|---|---|---|---|---|---|---|---|
| SNP-01 | Snap to monitor edges | Free | Default: on-release adjust (`MOVESIZEEND`). Live snapping: opt-in in-process `WM_MOVING` hook | D / I | No | M | 5 | Edges aligned within 0 px when inside distance | Not started |
| SNP-02 | Snap to other window edges | Pro | Same + visible-window edge index | D / I | No | M | 5 | Same | Not started |
| SNP-03 | Sticky snapping / snap before release | Free | Live mode only (I), else documented as on-release | I | No | H | 11 | Opt-in hook works without crashing host apps on 20-app matrix | Not started |
| SNP-04 | Modifier key to bypass/enable snapping (Shift) and behaviour | Free | `GetAsyncKeyState` at move end/live | D | No | L | 5 | Modifier behaviour matches option | Not started |
| SNP-05 | Snap distance in pixels (DPI-aware) | Free | Logical px × monitor scale | D | No | L | 5 | Honoured on every DPI | Not started |
| SNP-06 | Per-application ignore | Free | Compat rules | D | No | L | 5 | Ignored apps never snapped | Not started |

## 10. Window position profiles

| ID | Feature | DF | Implementation approach | API | Admin | Risk | Ph | Acceptance criteria | Status |
|---|---|---|---|---|---|---|---|---|---|
| WPP-01 | Save positions, sizes, states (min/max) of all windows | Pro | `GetWindowPlacement` + identity (process path, class, title pattern, AUMID) | D | No | L | 6 | Round-trip restores AC-GEO for 20 windows | Not started |
| WPP-02 | Load/restore profile; ignore minimized option | Pro | Matching + `SetWindowPlacement` | D | No | M | 6 | Same | Not started |
| WPP-03 | Edit entries: match by process/class/text; auto-launch with arguments; X/Y/W/H; state | Pro | Profile editor | D | No | L | 6 | Each field honoured | Not started |
| WPP-04 | Load via tray, hotkey, title-bar button, trigger | Pro | Function registry | D | No | L | 6 | Each entry point works | Not started |
| WPP-05 | Save/restore window positions (quick, unnamed) functions | Pro | Implicit profile | D | No | L | 6 | Works | Not started |
| WPP-06 | Manage profiles (rename/delete/hotkey) | Pro | UI | D | No | L | 6 | Persisted | Not started |

## 11. Desktop wallpaper

| ID | Feature | DF | Implementation approach | API | Admin | Risk | Ph | Acceptance criteria | Status |
|---|---|---|---|---|---|---|---|---|---|
| WAL-01 | Per-monitor images; span all or selected monitors | Free | Compose per-monitor bitmaps; `IDesktopWallpaper::SetWallpaper` per monitor (span = slices) | D | No | M | 7 | Pixel-exact slices across mixed DPI/negative coords | Not started |
| WAL-02 | Local images, image URL with auto-refresh | Free | HTTP fetch with cache, interval | D | No | L | 7 | Refresh at interval; offline keeps last | Not started |
| WAL-03 | Sizing options (fill, fit, stretch, centre, tile, etc.) | Free | Our renderer | D | No | L | 7 | Each mode renders as expected | Not started |
| WAL-04 | Solid colours and gradients | Free | Renderer | D | No | L | 7 | Correct output | Not started |
| WAL-05 | Colour adjustments (colour modes) | Free | Renderer (grayscale, sepia, tint, brightness…) | D | No | L | 7 | Correct output | Not started |
| WAL-06 | Wallpaper profiles (create, save as, apply, rename, delete, defaults) | Pro | Profile store | D | No | L | 7 | Round-trip | Not started |
| WAL-07 | Fine-tune position, scaling, flip/mirror, blur, rotation | Pro | Renderer | D | No | L | 7 | Correct output | Not started |
| WAL-08 | Info overlay text with tags, font, placement | Pro | Renderer with tag substitution | D | No | L | 7 | Tags resolved | Not started |
| WAL-09 | Random images from local folder | Pro | Folder scan + shuffle | D | No | L | 7 | No repeats until exhausted | Not started |
| WAL-10 | Random images from online providers | Pro | Providers with free terms (Bing daily, Wikimedia POTD, NASA APOD; Unsplash with user key). No DF/WallpaperFusion services | D | No | M | 7 | Each provider fetches; respects provider ToS | Not started |
| WAL-11 | Slideshow with interval; next image; pause/resume | Pro | Timer (only while slideshow active) | D | No | L | 7 | Interval ±1 s | Not started |
| WAL-12 | Auto-fix wallpaper after display changes | Pro | Re-render on `WM_DISPLAYCHANGE`/DPI change | D | No | L | 7 | Correct after monitor add/remove/rotate | Not started |
| WAL-13 | Preview before applying, per monitor/split | Free | Settings UI | D | No | L | 7 | Preview matches result | Not started |
| WAL-14 | Animated / website wallpapers; pause animations; toggle website mouse/keyboard input | Pro (functions) | Render window behind desktop icons (WorkerW technique via Progman message 0x052C) | U/X | No | H | 7 | Works on 23H2–25H2; auto-disabled with notice if layout not found; pauses when covered or fullscreen | Not started |
| WAL-15 | "Allow app to manage wallpaper" master switch; toggle function; reload profile | Pro | Settings/functions | D | No | L | 7 | Switch off restores Windows wallpaper | Not started |
| WAL-16 | Monitor right-click menu in wallpaper window | Free | UI | D | No | L | 7 | Works | Not started |
| WAL-17 | Load/rate images from the vendor's own wallpaper service | Free | Proprietary third-party service, not reusable; replaced by WAL-10 providers plus local favourites/ratings | N/A | — | — | 7 | Local rating/favourites work | Not started |

## 12. Windows lock screen

| ID | Feature | DF | Implementation approach | API | Admin | Risk | Ph | Acceptance criteria | Status |
|---|---|---|---|---|---|---|---|---|---|
| LCK-01 | Change lock screen image | Pro | WinRT `LockScreen.SetImageFileAsync` | D | No | M | 7 | Image visible on Win+L; may be blocked by policy, which is detected and reported | Not started |
| LCK-02 | Local image, URL, online providers | Pro/Free | Same sources as wallpaper | D | No | L | 7 | Works | Not started |
| LCK-03 | 7 sizing options, solid colours, colour adjustments | Pro | Pre-render image to monitor resolution | D | No | L | 7 | Output correct | Not started |
| LCK-04 | Use desktop wallpaper as lock screen | Pro | Render primary-monitor wallpaper | D | No | L | 7 | Works | Not started |
| LCK-05 | Reset to Windows default | Pro | Restore saved original | D | No | L | 7 | Restored | Not started |
| LCK-06 | Logon-screen (no user signed in) image | Pro (implied) | HKLM policy / system image; Enterprise/Education constraints | D | Yes | M | 15 | Works with admin; documented edition limits | Not started |

## 13. Screen savers

| ID | Feature | DF | Implementation approach | API | Admin | Risk | Ph | Acceptance criteria | Status |
|---|---|---|---|---|---|---|---|---|---|
| SSV-01 | Different screen saver per monitor | Pro | Our host `.scr` registered as the user's screen saver; hosts each `.scr` in `/p <hwnd>` preview windows sized per monitor | D | No | M | 14 | Each monitor shows its saver; input dismisses all | Not started |
| SSV-02 | Span one screen saver across all monitors | Pro | Host window spanning virtual screen | D | No | M | 14 | Spans with no gaps | Not started |
| SSV-03 | Password on resume, timeout | Pro | `SystemParametersInfo` / HKCU Control Panel\Desktop | D | No | L | 14 | Lock on resume when set | Not started |
| SSV-04 | Built-in savers (black hole, bouncing logo, fading logo, photos, shapes, sine waves equivalents) | Pro | Original Direct2D implementations, low GPU | D | No | L | 14 | ≤5 % GPU on integrated graphics | Not started |
| SSV-05 | Screen saver on the lock screen (no user logged in) | Free | HKU\.DEFAULT settings | D | Yes | M | 15 | Works with admin | Not started |
| SSV-06 | Preview, browse local savers, settings dialogs | Pro | Launch `.scr /c` and `/p` | D | No | L | 14 | Works | Not started |
| SSV-07 | Enable/disable/start screen saver functions | Free/Pro | `SPI_SETSCREENSAVEACTIVE`, `WM_SYSCOMMAND SC_SCREENSAVE` | D | No | L | 3 | Works | Not started |
| SSV-08 | Per-split screen savers | Pro | Split model | D | No | M | 14 | Works | Not started |

## 14. Desktop icon profiles

| ID | Feature | DF | Implementation approach | API | Admin | Risk | Ph | Acceptance criteria | Status |
|---|---|---|---|---|---|---|---|---|---|
| DIP-01 | Save desktop icon layout | Pro | Desktop `IFolderView` via `IShellWindows::FindWindowSW(SWC_DESKTOP)`; `GetItemPosition` | D | No | M | 6 | Captures all icons | Not started |
| DIP-02 | Restore layout (incl. after monitor changes) | Pro | `SelectAndPositionItems`; requires auto-arrange off (detected and reported) | D | No | M | 6 | 100 % icons at saved positions (±1 grid) | Not started |
| DIP-03 | Overwrite/rename/delete; load via tray, hotkey, title-bar button, trigger | Pro | Profile store + functions | D | No | L | 6 | Works | Not started |

## 15. Title-bar buttons

| ID | Feature | DF | Implementation approach | API | Admin | Risk | Ph | Acceptance criteria | Status |
|---|---|---|---|---|---|---|---|---|---|
| TTB-01 | Extra title-bar buttons that run any function | Free (limited) / Pro | Default: out-of-process overlay buttons positioned left of `DWMWA_CAPTION_BUTTON_BOUNDS`; tracks via location events. Opt-in: hook DLL drawing in non-client area | D / I | No | H | 11 | Buttons aligned on 20-app matrix (standard frames) within 2 px; custom-frame apps via per-app offsets | Not started |
| TTB-02 | Custom images/backgrounds; Windows-style backgrounds | Free | Overlay rendering | D | No | L | 11 | Matches theme | Not started |
| TTB-03 | Unlimited buttons; buttons for custom functions; grouping with separators; spacing; condense mode | Pro | Layout | D | No | L | 11 | Each option works | Not started |
| TTB-04 | Drag to reorder | Pro | Settings UI | D | No | L | 11 | Persisted | Not started |
| TTB-05 | Per-app offsets (normal/maximized), exclude app, pause all while an app runs | Free (compat) | Compat rules | D | No | L | 11 | Honoured | Not started |
| TTB-06 | Title-bar button context menu runs functions | Pro | Overlay right-click | D | No | L | 11 | Works | Not started |
| TTB-07 | Toggle title-bar buttons function | Free | Function | D | No | L | 11 | Works | Not started |

## 16. Functions & hotkeys

Function engine (FUN-00) is Phase 3. Every function below must meet AC-GEO (when geometric) and AC-LAT, and be invokable from hotkey, tray menu, title-bar button, trigger, script and remote.

| ID | Function | DF | Implementation | API | Ph |
|---|---|---|---|---|---|
| FUN-00 | Function registry + hotkey editor (Shift/Ctrl/Alt/Win + key; conflicts reported) | Free | `RegisterHotKey`; LL keyboard hook only for combos it can't register | D | 3 |
| FUN-01 | Minimize all except current (all monitors / current monitor) | Pro | `ShowWindowAsync` | D | 3 |
| FUN-02 | Move all windows to current monitor | Pro | Placement engine | D | 3 |
| FUN-03 | Move to corner (TL/TR/BL/BR) and size 50 % | Pro | Work-area math | D | 3 |
| FUN-04 | Move to centre; centre and size 75 % | Pro | Same | D | 3 |
| FUN-05 | Move to current/next/previous/primary monitor (plain, + maximize, + minimize, + size proportionally) | Pro | Placement engine | D | 3 |
| FUN-06 | Move to different monitor (monitor selector UI) | Pro | Overlay selector | D | 3 |
| FUN-07 | Size and move to left/right/top/bottom side | Pro | Work-area math | D | 3 |
| FUN-08 | Span across all monitors (force / toggle) | Pro | Virtual screen rect; restore saved rect | D | 3 |
| FUN-09 | Maximize / minimize / restore window | Free | `ShowWindow` | D | 3 |
| FUN-10 | Minimize to tray; rollup (title bar/icon/hat); always on top; transparency; send to back; highlight | Free/Pro | WM-09..14 | D | 3 |
| FUN-11 | Prevent window deactivation | Pro | WM-15 (I, opt-in) | I | 11 |
| FUN-12 | Save / restore window positions | Pro | WPP-05 | D | 6 |
| FUN-13 | Toggle monitor fading | Pro | FAD | D | 8 |
| FUN-14 | Wallpaper: next slideshow image, load profile, pause animations, pause slideshow, reload profile, toggle feature, toggle website input | Free/Pro | WAL | D/U | 7 |
| FUN-15 | Load monitor profile; next/previous profile | Pro | MON | D | 4 |
| FUN-16 | Audio: next/previous default playback, playback-communications, recording, recording-communications device | Free | `IMMDeviceEnumerator` (D) + `IPolicyConfig` (U) to set default | U | 4 |
| FUN-17 | Load window position profile / desktop icon profile | Pro | WPP/DIP | D | 6 |
| FUN-18 | Mouse: lock to window / monitor; move to centre of active window, current monitor, monitor #X, primary, next/previous, different monitor (selector), specified location | Pro | `ClipCursor`, `SetCursorPos` (DPI-correct physical coords) | D | 3 |
| FUN-19 | Mirroring: monitor, monitor with splits, selected area, window (each with/without border) | Pro | Windows.Graphics.Capture into our window (GPU only while active); DWM thumbnail for windows | D | 8 |
| FUN-20 | Open settings/wallpaper/monitor configuration windows | Free | IPC to settings app | D | 3 |
| FUN-21 | Toggle hotkeys, taskbars, title-bar buttons, triggers, window snapping | Free | Module toggles | D | 3 |
| FUN-22 | Launch application | Pro | `ShellExecuteEx` + `SEE_MASK_HMONITOR` | D | 3 |
| FUN-23 | Lock desktop; start/enable/disable screen saver | Free/Pro | `LockWorkStation`; SSV-07 | D | 3 |
| FUN-24 | Maximize window ignoring monitor splits | Pro | SPL-09 | D | 12 |
| FUN-25 | Custom functions (user-defined move/size with %, px, anchors, monitor target) | Pro | Parameterized function type | D | 3 |
| FUN-26 | Send Store (Metro) apps to desktop | Pro | Windows 8 only | N/A | — (not applicable to Win11) |

## 17. Scripted functions

| ID | Feature | DF | Implementation approach | API | Admin | Risk | Ph | Acceptance criteria | Status |
|---|---|---|---|---|---|---|---|---|---|
| SCR-01 | Scripted functions in C# | Pro | Roslyn compile in on-demand `Tessera.ScriptHost` process; our own documented API | D | No | M | 9 | Sample scripts compile and run; host exits when idle (0 MB idle cost) | Not started |
| SCR-02 | Scripted functions in VB.NET | Pro | Roslyn VB compiler | D | No | M | 9 | Same | Not started |
| SCR-03 | Code editor with compile check | Pro | Editor control with diagnostics | D | No | L | 9 | Errors shown with line numbers | Not started |
| SCR-04 | Import/download scripts from a repository | Pro | Our own GitHub-hosted community repo; scripts shown and confirmed before saving | D | No | M | 9 | Import requires explicit review | Not started |
| SCR-05 | Run scripts from hotkeys, title-bar buttons, triggers, remote | Pro | Function registry | D | No | L | 9 | Works | Not started |

## 18. Triggers

| ID | Feature | DF | Implementation approach | API | Admin | Risk | Ph | Acceptance criteria | Status |
|---|---|---|---|---|---|---|---|---|---|
| TRG-01 | Events: window created, focused, minimized, maximized, restored, destroyed | Pro | Shared WinEvent hub | D | No | L | 9 | Fires within 100 ms, once per event | Not started |
| TRG-02 | Events: app starts/exits | Pro | Lifecycle | D | No | L | 9 | Works | Not started |
| TRG-03 | Event: monitor profile changed | Pro | MON | D | No | L | 9 | Works | Not started |
| TRG-04 | Event: system idle (N min) | Pro | `GetLastInputInfo` on a coarse timer that runs only while such a trigger exists | D | No | L | 9 | ±5 s accuracy; AC-IDLE | Not started |
| TRG-05 | Event: wake from sleep | Pro | `WM_POWERBROADCAST` / `RegisterSuspendResumeNotification` | D | No | L | 9 | Works | Not started |
| TRG-06 | Events: desktop locked/unlocked | Pro | `WTSRegisterSessionNotification` | D | No | L | 9 | Works | Not started |
| TRG-07 | Events: process created/ended | Pro | Non-admin: window-based detection + low-frequency process snapshot only while such a trigger exists. Admin option: ETW kernel-process provider for windowless processes | D | Opt | M | 9 | Windowed processes detected within 1 s; windowless within the snapshot interval; documented | Not started |
| TRG-08 | Event: timer interval | Pro | Waitable timer | D | No | L | 9 | ±1 s | Not started |
| TRG-09 | Filters: process filename, command line, window text, window class, monitor profile | Pro | Command line via `NtQueryInformationProcess(ProcessCommandLineInformation)` (same-user) | D/U | No | M | 9 | Each filter matches correctly | Not started |
| TRG-10 | Actions: wait, move to selected monitor, move to cursor monitor, move/size to location, maximize, minimize, centre, span, show notification, run function, run script | Pro | Function registry | D | No | L | 9 | Each action works; ordered execution | Not started |
| TRG-11 | Additional actions not visible in audit (gap G1) | Pro | To be audited | — | — | — | 9 | Audit closed | Not started |
| TRG-12 | Multiple ordered actions; enabled/disabled colour coding | Pro | UI | D | No | L | 9 | Works | Not started |

## 19. Monitor fading

| ID | Feature | DF | Implementation approach | API | Admin | Risk | Ph | Acceptance criteria | Status |
|---|---|---|---|---|---|---|---|---|---|
| FAD-01 | Modes: all, non-primary, non-current, everything except current window, specific monitors | Pro | Click-through layered topmost windows (`WS_EX_LAYERED|TRANSPARENT|NOACTIVATE`); "except current window" = overlay placed directly below foreground window in z-order | D | No | M | 8 | Correct regions faded; no input blocked | Not started |
| FAD-02 | Opacity 1–100 %, tint colour | Pro | Layered alpha | D | No | L | 8 | Matches | Not started |
| FAD-03 | Exclude fullscreen windows | Pro | Fullscreen guard | D | No | L | 8 | AC-FS | Not started |
| FAD-04 | Toggle by hotkey or title-bar button | Pro | Function | D | No | L | 8 | Works | Not started |
| FAD-05 | Per split | Pro | Split model | D | No | L | 12 | Works | Not started |

## 20. Mouse management

| ID | Feature | DF | Implementation approach | API | Admin | Risk | Ph | Acceptance criteria | Status |
|---|---|---|---|---|---|---|---|---|---|
| MOU-01 | Scroll window under cursor without focusing it | Free | Native Win11 setting covers most apps; our LL-hook redirect for apps that don't, with per-app alternate method | D | No | M | 5 | Works on 20 apps; no double scrolling | Not started |
| MOU-02 | Wrap cursor at left/right and (separately) top/bottom edges; only when >1 monitor | Pro | LL mouse hook (enabled only when option on) + `SetCursorPos` | D | No | M | 5 | Wraps with ≤1 px error; AC-FS | Not started |
| MOU-03 | Prevent snagging on unaligned edges (L/R, T/B separately) | Pro | Same hook; project onto adjacent monitor edge | D | No | M | 5 | No snag on mixed-resolution rig | Not started |
| MOU-04 | Prevent cursor sticking in corners | Pro | Same hook (Win11 also has "ease cursor movement between displays") | D | No | M | 5 | No corner stick | Not started |
| MOU-05 | Ignore wrapping/sticking/snagging for fullscreen windows | Pro | Fullscreen guard | D | No | L | 5 | AC-FS | Not started |

## 21. Alt+Tab handler

| ID | Feature | DF | Implementation approach | API | Admin | Risk | Ph | Acceptance criteria | Status |
|---|---|---|---|---|---|---|---|---|---|
| ALT-01 | Show on primary only / current monitor / all monitors | Pro | LL keyboard hook intercepts Alt+Tab only while enabled; own switcher | D | No | M | 13 | Appears within 100 ms; falls back to native if hook unavailable (elevated foreground) | Not started |
| ALT-02 | All windows vs current-monitor windows | Pro | Filter | D | No | L | 13 | Correct lists | Not started |
| ALT-03 | Window text, icons, close button, Desktop entry | Pro | UI options | D | No | L | 13 | Each works | Not started |
| ALT-04 | Thumbnail width/height | Pro | `DwmRegisterThumbnail` | D | No | L | 13 | Sizes honoured | Not started |
| ALT-05 | Disable handler (native Alt+Tab) | Pro | Unhook | D | No | L | 13 | Native restored | Not started |

## 22. Windows behaviour overrides & tweaks

| ID | Feature | DF | Implementation approach | API | Admin | Risk | Ph | Acceptance criteria | Status |
|---|---|---|---|---|---|---|---|---|---|
| OVR-01 | Win11: classic Explorer context menus | Free | HKCU CLSID `{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}\InprocServer32` empty default; Explorer restart prompt | U | No | M | 15 | Classic menu after restart; revert works | Not started |
| OVR-02 | Win11: hide lock screen | Free | HKLM `NoLockScreen` policy | D | Yes | M | 15 | Lock screen skipped; revert works | Not started |
| OVR-03 | Win10: Win+X menu at mouse cursor | Pro | Win10 only | N/A | — | — | — | Not applicable to Win11 (recorded) | N/A |
| OVR-04 | Win10: lock screen monitor sleep timeout | Free | Power setting `VIDEOCONLOCK` (unhiding attribute needs admin) | D | Yes | L | 15 | Also applies on Win11; works with admin | Not started |
| OVR-05 | Win10: application window border size | Free | HKCU `WindowMetrics\PaddedBorderWidth` | U | No | M | 15 | Effect verified on Win11 or marked N/A | Not started |
| OVR-06 | Alt+Tab styling | Pro | = ALT | D | No | L | 13 | — | Not started |

## 23. Remote control

| ID | Feature | DF | Implementation approach | API | Admin | Risk | Ph | Acceptance criteria | Status |
|---|---|---|---|---|---|---|---|---|---|
| REM-01 | Control from phone/tablet: list and run functions, change wallpaper, toggle monitors, move windows | Pro | LAN HTTPS + WebSocket server in an opt-in module; installable web app (PWA) client | D | Opt (firewall rule) | M | 16 | All functions runnable from iOS and Android browsers | Not started |
| REM-02 | Security code pairing | Pro | One-time code → per-device key; TLS with self-signed cert pinned at pairing | D | No | M | 16 | Unpaired device rejected 100 % | Not started |
| REM-03 | Access log | Pro | Log store + UI | D | No | L | 16 | Every request logged | Not started |
| REM-04 | Enable switches (two checkboxes in DF) | Pro | Master switch + "allow new pairings" | D | No | L | 16 | Off = port closed | Not started |
| REM-05 | Manual connection entry, troubleshooting | Pro | IP:port + QR code | D | No | L | 16 | Works | Not started |
| REM-06 | Windows client | Pro | Same PWA in Edge | D | No | L | 16 | Works | Not started |
| REM-07 | Native iOS/Android/Wear OS apps | Pro | **Parity gap**: PWA replaces native phone apps; watch app deferred (post-1.0) | — | — | — | post-1.0 | Gap documented | Not started |

## 24. Audio devices

| ID | Feature | DF | Implementation approach | API | Admin | Risk | Ph | Acceptance criteria | Status |
|---|---|---|---|---|---|---|---|---|---|
| AUD-01 | Tray menu speaker/microphone switching | Free | Enumerate `IMMDeviceEnumerator`; set default `IPolicyConfig` | U | No | M | 4 | Default changes for all roles | Not started |
| AUD-02 | Next/previous device functions (FUN-16) | Free | Same | U | No | M | 4 | Works | Not started |
| AUD-03 | Audio devices linked to monitor profiles | Pro | MON-09 | U | No | M | 7 | Works | Not started |

## 25. General, administration & platform

| ID | Feature | DF | Implementation approach | API | Admin | Risk | Ph | Acceptance criteria | Status |
|---|---|---|---|---|---|---|---|---|---|
| GEN-01 | Tray icon & menu (wallpaper, monitor config, profiles, screen saver, audio, Task Manager, settings, about, help, exit) | Free | Core `Shell_NotifyIcon` + Win32 menu | D | No | L | 1 (base) / grows | Every item works | Implemented (untested) |
| GEN-02 | Start at login | Free | HKCU `Run` value | D | No | L | 1 | Starts after sign-in; no admin | Implemented (untested) |
| GEN-03 | Backup/restore/transfer settings | Free | Zip of JSON settings + profiles | D | No | L | 1 (backup) / 3 (UI) | Round-trip identical | Partial (untested): automatic backups + restore defaults; export/import UI Phase 3 |
| GEN-04 | Automatic configuration backups | Brief | Rolling 10 backups on change, atomic writes | D | No | L | 1 | Corrupt file auto-recovered from backup | Implemented (untested) |
| GEN-05 | Desktop context menu entries | Free | HKCU `DesktopBackground\Shell` static verbs (no shell extension DLL) | D | No | L | 3 | Entries appear (classic menu / "Show more options") | Not started |
| GEN-06 | Update notifications (stable/beta) | Free | GitHub Releases API check, opt-out | D | No | L | 17 | Notifies within 24 h of release | Not started |
| GEN-07 | One-click update install | Pro | Per-user installer download + signature check + relaunch | D | No | M | 17 | Updates without admin | Not started |
| GEN-08 | Languages built-in/downloadable; translator info | Free | resx localisation; community language packs | D | No | L | 17 | Language switch without reinstall | Not started |
| GEN-09 | Silent installer options | Pro | Per-user and per-machine installers with `/quiet`; winget manifest | D | Opt | L | 17 | Silent install/uninstall exit code 0 | Partial (untested): per-user silent install/uninstall; per-machine/winget Phase 17 |
| GEN-10 | ADMX/ADML templates for Group Policy | Pro | Policies in `HKLM/HKCU\Software\Policies\Tessera` override settings | D | No (read) | L | 17 | Policy values enforced and shown as locked | Not started |
| GEN-11 | Compatibility per application (feature toggles; always/never fullscreen; process icon; title-bar offsets; alternate scroll; exclude from hooks; pause title-bar buttons while running) | Free | Rule engine shared by all modules | D | No | L | 1 (engine) / grows | Each rule honoured by each module | Implemented (untested): rule engine + launch-placement exclusions |
| GEN-12 | Troubleshooting: logs open/clear/export, log level, diagnostic info, copy info | Free | Rolling file logs; diagnostics bundle | D | No | L | 1 | Export produces bundle with monitor topology | Implemented (untested) |
| GEN-13 | Internet connection (proxy) settings | Free | System/none/custom proxy for our HTTP client | D | No | L | 7 | Works through proxy | Not started |
| GEN-14 | Advanced settings editor (hidden settings, modified-only filter, restore defaults) | Free | Generic settings grid | D | No | L | 3 | Edits persist | Not started |
| GEN-15 | Select-application picker (running apps, browse, drag-to-select target) | Free | Window-under-cursor picker | D | No | L | 1 | Picks correct process | Implemented (untested): running-apps list; drag-to-select later |
| GEN-16 | Support request | Free | Replaced by "Create GitHub issue" with diagnostics bundle (no account in app) | D | No | L | 17 | Opens prefilled issue | Not started |
| GEN-17 | License keys, trials, accounts, paid tiers, site/enterprise keys | Pro | **N/A by design**: free, no accounts | N/A | — | — | — | — | N/A |
| GEN-18 | Crash recovery | Brief | `RegisterApplicationRestart` + recovery journal (hidden windows, hidden native taskbars, clipped cursor, tray relay) restored on next start | D | No | L | 1 | After forced kill: restarts and restores all journaled state | Implemented (untested) |
| GEN-19 | Clean uninstall | Brief | Removes Run key, context-menu verbs, screen-saver registration, policy-free settings; optional keep-settings | D | No | L | 1 (basic) / 17 | Registry/AppData diff clean after uninstall | Implemented (untested): per-user uninstaller; hardening Phase 17 |
| GEN-20 | Low resource use | Brief | See architecture §Performance budget | D | No | M | every | Core idle: <0.1 % CPU avg / 10 min, <40 MB private bytes, 0 GPU | Implemented (untested) |
| GEN-21 | No interference with games/anti-cheat | Brief | No injection by default; fullscreen guard suspends overlays/hooks | D | No | M | every | Test with 3 anti-cheat titles (owner's library): no warnings, no FPS delta >1 % | Not started |
| GEN-22 | Our own settings window (modern Win11 style) | Brief | WPF .NET 10 Fluent theme, on-demand process | D | No | L | 1 | Opens <1 s; closes fully (process exits) | Implemented (untested) |
