# 01 — Documentation audit

Audit date: 2026-12-04. Target OS: Windows 11 (23H2 / 24H2 / 25H2).

## Sources reviewed

| Source | URL | Coverage obtained |
|---|---|---|
| Compare (Free vs Pro) | https://www.displayfusion.com/Compare/ | Full page, read in two parts |
| Features index | https://www.displayfusion.com/Features/ | Full |
| Help (all settings windows) | https://www.displayfusion.com/Help/ | Full page, read in two parts |
| Beginner's Guide | https://www.displayfusion.com/HelpGuide/DisplayFusionBeginnersGuide/ | Full |
| Feature: Multi-Monitor Taskbars | /Features/Taskbar/ | Full |
| Feature: Functions | /Features/Functions/ | Full (all 11 categories of built-in functions) |
| Feature: Window Management | /Features/WindowManagement/ | Full |
| Feature: Mouse Management | /Features/MouseManagement/ | Full |
| Feature: Windows 11 tweaks | /Features/Windows11/ | Full |
| Feature: Remote Control | /Features/RemoteControl/ | Full (the page gives no pairing or network detail) |

Supporting technical sources:
- Microsoft .NET support policy: .NET 10 LTS is supported to 2028-11-14, and .NET 8 ended on 2026-11-10.
- Microsoft Q&A, 2026: Windows 11 shows notification-area icons only on the primary taskbar, with no setting to change it.
- The open-source ManagedShell project (cairoshell), used as a reference for the published technique of mirroring tray icons alongside Explorer. Only the technique is used, never the code; see ADR-0004.

## Method

1. Each page was read in full. Long pages were read in parts so nothing was cut off.
2. Every distinct capability was turned into one row of the [parity matrix](02-feature-parity-matrix.md). This includes every Compare row, every settings checkbox in Help, and every built-in function.
3. Each row was classified by implementation mechanism and API status: documented, undocumented, Explorer-internal or in-process hook. Each was also checked for whether it needs admin rights.
4. Where DisplayFusion lists Windows 10-only or legacy features, they are **kept in the matrix** and marked *Not applicable to Win11*, not dropped silently.

## Coverage gaps and follow-ups

| # | Gap | Follow-up |
|---|---|---|
| G1 | The Compare page's trigger *actions* list had its heading cut off; the visible actions are recorded. The individual "Triggers" feature page was not read separately. | Read /Features/Triggers/ and the Help "Edit Trigger" section at the start of Phase 9, and add any missing actions. |
| G2 | Per-feature pages for Wallpaper, Monitor Config, Splitting, Screen Savers, Lock Screen, Fading, Snapping, Alt+Tab, Window Position Profiles, Desktop Icon Profiles and Administration were covered through the Compare, Help and Guide pages, not read on their own. | Re-read each page at the start of its phase. Any new item is added to the matrix in that phase's first commit. |
| G3 | DisplayFusion's scripting API surface is not publicly specified in the pages reviewed. | We design our own scripting API (ADR-0001 notes). Parity is measured by *capability*, not API names. |
| G4 | Remote-control protocol and pairing are not described publicly. | We design our own LAN protocol and companion web app. Native watch apps are a parity gap (see matrix REM-07). |
| G5 | The built-in screen savers are named but not specified. | Original designs with equivalent concepts; no reuse of assets. |

## Feature categories found (summary)

Monitor-specific launching; multi-monitor taskbars; system tray; independent taskbar configuration; taskbar shortcuts; previews and Aero Peek; jump lists; monitor configuration and profiles; monitor splitting and padding; window management; window snapping; window position profiles; desktop wallpaper and profiles; Windows lock screen; screen savers; desktop icon profiles; title-bar buttons; functions (11 categories); hotkeys; custom functions; scripted functions (C#/VB); triggers (events, filters, actions); monitor fading; mouse management; Alt+Tab handler; mirroring; audio-device switching; Windows 10/11 tweaks; remote control; compatibility (per-application) settings; tray menu; desktop context menu; languages; administration (silent install, ADMX); updates; backup/restore; troubleshooting/logging; advanced settings; proxy settings.

Commercial items (license keys, accounts, paid tiers, support portal) are recorded as **N/A by design**: the brief requires that the software be free, with no accounts.
