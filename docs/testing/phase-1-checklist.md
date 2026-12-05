# Phase 1 — manual testing checklist (final)

**Build under test:** the `Tessera-0.1.0-phase1.N` artifact from the GitHub Actions run named in the hand-over message. Download it from that run's **Artifacts** section; you must be signed in to GitHub. It is a zip containing:
- `TesseraSetup-0.1.0-phase1.N.exe`: the installer. It needs nothing else installed: no .NET, no Visual Studio, no runtimes.
- `Tessera-portable-….zip`: the same files without an installer (not needed for this checklist).
- `TesseraTestApp.exe`: a test tool only. It is not installed; keep it in any folder, e.g. `C:\TesseraTest`.

**How to report:** copy this file and mark each step ✅ pass, ❌ fail or ➖ not applicable. Add a note for every ❌. Attach one diagnostics report at the end (step 6), plus one right after any ❌ if you can.

**Before you start:**
1. Settings → Diagnostics → **Log detail → Detailed (for testing)**, so every placement decision is logged.
2. Windows Settings → Personalization → Taskbar → Taskbar behaviors: **Show my taskbar on all displays = On**, and **When using multiple displays, show my taskbar apps on = All taskbars**. Steps that depend on these say so.
3. Pin the apps from the app matrix (section I) to the taskbar.

**Terms:** **M1** = primary monitor, **M2** = secondary monitor. "**Closed on M1**" means: move the app's window to M1 and close it there, so the app remembers M1. "**Moved**" and "**placed**" refer to Tessera changing a window's monitor. Each log line referenced below is in `%LOCALAPPDATA%\Tessera\logs\tessera.log` (tray menu → *Open log folder*).

---

## A. Install and first run

1. Run `TesseraSetup-….exe`. **Pass if:** no UAC (administrator) prompt and no terminal window appear, and an "Install Tessera" dialog shows a *Start Tessera automatically* checkbox, checked by default.
2. Click **Install**. **Pass if:** a short progress dialog, then "Tessera is installed and running".
3. **Pass if:** the Tessera tray icon (four small tiles) is in the notification area. It may be inside the ^ overflow; that's fine for Phase 1. The icon is dark on a light taskbar and light on a dark taskbar.
4. Hover the tray icon. **Pass if:** the tooltip reads "Tessera — running".
5. Left-click the tray icon. **Pass if:** the Tessera settings window opens within about 1 second, in Windows 11 style, matching your light/dark theme.
6. Settings → **Diagnostics** → **Save report ZIP to Desktop**. Open `report.txt` inside it. **Pass if:** it correctly shows your Windows version and build, and for every monitor its resolution, refresh rate, scale %, orientation, position, and which one is primary, plus the display topology and taskbar settings. Attach this ZIP to your report; it replaces manual system information.
7. Open every file in that ZIP. **Pass if:** your Windows user name and computer name appear nowhere (they show as `<user>`, `%USERPROFILE%` or `<computer>`), and no window titles, document names or command lines appear. App process names, such as `chrome`, are expected in the logs.
8. Start menu → type "Tessera". **Pass if:** a Tessera entry opens the settings window.
9. Windows Settings → Apps → Installed apps. **Pass if:** Tessera is listed with version 0.1.0 and publisher "Tessera contributors".

## B. Launch placement: taskbar, Start, Search, desktop, Explorer, Run

For each app in the app matrix (section I): **close it on M1**, then do steps 10–15 one at a time, closing it on M1 again before each step. Record results in the matrix.

10. Click the app's pinned icon on **M2's taskbar**. **Pass if:** it opens on M2.
11. Click the **Start button on M2's taskbar**, then click the app. **Pass if:** M2.
12. Click **Search on M2's taskbar** (or press Win+S right after clicking on M2), type the app name, press Enter. **Pass if:** M2.
13. Double-click a **desktop shortcut that sits on M2's part of the desktop**. **Pass if:** M2.
14. Double-click one of the app's documents in a **File Explorer window on M2**. **Pass if:** M2. (➖ for apps without documents.)
15. Click inside any window on M2, press **Win+R**, type the app's executable name, press Enter. **Pass if:** M2.
16. Pick 5 apps, **close each on M2**, then launch each from **M1's taskbar**. **Pass if:** each opens on M1.

## C. Browsers, single-instance apps and remembered positions

17. Open your browser and leave one window on M1. Right-click the browser's icon on **M2's taskbar** → *New window*. **Pass if:** the new window opens on M2, and the existing window stays on M1.
18. Close **all** browser windows (the browser may keep running in the background; that's fine). Click a web link inside an app on M2 (for example a link in Discord). **Pass if:** the browser window opens on M2.
19. With a browser window active on M2, press **Ctrl+N**. **Pass if:** the new window opens on M2.
20. Run `TesseraTestApp.exe --name r1 --mode restore`, move it to M1, close it. Create a desktop shortcut to `TesseraTestApp.exe --name r1 --mode restore` on M2's desktop area and double-click it. **Pass if:** it opens on M2, even though the app restores its own saved position.
21. Same with `--name r2 --mode laterestore`: close it on M1, launch it from a shortcut on M2. **Pass if:** it appears on M2, about 0.4 s later the app jumps itself back to M1, and within about 1.5 s Tessera moves it back to M2 once. The log shows a line containing `re-asserted`.
22. Run `TesseraTestApp.exe --single` and leave its window on M1. Launch the same command again from a shortcut on M2. **Pass if:** a second window opens on M2, and the first window stays on M1.
23. Launch `TesseraTestApp.exe --delay 8000` from a shortcut on M2, and within 2 seconds click into a window on **M1** and keep working there. **Pass if:** after about 8 s the test app opens on M2.
24. Launch a real slow app (Steam, an Office app or a game launcher) from M2, and immediately work on M1. **Pass if:** it opens on M2.

## D. Existing windows are never moved

25. With an app open on M1, click its button on **M2's taskbar**. This step requires the "All taskbars" setting from before-you-start step 2. **Pass if:** the window activates where it is, on M1, and is not moved.
26. Minimize an app that is on M1, then restore it from M2's taskbar. **Pass if:** it restores on M1, not moved.
27. Switch between apps with Alt+Tab, Win+Tab (Task View) and Snap layouts. **Pass if:** no window changes monitor except where you put it yourself.
28. In an app on M1, open dialogs (Save As, Properties, Options) while your mouse pointer rests on M2. **Pass if:** the dialogs open next to their app on M1.
29. Run `TesseraTestApp.exe --dialog` and leave it on M1. **Pass if:** about 2 s later an "Owned dialog" window appears next to it on M1, not moved.
30. Turn one monitor off and on (or sleep and wake the PC). **Pass if:** Tessera moves no window. Windows itself may rearrange windows when a monitor disappears; check the log. **Pass if:** no `moved` lines are logged for windows you didn't just open.
31. Use the PC normally for one hour with Tessera running. **Pass if:** no window that you didn't just open ever changes monitor by itself.

## E. Automatic launches are left alone

32. Leave the PC untouched (no mouse or keyboard) for 1 minute while something opens a window by itself, for example an app update prompt or a scheduled reminder, if you can trigger one. **Pass if:** that window is not moved, and the log shows a line containing `left where it opened: no user input`. (➖ if nothing opens by itself.)
33. Sign out and in, or reboot, with several apps set to start with Windows. **Pass if:** during the first minute after sign-in, autostart apps open where they normally do (Tessera doesn't move them), and the log shows `sign-in grace period` for them. An app you launch yourself from the taskbar during that minute is still placed on the monitor you launched it from.

## F. States, sizes and mixed displays

34. Maximize an app on M1, close it while maximized, then launch it from M2's taskbar. **Pass if:** it opens maximized on M2, filling M2 down to (but not covering) M2's taskbar.
35. Mixed scaling, if your monitors use different scale %: run each of `TesseraTestApp.exe --name d1 --dpi pmv2`, `--name d2 --dpi system`, `--name d3 --dpi unaware --mode restore`; close each on M1, then launch each from a shortcut on M2. **Pass if:** each opens on M2 fully on screen, not oversized. Blurry text is normal for the "system" and "unaware" modes. (➖ if both monitors use the same scale.)
36. Make a test-app window larger than M2 while it's on M1 (only possible if M1 is bigger), close it, relaunch it from M2. **Pass if:** it is shrunk to fit and fully visible on M2. (➖ if the monitors are the same size.)
37. Portrait monitor. **Pass if:** windows placed on it are fully visible. (➖ if you have none.)
38. Different refresh rates. **Pass if:** placing windows causes no flicker and no display-mode change on either monitor.
39. Create a shortcut with *Run: Minimized*, put it on M2's desktop, launch it. **Pass if:** the app starts minimized; when you restore it, it appears on M2.
40. Settings → Launch placement → **Centre the window**, then launch a test app from M2. **Pass if:** it opens centred on M2. Switch back to *Keep the window's relative position*.

## G. Modes, toggles, exclusions, settings

41. Mode **The monitor the mouse pointer is on**: launch `TesseraTestApp.exe --delay 3000` from M2's taskbar or desktop and move the mouse to M1 before it appears. **Pass if:** it opens on M1, following the mouse.
42. Mode **Only apps launched from Start or Search**: launch an app from M2's taskbar, then (closed on M1 again) from M2's Start menu. **Pass if:** the taskbar launch is not moved and the Start launch opens on M2. Switch back to *The monitor I launched it from*.
43. Tray menu → untick **Open apps on the monitor they were launched from**. **Pass if:** launches are no longer moved, and the toggle in Settings → General also shows Off. Turn it back on.
44. Tray menu → **Pause Tessera**. **Pass if:** the tray icon becomes outlined tiles, the tooltip reads "Tessera — paused", and nothing is moved. Unpause. **Pass if:** behaviour returns.
45. Settings → Launch placement → Excluded apps → **Add from running apps…** → pick an open app → Exclude. **Pass if:** that app is no longer moved when launched from M2.
46. Settings → General → **Restore defaults…** → Yes. **Pass if:** all settings return to defaults, and a new file appears in `%AppData%\Tessera\backups`.
47. Settings → General → Theme: switch between Light, Dark and Use system setting. **Pass if:** the settings window changes immediately each time.

## H. Gaming, performance, robustness

48. Play a fullscreen game (exclusive or borderless) for 10 minutes or more, with an FPS counter on. Repeat the same scene with Tessera exited (tray → Exit Tessera). **Pass if:** average FPS is within about 2 % and there's no new stutter or input lag. While the game is in front, the tray tooltip reads "Tessera — standing by (fullscreen app)" (check after alt-tabbing out).
49. Launch a game from M2's taskbar or launcher. **Pass if:** Tessera does not move the game window once it is fullscreen, and the log shows either no line for the game or `skip … fullscreen-sized window`. Note which monitor the game chose.
50. Task Manager → Details → right-click a column header → Select columns → tick **Memory (active private working set)**. Watch `Tessera.Core.exe` for 10 minutes while idle. **Pass if:** CPU shows 00 nearly all the time, and memory stays below 40 MB. Write down the value.
51. Close the settings window. **Pass if:** `Tessera.Settings.exe` disappears from Task Manager within a few seconds.
52. Reboot. **Pass if:** Tessera starts by itself after sign-in, with no UAC prompt and no terminal window.
53. Settings → General → turn **Start with Windows** off, then reboot. **Pass if:** Tessera does not start. Turn it back on afterwards.
54. Task Manager → Details → `Tessera.Core.exe` → **End task**. **Pass if:** no window changes, and the tray icon disappears (it may linger until you hover over it; that's Windows behaviour). Start Tessera from the Start menu. **Pass if:** it runs again, and the log contains `Previous exit: Terminated`.
55. Crash test: leave Tessera running for at least 2 minutes, then open a terminal (Win+R → `cmd`) and run `"%LOCALAPPDATA%\Programs\Tessera\Tessera.Core.exe" --simulate-crash`. **Pass if:** within about a minute Windows restarts Tessera by itself (tray icon returns), and the log contains `Previous exit: Crashed`. If Windows doesn't restart it, write that down and start it from the Start menu; the log line must still appear.
56. Tray → **Exit Tessera**, then start it from the Start menu. **Pass if:** the log contains `Previous run exited normally (user-exit)`.
57. Restart Explorer (Task Manager → Processes → Windows Explorer → Restart). **Pass if:** the Tessera tray icon comes back by itself within a few seconds.
58. Exit Tessera, open `%AppData%\Tessera\settings.json` in Notepad, replace everything with `garbage`, save, then start Tessera. **Pass if:** it starts with your previous settings restored from the backups folder, and the log contains `Recovered settings from backup`.
59. Unplug and re-plug a monitor while Tessera runs. **Pass if:** no crash, and launches still open on the correct monitor afterwards.
60. Launch an elevated app from M2, e.g. right-click a pinned app → *Run as administrator*, or Task Manager. **Pass if:** Tessera does not crash, and the log line for it contains `denied (elevated app`. Whether that window ended up on M2 is a known limitation (KI-01), not a failure.

## I. Uninstall

61. Windows Settings → Apps → Installed apps → Tessera → **Uninstall**. **Pass if:** a Tessera dialog appears with *Also delete my Tessera settings and logs* unchecked, and no UAC prompt.
62. Click Uninstall, leaving the box unchecked. **Pass if:** "Tessera was removed"; the tray icon is gone; `%LOCALAPPDATA%\Programs\Tessera` no longer exists; the Start menu entry is gone; Tessera is not under Task Manager → Startup apps; `%AppData%\Tessera` still exists.
63. Reinstall, then uninstall with *Also delete my Tessera settings and logs* checked. **Pass if:** `%AppData%\Tessera` and `%LOCALAPPDATA%\Tessera` are also gone.

---

## App test matrix (baseline; add your own apps)

Mark ✅/❌/➖ per launch method (step numbers from section B).

| App | 10 Taskbar | 11 Start | 12 Search | 13 Desktop | 14 Explorer | 15 Run | Notes |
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
| OBS | | | | | ➖ | | |
| A game launcher | | | | | ➖ | | |
| Photos (packaged) | | | | ➖ | | | |
| 7-Zip File Manager | | | | | | | |
| TesseraTestApp `--mode restore` | ➖ | ➖ | ➖ | | ➖ | ➖ | |
| TesseraTestApp `--mode default` | ➖ | ➖ | ➖ | | ➖ | ➖ | |
| Task Manager (elevated: expected limitation, see step 60) | | | | ➖ | ➖ | | |
