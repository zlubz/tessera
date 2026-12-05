using System.Text;
using Tessera.Engine.Settings;

namespace Tessera.Engine.Logging;

public interface ILog
{
    void Write(LogLevel level, string message);
    bool IsEnabled(LogLevel level);
}

public static class LogExtensions
{
    public static void Error(this ILog log, string m) => log.Write(LogLevel.Error, m);
    public static void Warn(this ILog log, string m) => log.Write(LogLevel.Warning, m);
    public static void Info(this ILog log, string m) => log.Write(LogLevel.Info, m);
    public static void Debug(this ILog log, string m) => log.Write(LogLevel.Debug, m);
}

/// <summary>Discards everything (tests, early start-up).</summary>
public sealed class NullLog : ILog
{
    public static readonly NullLog Instance = new();
    public void Write(LogLevel level, string message) { }
    public bool IsEnabled(LogLevel level) => false;
}

/// <summary>Collects lines in memory (tests).</summary>
public sealed class MemoryLog : ILog
{
    public List<string> Lines { get; } = new();
    public void Write(LogLevel level, string message) { lock (Lines) Lines.Add($"{level}: {message}"); }
    public bool IsEnabled(LogLevel level) => true;
}

/// <summary>
/// Small rolling file logger: tessera.log, rotated at 1 MB, 5 files kept. Writes are synchronous but rare
/// (decisions, warnings), so there is no background thread.
/// </summary>
public sealed class FileLog : ILog, IDisposable
{
    private const long MaxBytes = 1_000_000;
    private const int MaxFiles = 5;

    private readonly string _dir;
    private readonly string _baseName;
    private readonly object _gate = new();
    private StreamWriter? _writer;

    public LogLevel Level { get; set; } = LogLevel.Info;

    public FileLog(string directory, string baseName = "tessera")
    {
        _dir = directory;
        _baseName = baseName;
    }

    public string CurrentFile => Path.Combine(_dir, _baseName + ".log");

    public bool IsEnabled(LogLevel level) => level <= Level;

    public void Write(LogLevel level, string message)
    {
        if (!IsEnabled(level)) return;
        var line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} [{LevelTag(level)}] {message}";
        lock (_gate)
        {
            try
            {
                EnsureWriter();
                _writer!.WriteLine(line);
                _writer.Flush();
                if (_writer.BaseStream.Length > MaxBytes) Rotate();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Logging must never take the app down.
            }
        }
    }

    private static string LevelTag(LogLevel l) => l switch
    {
        LogLevel.Error => "ERR",
        LogLevel.Warning => "WRN",
        LogLevel.Info => "INF",
        _ => "DBG",
    };

    private void EnsureWriter()
    {
        if (_writer is not null) return;
        Directory.CreateDirectory(_dir);
        var fs = new FileStream(CurrentFile, FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
        _writer = new StreamWriter(fs, new UTF8Encoding(false));
    }

    private void Rotate()
    {
        _writer?.Dispose();
        _writer = null;
        for (int i = MaxFiles - 1; i >= 1; i--)
        {
            var src = Path.Combine(_dir, $"{_baseName}.{i}.log");
            var dst = Path.Combine(_dir, $"{_baseName}.{i + 1}.log");
            if (File.Exists(dst) && i + 1 > MaxFiles - 1) File.Delete(dst);
            if (File.Exists(src)) File.Move(src, dst, overwrite: true);
        }
        File.Move(CurrentFile, Path.Combine(_dir, $"{_baseName}.1.log"), overwrite: true);
    }

    public void Dispose()
    {
        lock (_gate) { _writer?.Dispose(); _writer = null; }
    }
}
