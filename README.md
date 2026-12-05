# Tessera

A free (MIT), open-source, independent Windows 11 multi-monitor manager targeting **functional parity with every publicly documented DisplayFusion Pro feature**, built in C# on .NET 10 (LTS, supported to Nov 2028).

> Independent implementation. No DisplayFusion code, assets, names, APIs or online services are reused. "DisplayFusion" appears in these documents only to identify the reference feature set.

## Status

**Phase 1 — Core host + launch-monitor placement: implemented, awaiting owner testing.**
No feature is marked Verified until the owner's test report confirms it.

| Phase | Scope | Status |
|---|---|---|
| 0 | Documentation audit, feasibility, architecture, parity matrix, roadmap | Approved |
| 1 | Core host + launch-monitor placement (owner problem #1) | Implemented, awaiting testing ([checklist](docs/testing/phase-1-checklist.md), [notes](docs/phase-1-notes.md)) |
| 2 | System tray replication on secondary monitors (owner problem #2) | Not started |
| 3–17 | See [roadmap](docs/05-roadmap.md) | Not started |

## Install (testers)

Download the latest `Tessera-0.1.0-phase1.N` artifact from the [Actions](../../actions) page and run `TesseraSetup-….exe`. It installs per user, needs no administrator rights, and can be removed from Windows Settings → Apps.

## Build from source

Requires the .NET 10 SDK and Visual Studio 2022+ "Desktop development with C++" (for Native AOT).

```powershell
dotnet run --project tests/Tessera.Engine.Tests        # unit tests
dotnet build Tessera.slnx -c Release
```
See `.github/workflows/build.yml` for the full publish and packaging steps. On a non-Windows machine, `-p:TesseraPortableCheck=true` type-checks the non-WPF projects.

## Documents

1. [Documentation audit](docs/01-documentation-audit.md): sources, method and coverage gaps
2. [Feature parity matrix](docs/02-feature-parity-matrix.md): every feature, with its API, risk, phase and acceptance criteria
3. [Technical feasibility](docs/03-technical-feasibility.md): APIs, undocumented and Explorer-dependent areas, risks and alternatives
4. [Architecture](docs/04-architecture.md), plus the decision records in [docs/adr](docs/adr)
5. [Roadmap](docs/05-roadmap.md): phases, exit criteria and the Phase 1–2 test checklists
6. [Known issues & limitations](docs/known-issues.md)
7. [Testing process](docs/testing/README.md) · [Phase 1 checklist](docs/testing/phase-1-checklist.md) · [Phase 1 notes](docs/phase-1-notes.md)

## Process rules (from the project brief)

- Each phase is built, compiled and unit-tested, then handed over with a manual checklist.
- A phase is marked **Verified** only after the owner reports test results, and only then committed and tagged `vX.Y-phaseN`.
- The parity matrix and known-issues list are updated in every phase.
