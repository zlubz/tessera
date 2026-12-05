# ADR-0001: .NET 10 LTS, Native AOT core, on-demand UI processes

- Status: Proposed (awaiting owner review)
- Date: 2026-12-04

## Context
The brief requires C#, a supported .NET LTS release, minimal idle resources and a modern Win11 settings UI. .NET 8 left support on 2026-11-10. .NET 10 is LTS until 2028-11-14.

## Decision
- Target **.NET 10** (`net10.0-windows10.0.22621.0`) everywhere.
- **Tessera.Core** is a headless Win32 app published with **Native AOT**. P/Invoke and COM are source-generated (CsWin32, `GeneratedComInterface`), so no reflection-based interop is needed.
- **Tessera.Settings** uses WPF with .NET's built-in Fluent theme and runs only while open.
- Script hosting (Roslyn) and elevated operations are separate processes.
- We design our own scripting API; DisplayFusion's is not public and is not copied.

## Consequences
+ Small idle footprint, fast start, crash isolation.
+ A single toolchain; WPF needs no extra runtime installer beyond .NET 10 (the per-user installer can bundle it self-contained).
− IPC is needed between Core and Settings (named pipe, JSON-RPC).
− AOT forbids some libraries in Core; heavy libraries live in on-demand processes.

## Alternatives considered
- WinUI 3: closest native look, but adds the Windows App SDK runtime dependency and weight. It can be reconsidered for Settings later without touching Core.
- .NET Framework 4.8: built into Windows, but not an LTS ".NET" release per the brief, and it lacks AOT.
- One WinForms/WPF process: simpler, but 60–100 MB always resident.
