using System.IO;
using System.Windows;

namespace Tessera.Settings;

/// <summary>
/// Settings-app log (%LOCALAPPDATA%\Tessera\logs\settings.log): startup stages and every unhandled exception, so a
/// window that fails to appear always leaves evidence. Deliberately dependency-free (no Engine/Platform calls) so it
/// works even if those fail to load.
/// </summary>
public static class StartupLog
{
    public static readonly string Path = System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Tessera", "logs", "settings.log");

    private static readonly object Gate = new();
    private static int s_fatalShown;

    public static void Write(string message)
    {
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!);
                var fi = new FileInfo(Path);
                if (fi.Exists && fi.Length > 512_000) File.Move(Path, Path + ".old", overwrite: true);
                File.AppendAllText(Path, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} [pid {Environment.ProcessId}] {message}{Environment.NewLine}");
            }
        }
        catch { /* logging must never throw */ }
    }

    /// <summary>Logs a fatal error and tells the user (once) instead of failing silently.</summary>
    public static void Fatal(string where, Exception ex)
    {
        Write($"FATAL in {where}: {ex}");
        if (Interlocked.Exchange(ref s_fatalShown, 1) != 0) return;
        try
        {
            MessageBox.Show(
                $"Tessera Settings could not start.\n\n{ex.GetType().Name}: {ex.Message}\n\nDetails were saved to:\n{Path}",
                "Tessera", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        catch { }
    }
}
