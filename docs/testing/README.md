# Testing process

1. When a phase is handed over, its checklist from [05-roadmap.md](../05-roadmap.md) is copied to `docs/testing/phase-N-results.md`.
2. The owner fills in pass/fail per item, plus Windows build, monitor setup and diagnostics bundles for failures.
3. Failures become issues; fixes are re-tested on the failed items plus the regression subset.
4. The phase is marked **Verified** in README and the matrix rows move to **Verified** only after the owner confirms. Then commit and tag `v0.N-phaseN`.

Status values used in the matrix: `Not started` → `In progress` → `Implemented (untested)` → `Verified` (owner-tested) · `Partial` (verified with documented limitations) · `N/A`.

## Test rig record (fill in once)

| Item | Value |
|---|---|
| Windows edition/version/build | |
| CPU / GPU | |
| Monitor 1 (resolution, scale %, refresh, orientation, primary?) | |
| Monitor 2 | |
| Monitor 3+ | |
| Taskbar settings (alignment, auto-hide, "show on all displays", "show apps on: …") | |
| Other shell tools installed | |
| Games with anti-cheat available for testing | |
