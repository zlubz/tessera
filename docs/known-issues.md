# Known issues & limitations

Expected limitations from research, plus anything found in testing. Each is confirmed or removed when its phase is tested. Phase 1 is implemented but **not yet verified**.

| ID | Area | Limitation | Why | Mitigation / alternative | Matrix |
|---|---|---|---|---|---|
| KI-01 | Placement | Windows of elevated apps can't be moved by a standard-user process | Windows UIPI | Optional elevated helper (Phase 17) | LAU-12 |
| KI-02 | Placement | Apps that reposition themselves seconds after showing may land back on the old monitor | App behaviour | Per-app "delayed re-assert" rule | LAU-06 |
| KI-03 | Placement | A launch with no foreground change (global hotkey of another app) uses the cursor monitor | No interaction signal | Cursor fallback by design | LAU-02 |
| KI-04 | Tray | Icons of apps that ignore `TaskbarCreated` appear on secondaries only after that app restarts | App behaviour | Listed per app after the Phase 2 spike | TRY-02 |
| KI-05 | Tray | Relay depends on undocumented tray lookup order; a future Windows build could break it | Undocumented | Startup self-test disables it safely | TRY-01 |
| KI-06 | Tray | Network/volume/battery flyouts may open on the primary monitor | Shell flyouts not monitor-addressable | Buttons provided; limitation documented | TRY-11 |
| KI-07 | Tray | Elevated tray apps can't be clicked from the strip | UIPI | Elevated helper | TRY-12 |
| KI-08 | Tray | Conflicts with other shell tools that also take over the tray (RetroBar, StartAllBack, ExplorerPatcher, etc.) | Same technique / Explorer mods | Detect and step aside with notice | TRY-01 |
| KI-09 | Taskbar | Other apps' taskbar progress bars can't be read | No public API | UIA read from native taskbar (if feasible) or gap | TBR-16 |
| KI-10 | Taskbar | Aero Peek and jump-list tasks use undocumented APIs/formats | Undocumented | Fallbacks listed in feasibility §4 | PRV-03/05 |
| KI-11 | Snapping | Default snapping happens on release, not live | Live snapping requires injection | Opt-in hook mode (Phase 11) | SNP-01/03 |
| KI-12 | Splits | Default maximize-into-split resizes after maximize (possible brief flicker; window not in maximized state) | True behaviour requires injection | Opt-in hook mode | SPL-02 |
| KI-13 | Splits | Fullscreen games/videos can't be constrained to a split | Same as DisplayFusion | None | SPL-08 |
| KI-14 | Title bar | Buttons on custom-drawn title bars (Chrome, VS Code, Office, packaged apps) need per-app offsets | No standard caption metrics | Offsets + opt-in hook mode | TTB-01 |
| KI-15 | Remote | No native phone/watch apps; installable web app instead | Scope; no store accounts | PWA; native apps post-1.0 | REM-07 |
| KI-16 | Remote | First-time firewall rule needs admin consent | Windows Firewall | Helper verb | REM-01 |
| KI-17 | Triggers | Windowless process start/stop is detected with a delay unless the admin ETW option is on | No non-admin process event API | Low-frequency snapshot only while used | TRG-07 |
| KI-18 | Audio | Default-device switching uses an undocumented COM interface | No public API | Capability probe; Sound settings fallback | AUD-01 |
| KI-19 | Lock screen | Changing the lock screen can be blocked by policy/edition; logon-screen image needs admin | Windows policy | Detect and report | LCK-01/06 |
| KI-20 | Win10 items | Win+X-at-cursor and "Store apps to desktop" are not applicable to Windows 11 | OS differences | Recorded as N/A | OVR-03, FUN-26 |
| KI-21 | Placement | A window that an already-running app shows for the first time after Tessera started (e.g. an app restored from its tray icon after being hidden since launch) is treated as newly opened, so it opens on the monitor you clicked from | No Windows API reports a window's creation time; tracking every window creation would cost CPU in games | Per-app exclusion; option "Place new windows of apps that are already running" | LAU-06 |
| KI-22 | Install | The installer is ~61 MB because the Settings window carries its own .NET runtime (so users need nothing else installed) | Self-contained WPF | Background app itself stays small (Native AOT); a smaller Settings build is possible later if a shared runtime is acceptable | GEN-09 |
| KI-23 | Build | Only x64 builds are produced so far | CI scope | ARM64 build added in Phase 17 | — |
| KI-24 | Tray menu | Dark-mode tray menu uses undocumented uxtheme entry points | No public API for dark Win32 menus | Guarded; falls back to light menus | GEN-01 |
| KI-25 | Placement | Windows that open with no keyboard or mouse input in the 5 s before them are treated as automatic and left where the app put them. A launch triggered by a timer or a voice assistant is not placed | Distinguishes user launches from updaters, reminders and autostart | By design; adjustable in a later phase if needed | LAU-01 |
| KI-26 | Recovery | Windows only restarts Tessera automatically after a crash if it had been running for at least 60 seconds | Windows Error Reporting rule | Start it from the Start menu; the crash is still recorded and recovered | GEN-18 |
| KI-27 | CI | Windows did not restart Tessera automatically after the simulated crash on the GitHub runner (Windows Error Reporting may be disabled there); the crash itself is detected and recovered | Runner configuration | Checked on real hardware in checklist step 55 | GEN-18 |

