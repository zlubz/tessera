using System.Text.Json;
using Tessera.Engine.Logging;

namespace Tessera.Engine.Settings;

/// <summary>
/// Loads and saves the settings document with atomic writes and rolling backups (ADR-0005).
/// A corrupt or unreadable file is recovered from the newest valid backup, else defaults.
/// </summary>
public sealed class SettingsStore
{
    public const int MaxBackups = 10;

    private readonly string _path;
    private readonly string _backupDir;
    private readonly ILog _log;
    private readonly object _gate = new();

    public SettingsStore(string settingsPath, ILog log)
    {
        _path = settingsPath;
        _backupDir = Path.Combine(Path.GetDirectoryName(settingsPath)!, "backups");
        _log = log;
    }

    public string FilePath => _path;
    public string BackupDirectory => _backupDir;

    /// <summary>What happened during the last <see cref="Load"/>.</summary>
    public string LastLoadOutcome { get; private set; } = "";

    public TesseraSettings Load()
    {
        lock (_gate)
        {
            if (!File.Exists(_path))
            {
                LastLoadOutcome = "defaults (no settings file)";
                return TesseraSettings.CreateDefault();
            }
            if (TryRead(_path, out var s, out var error))
            {
                LastLoadOutcome = "loaded";
                return s!;
            }
            _log.Warn($"Settings file unreadable ({error}); trying backups.");
            foreach (var b in ListBackups())
            {
                if (TryRead(b, out var bs, out _))
                {
                    _log.Warn($"Recovered settings from backup {Path.GetFileName(b)}.");
                    PreserveCorrupt();
                    WriteAtomic(bs!);
                    LastLoadOutcome = $"recovered from backup {Path.GetFileName(b)}";
                    return bs!;
                }
            }
            _log.Error("No valid settings backup found; using defaults.");
            PreserveCorrupt();
            var d = TesseraSettings.CreateDefault();
            WriteAtomic(d);
            LastLoadOutcome = "defaults (file and backups unreadable)";
            return d;
        }
    }

    public void Save(TesseraSettings settings)
    {
        lock (_gate)
        {
            settings.SchemaVersion = TesseraSettings.CurrentSchemaVersion;
            BackupCurrentIfDifferent(Serialize(settings));
            WriteAtomic(settings);
        }
    }

    public TesseraSettings RestoreDefaults()
    {
        var d = TesseraSettings.CreateDefault();
        Save(d);
        return d;
    }

    public static string Serialize(TesseraSettings s) =>
        JsonSerializer.Serialize(s, TesseraJsonContext.Default.TesseraSettings);

    public static TesseraSettings? Deserialize(string json) =>
        JsonSerializer.Deserialize(json, TesseraJsonContext.Default.TesseraSettings);

    public IReadOnlyList<string> ListBackups()
    {
        if (!Directory.Exists(_backupDir)) return Array.Empty<string>();
        return Directory.GetFiles(_backupDir, "settings-*.json")
            .OrderByDescending(f => Path.GetFileName(f), StringComparer.Ordinal)
            .ToArray();
    }

    private static bool TryRead(string path, out TesseraSettings? settings, out string error)
    {
        settings = null;
        error = "";
        try
        {
            var json = File.ReadAllText(path);
            settings = Deserialize(json);
            if (settings is null) { error = "empty document"; return false; }
            Migrate(settings);
            settings.General ??= new();
            settings.LaunchPlacement ??= new();
            settings.LaunchPlacement.Exclusions ??= new();
            return true;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            error = ex.GetType().Name + ": " + ex.Message;
            return false;
        }
    }

    /// <summary>Schema migrations. Version 1 is the first; future versions add steps here.</summary>
    internal static void Migrate(TesseraSettings s)
    {
        if (s.SchemaVersion <= 0) s.SchemaVersion = 1;
        // if (s.SchemaVersion == 1) { ...; s.SchemaVersion = 2; }
    }

    private void WriteAtomic(TesseraSettings s)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        var tmp = _path + ".tmp";
        File.WriteAllText(tmp, Serialize(s));
        if (File.Exists(_path))
        {
            try { File.Replace(tmp, _path, null, ignoreMetadataErrors: true); return; }
            catch (PlatformNotSupportedException) { }
            catch (IOException) { }
        }
        File.Move(tmp, _path, overwrite: true);
    }

    private void BackupCurrentIfDifferent(string newContent)
    {
        try
        {
            if (!File.Exists(_path)) return;
            var current = File.ReadAllText(_path);
            if (current == newContent) return;
            Directory.CreateDirectory(_backupDir);
            var name = $"settings-{DateTime.UtcNow:yyyyMMdd-HHmmss-fff}.json";
            File.WriteAllText(Path.Combine(_backupDir, name), current);
            foreach (var old in ListBackups().Skip(MaxBackups))
                File.Delete(old);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _log.Warn("Could not write settings backup: " + ex.Message);
        }
    }

    private void PreserveCorrupt()
    {
        try
        {
            if (File.Exists(_path))
                File.Copy(_path, _path + $".corrupt-{DateTime.UtcNow:yyyyMMdd-HHmmss}", overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
