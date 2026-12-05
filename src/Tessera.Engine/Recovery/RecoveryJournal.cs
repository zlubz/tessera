using System.Text.Json;
using Tessera.Engine.Logging;
using Tessera.Engine.Settings;

namespace Tessera.Engine.Recovery;

/// <summary>One reversible system change that must be undone after a crash (ADR-0005).</summary>
public sealed class RecoveryEntry
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    /// <summary>Change kind, e.g. "hidden-window", "hidden-native-taskbar", "cursor-clip".</summary>
    public string Kind { get; set; } = "";
    /// <summary>Kind-specific data (window handle, process id, etc.).</summary>
    public Dictionary<string, string> Data { get; set; } = new();
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
}

public sealed class RecoveryJournalDocument
{
    public int ProcessId { get; set; }
    public DateTime StartedUtc { get; set; }
    public bool CleanExit { get; set; }
    /// <summary>"running" while alive; "clean" after an orderly exit; "crash" when the crash handler ran.</summary>
    public string ExitState { get; set; } = "running";
    /// <summary>Why it exited: user-exit, installer, sign-out, … or the exception type for a crash.</summary>
    public string ExitDetail { get; set; } = "";
    public DateTime? ExitedUtc { get; set; }
    public List<RecoveryEntry> Entries { get; set; } = new();
}

/// <summary>How the previous run ended.</summary>
public enum PreviousExit
{
    /// <summary>No previous run recorded (first start).</summary>
    None,
    /// <summary>Orderly exit: user chose Exit, installer/uninstaller stopped it, Windows signed out.</summary>
    Clean,
    /// <summary>Unexpected error; the crash handler recorded it before the process died.</summary>
    Crashed,
    /// <summary>Ended without any chance to record it: Task Manager "End task", power loss, or a fatal fault.</summary>
    Terminated,
}

/// <summary>
/// Persistent journal of reversible changes plus an "is running" marker. On start-up, a journal left by a
/// process that did not exit cleanly means the previous run crashed or was killed: its entries are undone by
/// registered handlers, in reverse order. The uninstaller replays it too (via Tessera.Core --recover).
/// </summary>
public sealed class RecoveryJournal
{
    private readonly string _path;
    private readonly ILog _log;
    private readonly object _gate = new();
    private readonly Dictionary<string, Func<RecoveryEntry, bool>> _handlers = new(StringComparer.Ordinal);
    private RecoveryJournalDocument _doc = new();

    public RecoveryJournal(string path, ILog log)
    {
        _path = path;
        _log = log;
    }

    public string FilePath => _path;

    /// <summary>Registers the undo action for a kind. Returns true when the change was undone (or is already gone).</summary>
    public void RegisterHandler(string kind, Func<RecoveryEntry, bool> undo) => _handlers[kind] = undo;

    public sealed record StartupResult(PreviousExit PreviousExit, string PreviousDetail, int EntriesFound, int EntriesUndone, int EntriesFailed)
    {
        /// <summary>True when the previous run did not exit in an orderly way (crash or termination).</summary>
        public bool PreviousRunUnclean => PreviousExit is PreviousExit.Crashed or PreviousExit.Terminated;
    }

    public static PreviousExit Classify(RecoveryJournalDocument? d) =>
        d is null ? PreviousExit.None
        : d.CleanExit ? PreviousExit.Clean
        : d.ExitState == "crash" ? PreviousExit.Crashed
        : PreviousExit.Terminated;

    /// <summary>Checks the previous run, undoes leftovers, then marks this run as started.</summary>
    public StartupResult BeginSession(int processId)
    {
        lock (_gate)
        {
            var previous = ReadDocument();
            var kind = Classify(previous);
            var result = new StartupResult(kind, previous?.ExitDetail ?? "", 0, 0, 0);
            if (previous is not null && result.PreviousRunUnclean)
            {
                int undone = 0, failed = 0;
                for (int i = previous.Entries.Count - 1; i >= 0; i--)
                {
                    if (Undo(previous.Entries[i])) undone++; else failed++;
                }
                result = result with { EntriesFound = previous.Entries.Count, EntriesUndone = undone, EntriesFailed = failed };
                string how = kind == PreviousExit.Crashed ? $"crashed ({previous.ExitDetail})" : "was terminated (Task Manager, power loss or a fatal fault)";
                _log.Warn($"Previous run (pid {previous.ProcessId}) {how}; undid {undone}/{previous.Entries.Count} journaled changes ({failed} failed).");
            }
            else if (kind == PreviousExit.Clean && previous is not null)
            {
                _log.Info($"Previous run exited normally ({previous.ExitDetail}).");
            }
            _doc = new RecoveryJournalDocument { ProcessId = processId, StartedUtc = DateTime.UtcNow, CleanExit = false, ExitState = "running" };
            Persist();
            return result;
        }
    }

    /// <summary>Undoes any leftovers without starting a session (used by --recover and the uninstaller).</summary>
    public StartupResult RecoverOnly()
    {
        lock (_gate)
        {
            var previous = ReadDocument();
            var kind = Classify(previous);
            if (previous is null || previous.Entries.Count == 0) return new(kind, previous?.ExitDetail ?? "", 0, 0, 0);
            int total = previous.Entries.Count;
            int undone = 0, failed = 0;
            for (int i = previous.Entries.Count - 1; i >= 0; i--)
                if (Undo(previous.Entries[i])) undone++; else failed++;
            previous.Entries.Clear();
            _doc = previous; // keep the exit classification; only the entries are consumed
            Persist();
            return new(kind, previous.ExitDetail, total, undone, failed);
        }
    }

    public RecoveryEntry Add(string kind, Dictionary<string, string> data)
    {
        lock (_gate)
        {
            var e = new RecoveryEntry { Kind = kind, Data = data };
            _doc.Entries.Add(e);
            Persist();
            return e;
        }
    }

    public void Remove(string entryId)
    {
        lock (_gate)
        {
            if (_doc.Entries.RemoveAll(e => e.Id == entryId) > 0) Persist();
        }
    }

    public int Count { get { lock (_gate) return _doc.Entries.Count; } }

    /// <summary>Undoes all current entries (orderly shutdown) and records a clean exit with its reason.</summary>
    public void EndSession(string reason = "user-exit")
    {
        lock (_gate)
        {
            for (int i = _doc.Entries.Count - 1; i >= 0; i--)
                Undo(_doc.Entries[i]);
            _doc.Entries.Clear();
            _doc.CleanExit = true;
            _doc.ExitState = "clean";
            _doc.ExitDetail = reason;
            _doc.ExitedUtc = DateTime.UtcNow;
            Persist();
        }
    }

    /// <summary>
    /// Called from the crash handler: records the crash and tries to undo changes immediately (best effort). Entries
    /// that could not be undone stay in the journal for the next start or the uninstaller.
    /// </summary>
    public void MarkCrashed(string detail)
    {
        lock (_gate)
        {
            for (int i = _doc.Entries.Count - 1; i >= 0; i--)
                if (Undo(_doc.Entries[i])) _doc.Entries.RemoveAt(i);
            _doc.CleanExit = false;
            _doc.ExitState = "crash";
            _doc.ExitDetail = detail;
            _doc.ExitedUtc = DateTime.UtcNow;
            Persist();
        }
    }

    private bool Undo(RecoveryEntry e)
    {
        if (!_handlers.TryGetValue(e.Kind, out var h))
        {
            _log.Warn($"No recovery handler for '{e.Kind}' (entry {e.Id}).");
            return false;
        }
        try { return h(e); }
        catch (Exception ex)
        {
            _log.Error($"Recovery handler '{e.Kind}' failed: {ex.Message}");
            return false;
        }
    }

    private RecoveryJournalDocument? ReadDocument()
    {
        try
        {
            if (!File.Exists(_path)) return null;
            return JsonSerializer.Deserialize(File.ReadAllText(_path), TesseraJsonContext.Default.RecoveryJournalDocument);
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            _log.Warn("Recovery journal unreadable: " + ex.Message);
            return null;
        }
    }

    private void Persist()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            var tmp = _path + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(_doc, TesseraJsonContext.Default.RecoveryJournalDocument));
            File.Move(tmp, _path, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _log.Error("Could not write recovery journal: " + ex.Message);
        }
    }
}
