# 04 — Architecture

## 1. Goals that drive the design
1. Idle cost close to zero: event-driven, nothing loaded until a feature needs it.
2. A failure in one feature can't take down the others, Explorer, or games.
3. Every feature is a module that can be turned off and is tested separately.
4. Standard-user by default; elevation only through a separate helper.

## 2. Process model

```
┌────────────────────────────────────────────────────────────────────────┐
│ Tessera.Core.exe   (always running; .NET 10, Native AOT, no UI framework) │
│  ├─ Host: Win32 message loop, single-instance mutex, tray icon & menu   │
│  ├─ Core services (see §3)                                              │
│  ├─ Feature modules (load on enable, unload on disable)                 │
│  ├─ TrayRelay thread (Phase 2; isolated, never blocks)                  │
│  └─ IPC server (named pipe, current-user ACL)                           │
└───────────────▲───────────────────────────▲────────────────────────────┘
                │ JSON-RPC over named pipe  │
┌───────────────┴───────────┐   ┌───────────┴──────────────┐   ┌───────────────────────┐
│ Tessera.Settings.exe      │   │ Tessera.ScriptHost.exe   │   │ Tessera.Elevated.exe  │
│ WPF .NET 10, Fluent theme │   │ Roslyn; starts on demand │   │ admin-only verbs;      │
│ on demand; exits on close │   │ exits when idle (Ph 9)   │   │ runs per request, exits│
└───────────────────────────┘   └──────────────────────────┘   └───────────────────────┘
                     Tessera.Hooks.{x64,x86,arm64}.dll — native C++, opt-in only (Ph 11)
```

Why it is split this way:
- **Core is Native AOT**, with no WPF or WinForms. Its expected footprint is about 15–30 MB private bytes and a fast start, against 60–100 MB if the settings UI lived in the always-on process.
- The **settings UI** (WPF with the built-in Fluent theme, Mica, light/dark) costs nothing when it's closed.
- **Scripts** run in a separate process, so a bad script can't crash or bloat the core, and Roslyn (~25 MB) isn't loaded at idle.

## 3. Core services

| Service | Responsibility | Key APIs |
|---|---|---|
| `MonitorService` | Physical monitors, work areas, DPI, rotation, refresh, stable identity (EDID/device path), split overlay model; raises `TopologyChanged` | `EnumDisplayMonitors`, `GetMonitorInfo`, `GetDpiForMonitor`, CCD, `WM_DISPLAYCHANGE`, `WM_SETTINGCHANGE` |
| `WindowEventHub` | One shared set of `SetWinEventHook` registrations, fanned out to modules; filters out non-top-level noise early | `SetWinEventHook` (out of context) |
| `ShellHookService` | Shell window notifications (created, activated, flash, redraw) | `RegisterShellHookWindow` |
| `InputHookService` | LL mouse/keyboard hooks, installed only when a subscriber exists, on a dedicated thread | `SetWindowsHookEx(WH_*_LL)` |
| `FullscreenGuard` | Detects fullscreen/game state per monitor; modules ask it before acting | `SHQueryUserNotificationState`, rect test |
| `RuleEngine` | Per-app compatibility rules (process, class, title, AUMID) for every module | — |
| `FunctionRegistry` | Named, parameterized functions callable from hotkeys, tray, title-bar, triggers, scripts, remote | — |
| `HotkeyService` | `RegisterHotKey`, conflict reporting | `RegisterHotKey` |
| `SettingsStore` | Versioned JSON documents with schema migration, atomic write (temp + `ReplaceFile`), rolling backups, policy overlay (ADMX) | — |
| `RecoveryJournal` | Persists reversible system changes (hidden windows, hidden native taskbars, cursor clip, tray relay, layered styles) and undoes them on next start after a crash | `RegisterApplicationRestart` |
| `Log` | Structured rolling file log (`%LocalAppData%\Tessera\logs`), levels, diagnostics bundle | — |
| `CapabilityProbe` | Startup self-tests for every U/X dependency; disables features that fail | — |

## 4. Module contract

```csharp
public interface IFeatureModule
{
    string Id { get; }                       // e.g. "launch-placement"
    ModuleRequirements Requirements { get; } // which services/hooks it needs
    void Start(IModuleContext ctx);          // subscribe to services; must return < 50 ms
    void Stop();                             // unsubscribe; must fully revert side-effects
    void OnSettingsChanged(JsonElement section);
}
```
Rules: modules never install hooks themselves (they ask services); they never block the UI thread for more than 5 ms; every system change they make goes through `RecoveryJournal`.

## 5. Threading
- **UI thread**: the message loop, WinEvent callbacks (out-of-context callbacks arrive here) and timers. Callbacks do classification only, then queue work.
- **Input hook thread**: LL hooks with a strict sub-1 ms handler budget.
- **TrayRelay thread**: own message loop and own window; only records and forwards messages.
- **Thread pool**: I/O (HTTP, image rendering, file writes).

## 6. Data locations
- Settings, profiles and backups: `%AppData%\Tessera\` (roams with the user profile).
- Logs and caches: `%LocalAppData%\Tessera\`.
- Install: per-user in `%LocalAppData%\Programs\Tessera` (no admin). An optional per-machine MSI comes in Phase 17.

## 7. Performance budget (enforced by the soak test from Phase 1 onward)

| Metric | Core idle (all Phase 1–2 features on) | Notes |
|---|---|---|
| CPU | < 0.1 % average over 10 min; 0 wakeups/s from our own timers at idle | Event-driven only |
| Private bytes | < 40 MB | Measured with Performance Monitor / `GetProcessMemoryInfo` |
| GPU | 0 when no overlay or mirror is visible | — |
| Placement latency | ≤ 150 ms p95 from first show | Logged per placement |

## 8. Repository layout (from Phase 1)

```
src/
  Tessera.Core/            Native AOT host + services + modules
  Tessera.Interop/         CsWin32-generated P/Invoke + COM (source generated, AOT-safe)
  Tessera.Contracts/       IPC + settings DTOs shared with Settings/ScriptHost
  Tessera.Settings/        WPF settings app
  Tessera.Elevated/        (Phase 17)
  Tessera.ScriptHost/      (Phase 9)
  Tessera.Hooks/           C++ (Phase 11, opt-in)
tests/
  Tessera.Core.Tests/      xUnit: geometry, origin inference (trace replay), rules, settings migration
  Tessera.TestApp/         WinForms/Win32 app with configurable launch behaviours for manual + automated tests
docs/
  adr/  testing/
```

## 9. Testing strategy
- **Unit tests** (CI on Linux and Windows): pure logic such as placement geometry across DPI/topologies, origin inference by replaying recorded event traces, rule matching and settings migrations.
- **Windows integration tests** (CI `windows-latest` + owner rig): `Tessera.TestApp` reproduces app behaviours (CW_USEDEFAULT, restores saved position, delayed show, single-instance, DPI-unaware/system/PMv2, maximized), and the tests assert final monitor and rect.
- **Manual checklists** per phase, on the owner's real multi-monitor setup (CI can't cover real monitors or real apps).
- **Soak tests**: 1 h and 24 h runs with a counters log (CPU, memory, handle count, placement count).
- **Recorded traces**: the core can record anonymised WinEvent traces (opt-in) so field bugs can be replayed in unit tests.

## 10. Legal/independence
All code is written from public Microsoft documentation and our own design. ManagedShell and similar projects are consulted for *techniques* only. No DisplayFusion binaries, assets, scripts, API names or online services are used. The product name avoids "Fusion".
