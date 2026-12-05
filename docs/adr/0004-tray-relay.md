# ADR-0004: Tray replication through a forwarding tray relay

- Status: Proposed (Phase 2 begins with a feasibility spike on the owner's Windows build)
- Date: 2026-12-04

## Context
Owner problem #2: Windows 11 shows notification icons only on the primary taskbar. There is no public enumeration API. The brief forbids modifying system files or destabilising Explorer, and asks to keep the native taskbar look.

## Decision
Run a hidden, top-most window of class `Shell_TrayWnd` on a dedicated thread. It receives `Shell_NotifyIcon` traffic (`WM_COPYDATA`, `dwData` 1 = notify icon, 0 = AppBar, 3 = icon identifier), records the icon state, and **forwards every message unchanged** to Explorer's real `Shell_TrayWnd`. It broadcasts `TaskbarCreated` once at start so running apps re-register. Recorded icons are drawn in a tray strip on each native secondary taskbar. Clicks are sent to the owning app's callback message with secondary-monitor anchor coordinates.

This technique is publicly documented by the open-source ManagedShell project for shells running alongside Explorer. We implement it independently.

### Safeguards
- A startup self-test (our own probe icon must arrive both at the relay and in Explorer's tray) gates activation.
- A forwarding watchdog suspends the relay (drops it to the bottom of the z-order) if forwarding stalls for more than 50 ms.
- If another shell tool owns the relay position, ours steps aside and reports it.
- Crash safety: the relay window dies with the process, so Windows routing automatically returns to Explorer.
- Re-assertion is triggered by events (`TaskbarCreated`, `EVENT_OBJECT_REORDER`/`CREATE` on shell windows) instead of a 100 ms polling timer.

## Consequences
+ Real icons, live updates, menus open on the secondary monitor, Explorer untouched.
− It depends on undocumented lookup order, so it could break in a future Windows build (the self-test detects this).
− Apps that ignore `TaskbarCreated` appear only after they restart; elevated owners need the helper; Quick Settings system icons are a separate, lower-fidelity item.

## Alternatives rejected
Explorer injection (stability), UI Automation scraping (fidelity), legacy toolbar memory reads (not authoritative on Win11; possible optional seed only).
