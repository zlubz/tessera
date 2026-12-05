# Phase 1 — manual testing checklist

**Build under test:** the `Tessera-0.1.0-phase1.N` artifact from GitHub Actions (download it from the run's **Artifacts** section).
It contains `TesseraSetup-….exe`, a portable zip, and `TesseraTestApp.exe` (test tool only, not installed).

**How to report:** copy this file, mark each item ✅ / ❌ / ➖ (not applicable), and add a note for every ❌.
For any ❌, attach a diagnostics report (tray icon → *Create diagnostics report*, or Settings → Diagnostics → *Save report ZIP*).
Set **Settings → Diagnostics → Log detail → Detailed (for testing)** before testing, so every placement decision is logged.

Notation: **M1** = primary monitor, **M2** = secondary monitor.

---

## A. Install, first run, diagnostics

1. Run `TesseraSetup-….exe`. **Expect:** no administrator (UAC) prompt; a "Install Tessera" dialog with a *Start Tessera automatically* checkbox (checked).
2. Click **Install**. **Expect:** a short progress dialog, then "Tessera is installed and running".
3. **Expect:** the Tessera tray icon (four tiles) appears in the notification area (it may be under ^). Its colour matches your taskbar theme.
4. Hover the tray icon. **Expect:** tooltip "Tessera — running".
5. Left-click the tray icon. **Expect:** the Tessera settings window opens in under 1 s, in the Windows 11 style, matching your light/dark theme.
6. Settings → **Diagnostics**. **Expect:** your Windows version/build, every monitor (resolution, refresh rate, scale %, orientation, position, primary marker), display topology and taskbar settings are shown correctly. Copy it into your report (this replaces manual system information).
7. Start menu → type "Tessera". **Expect:** a Tessera shortcut that opens Settings.
8. Windows Settings → Apps → Installed apps. **Expect:** Tessera listed with its version and publisher "Tessera contributors".

## B. Launch placement — taskbar, Start, desktop, Explorer

For each app in the app matrix (section H), first **close it while it is on M1** so it "remembers" M1. Then:

9. Launch it from the **taskbar on M2** (pinned icon). **Expect:** it opens on M2.
10. Launch it from **Start opened on M2** (click the Start button on M2's taskbar). **Expect:** M2.
11. Launch it from **Windows Search on M2**. **Expect:** M2.
12. Launch it from a **desktop shortcut on M2** (double-click). **Expect:** M2.
13. Open a document of that app from a **File Explorer window on M2**. **Expect:** M2.
14. **Win+R** while working on M2, type the app's name. **Expect:** M2.
15. For 5 apps, repeat 9–10 the other way round (closed on M2, launched from M1). **Expect:** M1.

## C. Browsers, single-instance apps and remembered positions

16. With your browser already open on M1, right-click its taskbar icon on **M2** → *New window*. **Expect:** the new window opens on M2; the existing window on M1 does **not** move.
17. With the browser open on M1, click a link in an app on **M2** (e.g. Discord) when the browser has no window open. **Expect:** the browser window opens on M2.
18. `TesseraTestApp.exe --name r1 --mode restore`: move it to M1, close it. Launch it again from a shortcut on M2. **Expect:** opens on M2 (even though it restores its saved position).
19. `TesseraTestApp.exe --name r2 --mode laterestore`: close on M1, launch from M2. **Expect:** it appears, jumps back toward M1 after ~0.4 s, then Tessera corrects it to M2 once (log line "re-asserted").
20. `TesseraTestApp.exe --single`: open one on M1. Launch the same command again from M2. **Expect:** the new window opens on M2; the first window stays on M1.
21. Slow start: `TesseraTestApp.exe --delay 8000`, launched from M2; **immediately move the mouse to M1** and click something there. **Expect:** opens on M2.
22. A real slow app (Steam, Office, a game launcher): launch from M2 and immediately work on M1. **Expect:** opens on M2.

## D. Existing windows are never moved

23. Click the taskbar button of an app that is already open on M1, using M2's taskbar. **Expect:** it activates where it is; it does **not** move.
24. Restore a minimized app from M2's taskbar. **Expect:** it restores where it was; it does not move.
25. Alt+Tab, Win+Tab and Snap layouts between apps. **Expect:** nothing is moved.
26. Open dialogs in an app on M1 (Save As, Properties, Settings) while your mouse is on M2. **Expect:** dialogs open with their app on M1.
27. `TesseraTestApp.exe --dialog` on M1. **Expect:** after 2 s an owned dialog appears next to its window on M1 (not moved).
28. An app hidden to the tray (e.g. Discord minimized to tray, started before Tessera): reopen it from the tray on M1 → note where it opens. (Expected: where you clicked — report what you see; this is the documented "re-shown hidden window" behaviour.)
29. Turn a monitor off/on or sleep/wake the PC. **Expect:** Tessera does not move any existing windows.
30. Leave Tessera running during 1 hour of normal use. **Expect:** no window you didn't just launch ever moves.

## E. States, sizes and mixed displays

31. An app last closed **maximized** on M1, launched from M2. **Expect:** opens maximized on M2, filling M2's work area, not covering M2's taskbar.
32. Mixed scaling (if your monitors use different scale %): `TesseraTestApp.exe --name d1 --dpi pmv2`, `--name d2 --dpi system`, `--name d3 --dpi unaware`, each closed on M1 and launched from M2. **Expect:** sensible size on M2, fully on screen, none oversized.
33. A window larger than M2 (resize it on the larger monitor, close, relaunch from the smaller one). **Expect:** shrunk to fit; fully visible.
34. Portrait monitor (if any). **Expect:** windows fully visible.
35. Different refresh rates. **Expect:** no flicker, no mode change on any monitor when windows are placed.
36. A shortcut set to **Run: Minimized**, launched from M2. **Expect:** stays minimized; when restored it appears on M2.
37. Settings → Launch placement → **Centre the window**. Launch a test app from M2. **Expect:** centred on M2.

## F. Modes, toggles and exclusions

38. Mode **The monitor the mouse pointer is on**: launch from M2's taskbar with the mouse moved to M1 before the window appears. **Expect:** follows the mouse.
39. Mode **Only apps launched from Start or Search**: taskbar launch on M2 → not moved; Start launch on M2 → M2.
40. Turn **Open apps on the monitor they were launched from** off (tray menu). **Expect:** nothing is moved; the tray checkmark matches Settings.
41. **Pause Tessera** from the tray. **Expect:** tray icon changes to outlined tiles, tooltip "paused", nothing is moved. Unpause restores behaviour.
42. Excluded apps → **Add from running apps…** → pick an app. **Expect:** that app is never moved.
43. **Restore defaults…** → confirm. **Expect:** settings reset; a backup file appears in `%AppData%\Tessera\backups`.
44. Theme: switch Light / Dark / Use system setting. **Expect:** the Settings window changes immediately.

## G. Gaming, performance, robustness

45. Play a fullscreen game (exclusive or borderless) for 10+ minutes. **Expect:** no FPS change, no stutter, no input lag compared with Tessera exited. Tray tooltip while the game is in front: "standing by (fullscreen app)".
46. Launch a game from M2 while *Never move fullscreen windows* is on. **Expect:** Tessera does not move the game window (report where it opened).
47. Task Manager → Details → `Tessera.Core.exe` at idle for 10 minutes. **Expect:** CPU 0 (shown as 00), memory (private working set) under 40 MB. Write down the value.
48. Close the Settings window. **Expect:** `Tessera.Settings.exe` disappears from Task Manager.
49. Reboot. **Expect:** Tessera starts automatically after sign-in, without a UAC prompt or a terminal window.
50. Settings → General → turn **Start with Windows** off → reboot. **Expect:** Tessera does not start. Turn it back on.
51. End `Tessera.Core.exe` in Task Manager. **Expect:** no window changes; the tray icon disappears (hover the area if it lingers). Start Tessera from the Start menu → it runs again and the log mentions the unclean previous exit.
52. Restart Explorer (Task Manager → Windows Explorer → Restart). **Expect:** the Tessera tray icon comes back by itself.
53. Corrupt `%AppData%\Tessera\settings.json` (open it and type random text), then restart Tessera. **Expect:** it starts, your previous settings are restored from backup, and a warning is logged.
54. Unplug and replug a monitor while Tessera runs. **Expect:** no crash; placement still correct afterwards.
55. Elevated app (Task Manager, or any app via *Run as administrator*) launched from M2. **Expect:** Tessera does not crash; the log says "denied (elevated app…)". (Known limitation KI-01.)

## H. Uninstall

56. Windows Settings → Apps → Tessera → **Uninstall**. **Expect:** a Tessera dialog with *Also delete my settings and logs* (unchecked).
57. Confirm. **Expect:** "Tessera was removed"; tray icon gone; `%LOCALAPPDATA%\Programs\Tessera` deleted; Start menu shortcut gone; Tessera no longer in Task Manager → Startup apps.
58. Reinstall, then uninstall with *Also delete my settings and logs* checked. **Expect:** `%AppData%\Tessera` and `%LocalAppData%\Tessera` are also deleted.

---

## App test matrix (baseline; add your own apps)

Mark each cell ✅/❌ for items 9–14 (taskbar / Start / Search / desktop / Explorer / Run).

| App | 9 Taskbar | 10 Start | 11 Search | 12 Desktop | 13 Explorer | 14 Run | Notes |
|---|---|---|---|---|---|---|---|
| Notepad | | | | | | | |
| Calculator (packaged) | | | | ➖ | ➖ | | |
| Settings (packaged) | | | | ➖ | ➖ | | |
| File Explorer (new window) | | | | ➖ | ➖ | | |
| Edge | | | | | | | |
| Chrome or Firefox | | | | | | | |
| VS Code | | | | | | | |
| Discord | | | | | ➖ | | |
| Steam | | | | | ➖ | | |
| Spotify | | | | | ➖ | | |
| Word or Excel | | | | | | | |
| Paint | | | | | | | |
| Windows Terminal | | | | | ➖ | | |
| Task Manager (elevated, expected limitation) | | | | ➖ | ➖ | | |
| OBS | | | | | ➖ | | |
| A game launcher | | | | | ➖ | | |
| Photos (packaged) | | | | ➖ | | | |
| 7-Zip File Manager | | | | | | | |
| TesseraTestApp `--mode restore` | ➖ | ➖ | ➖ | | | | |
| TesseraTestApp `--mode default` | ➖ | ➖ | ➖ | | | | |
