# ADR-0005: Settings storage, crash recovery, per-user install

- Status: Proposed
- Date: 2026-12-04

## Decision
- **Settings**: versioned JSON in `%AppData%\Tessera`, one file per area (core, modules, profiles). Writes are atomic (write temp, then `ReplaceFile`), 10 rolling backups are kept, and schema migrations are unit-tested. Group Policy values in `Software\Policies\Tessera` override user settings and are shown as locked.
- **Crash recovery**: `RegisterApplicationRestart`, plus a `RecoveryJournal` of every reversible system change. On start after an unclean exit, the journal is replayed in reverse: unhide windows, restore native taskbars, release the cursor clip, remove layered styles.
- **Autostart**: HKCU `...\CurrentVersion\Run` (no admin, user-visible in Task Manager → Startup apps).
- **Install**: a per-user installer and a portable zip. Uninstall removes the Run value, our context-menu verbs, screen-saver registration and (optionally) settings. Logs are kept unless the user chooses "remove all".
