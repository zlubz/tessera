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
    public List<RecoveryEntry> Entries { get; set; } = new();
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

    public sealed record StartupResult(bool PreviousRunCrashed, int EntriesFound, int EntriesUndone, int EntriesFailed);

    /// <summary>Checks the previous run, undoes leftovers, then marks this run as started.</summary>
    public StartupResult BeginSession(int processId)
    {
        lock (_gate)
        {
            var previous = ReadDocument();
            var result = new StartupResult(false, 0, 0, 0);
            if (previous is not null && !previous.CleanExit)
            {
                int undone = 0, failed = 0;
                for (int i = previous.Entries.Count - 1; i >= 0; i--)
                {
                    if (Undo(previous.Entries[i])) undone++; else failed++;
                }
                result = new StartupResult(true, previous.Entries.Count, undone, failed);
                _log.Warn($"Previous run (pid {previous.ProcessId}) did not exit cleanly; undid {undone}/{previous.Entries.Count} journaled changes ({failed} failed).");
            }
            _doc = new RecoveryJournalDocument { ProcessId = processId, StartedUtc = DateTime.UtcNow, CleanExit = false };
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
            if (previous is null || previous.Entries.Count == 0) return new(false, 0, 0, 0);
            bool crashed = !previous.CleanExit;
            int total = previous.Entries.Count;
            int undone = 0, failed = 0;
            for (int i = previous.Entries.Count - 1; i >= 0; i--)
                if (Undo(previous.Entries[i])) undone++; else failed++;
            previous.Entries.Clear();
            previous.CleanExit = true;
            _doc = previous;
            Persist();
            return new(crashed, total, undone, failed);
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

    /// <summary>Undoes all current entries (normal shutdown) and marks the exit as clean.</summary>
    public void EndSession()
    {
        lock (_gate)
        {
            for (int i = _doc.Entries.Count - 1; i >= 0; i--)
                Undo(_doc.Entries[i]);
            _doc.Entries.Clear();
            _doc.CleanExit = true;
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
