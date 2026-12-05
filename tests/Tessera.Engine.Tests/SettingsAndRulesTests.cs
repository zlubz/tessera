using Tessera.Engine.Logging;
using Tessera.Engine.Origin;
using Tessera.Engine.Recovery;
using Tessera.Engine.Settings;

namespace Tessera.Engine.Tests;

public static class RuleTests
{
    [Test] public static void ProcessName_CaseInsensitive_ExeSuffixIgnored()
    {
        var r = new AppRule { ProcessName = "Chrome.EXE" };
        Assert.True(r.Matches("chrome", "Chrome_WidgetWin_1", "New Tab"));
        Assert.False(r.Matches("msedge", "Chrome_WidgetWin_1", "New Tab"));
    }

    [Test] public static void ClassAndTitleFilters()
    {
        var r = new AppRule { ProcessName = "*", WindowClass = "#32770", TitleContains = "save as" };
        Assert.True(r.Matches("notepad", "#32770", "Save As"));
        Assert.False(r.Matches("notepad", "#32770", "Open"));
        Assert.False(r.Matches("notepad", "Notepad", "Save As"));
    }

    [Test] public static void EmptyRule_MatchesNothing_DisabledRule_MatchesNothing()
    {
        Assert.False(new AppRule().Matches("x", "y", "z"));
        Assert.False(new AppRule { ProcessName = "x", Enabled = false }.Matches("x", "y", "z"));
    }

    [Test] public static void ShellClasses_NeverPlaced()
    {
        foreach (var c in new[] { "Shell_TrayWnd", "Shell_SecondaryTrayWnd", "Progman", "WorkerW", "Windows.UI.Core.CoreWindow", "#32768", "XamlExplorerHostIslandWindow" })
            Assert.True(WindowClassification.IsNeverPlaceClass(c), c);
        Assert.False(WindowClassification.IsNeverPlaceClass("Notepad"));
        Assert.False(WindowClassification.IsNeverPlaceClass("Chrome_WidgetWin_1"));
    }

    [Test] public static void ForegroundClassification()
    {
        Assert.Equal((SurfaceKind.WindowMonitor, InteractionSurface.Taskbar), WindowClassification.ClassifyForeground("Shell_SecondaryTrayWnd", "explorer"));
        Assert.Equal((SurfaceKind.CursorMonitor, InteractionSurface.Desktop), WindowClassification.ClassifyForeground("WorkerW", "explorer"));
        Assert.Equal((SurfaceKind.WindowMonitor, InteractionSurface.StartMenu), WindowClassification.ClassifyForeground("Windows.UI.Core.CoreWindow", "StartMenuExperienceHost"));
        Assert.Equal((SurfaceKind.WindowMonitor, InteractionSurface.Search), WindowClassification.ClassifyForeground("Windows.UI.Core.CoreWindow", "SearchHost"));
        Assert.Equal((SurfaceKind.WindowMonitor, InteractionSurface.FileExplorer), WindowClassification.ClassifyForeground("CabinetWClass", "explorer"));
        Assert.Equal(SurfaceKind.Ignore, WindowClassification.ClassifyForeground("XamlExplorerHostIslandWindow", "explorer").Kind);
        Assert.Equal((SurfaceKind.WindowMonitor, InteractionSurface.Application), WindowClassification.ClassifyForeground("Notepad", "notepad"));
    }

    [Test] public static void TesseraProcesses()
    {
        Assert.True(WindowClassification.IsTesseraProcess("Tessera.Core"));
        Assert.True(WindowClassification.IsTesseraProcess("Tessera.Settings"));
        Assert.True(WindowClassification.IsTesseraProcess("TesseraSetup"));
        Assert.False(WindowClassification.IsTesseraProcess("TesseraTestApp"), "test app must be placeable");
    }
}

public static class SettingsStoreTests
{
    private static string TempDir()
    {
        var d = Path.Combine(Path.GetTempPath(), "tessera-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(d);
        return d;
    }

    [Test] public static void MissingFile_GivesDefaults()
    {
        var store = new SettingsStore(Path.Combine(TempDir(), "settings.json"), NullLog.Instance);
        var s = store.Load();
        Assert.True(s.Enabled);
        Assert.True(s.LaunchPlacement.Enabled);
        Assert.Equal(PlacementMode.LaunchOrigin, s.LaunchPlacement.Mode);
    }

    [Test] public static void SaveLoad_RoundTrip()
    {
        var store = new SettingsStore(Path.Combine(TempDir(), "settings.json"), NullLog.Instance);
        var s = TesseraSettings.CreateDefault();
        s.LaunchPlacement.Mode = PlacementMode.CursorMonitor;
        s.LaunchPlacement.Style = Placement.PlacementStyle.Center;
        s.LaunchPlacement.Exclusions.Add(new AppRule { ProcessName = "obs64", Note = "test" });
        s.General.Theme = ThemePreference.Dark;
        store.Save(s);
        var l = store.Load();
        Assert.Equal(PlacementMode.CursorMonitor, l.LaunchPlacement.Mode);
        Assert.Equal(Placement.PlacementStyle.Center, l.LaunchPlacement.Style);
        Assert.Equal("obs64", l.LaunchPlacement.Exclusions[0].ProcessName);
        Assert.Equal(ThemePreference.Dark, l.General.Theme);
        Assert.True(File.ReadAllText(store.FilePath).Contains("\"cursorMonitor\"") || File.ReadAllText(store.FilePath).Contains("\"CursorMonitor\""), "enums as strings");
    }

    [Test] public static void Corrupt_RecoversFromNewestBackup()
    {
        var store = new SettingsStore(Path.Combine(TempDir(), "settings.json"), NullLog.Instance);
        var s = TesseraSettings.CreateDefault();
        s.LaunchPlacement.Mode = PlacementMode.CursorMonitor;
        store.Save(s);
        s.LaunchPlacement.Mode = PlacementMode.StartMenuOnly;
        store.Save(s);          // backs up the CursorMonitor version
        File.WriteAllText(store.FilePath, "{ this is not json");
        var log = new MemoryLog();
        var recovered = new SettingsStore(store.FilePath, log).Load();
        Assert.Equal(PlacementMode.CursorMonitor, recovered.LaunchPlacement.Mode);
        Assert.True(log.Lines.Any(l => l.Contains("Recovered settings from backup")));
        Assert.True(Directory.GetFiles(Path.GetDirectoryName(store.FilePath)!, "settings.json.corrupt-*").Length == 1, "corrupt file preserved");
        // The live file is valid again.
        Assert.NotNull(SettingsStore.Deserialize(File.ReadAllText(store.FilePath)));
    }

    [Test] public static void Corrupt_NoBackups_GivesDefaults()
    {
        var path = Path.Combine(TempDir(), "settings.json");
        File.WriteAllText(path, "garbage");
        var s = new SettingsStore(path, NullLog.Instance).Load();
        Assert.Equal(PlacementMode.LaunchOrigin, s.LaunchPlacement.Mode);
    }

    [Test] public static void Backups_AreCapped()
    {
        var store = new SettingsStore(Path.Combine(TempDir(), "settings.json"), NullLog.Instance);
        var s = TesseraSettings.CreateDefault();
        for (int i = 0; i < 25; i++)
        {
            s.LaunchPlacement.NewProcessWindowSeconds = 10 + i;
            store.Save(s);
            Thread.Sleep(2); // distinct millisecond timestamps
        }
        Assert.Equal(SettingsStore.MaxBackups, store.ListBackups().Count);
    }

    [Test] public static void UnchangedSave_DoesNotCreateBackup()
    {
        var store = new SettingsStore(Path.Combine(TempDir(), "settings.json"), NullLog.Instance);
        var s = TesseraSettings.CreateDefault();
        store.Save(s); store.Save(s); store.Save(s);
        Assert.Equal(0, store.ListBackups().Count);
    }

    [Test] public static void RestoreDefaults()
    {
        var store = new SettingsStore(Path.Combine(TempDir(), "settings.json"), NullLog.Instance);
        var s = TesseraSettings.CreateDefault();
        s.Enabled = false;
        s.LaunchPlacement.Exclusions.Add(new AppRule { ProcessName = "x" });
        store.Save(s);
        var d = store.RestoreDefaults();
        Assert.True(d.Enabled);
        Assert.Equal(0, store.Load().LaunchPlacement.Exclusions.Count);
        Assert.Equal(1, store.ListBackups().Count);
    }

    [Test] public static void UnknownPropertiesAndComments_Tolerated()
    {
        var path = Path.Combine(TempDir(), "settings.json");
        File.WriteAllText(path, "{ // comment\n \"schemaVersion\": 1, \"futureThing\": 5, \"launchPlacement\": { \"mode\": \"cursorMonitor\", }, }");
        var s = new SettingsStore(path, NullLog.Instance).Load();
        Assert.Equal(PlacementMode.CursorMonitor, s.LaunchPlacement.Mode);
    }

    [Test] public static void OriginOptions_Clamped()
    {
        var lp = new LaunchPlacementSettings { NewProcessWindowSeconds = -5, MaxInteractionAgeSeconds = 999_999 };
        var o = lp.ToOriginOptions();
        Assert.Equal(1000, o.NewProcessWindowMs);
        Assert.Equal(3_600_000, o.MaxInteractionAgeMs);
    }
}

public static class RecoveryJournalTests
{
    private static string TempFile() => Path.Combine(Path.GetTempPath(), "tessera-journal-" + Guid.NewGuid().ToString("N"), "journal.json");

    [Test] public static void CleanSession_NothingToRecoverNextTime()
    {
        var path = TempFile();
        var j = new RecoveryJournal(path, NullLog.Instance);
        int undone = 0;
        j.RegisterHandler("x", _ => { undone++; return true; });
        Assert.False(j.BeginSession(1).PreviousRunUnclean);
        j.Add("x", new() { ["k"] = "v" });
        j.EndSession();
        Assert.Equal(1, undone); // undone at normal shutdown
        var j2 = new RecoveryJournal(path, NullLog.Instance);
        j2.RegisterHandler("x", _ => { undone++; return true; });
        Assert.False(j2.BeginSession(2).PreviousRunUnclean);
        Assert.Equal(1, undone);
    }

    [Test] public static void Crash_EntriesUndoneInReverseOrderOnNextStart()
    {
        var path = TempFile();
        var j = new RecoveryJournal(path, NullLog.Instance);
        j.BeginSession(1);
        j.Add("x", new() { ["n"] = "1" });
        j.Add("x", new() { ["n"] = "2" });
        // simulate crash: no EndSession
        var order = new List<string>();
        var j2 = new RecoveryJournal(path, NullLog.Instance);
        j2.RegisterHandler("x", e => { order.Add(e.Data["n"]); return true; });
        var res = j2.BeginSession(2);
        Assert.True(res.PreviousRunUnclean);
        Assert.Equal(2, res.EntriesUndone);
        Assert.Equal("2,1", string.Join(",", order));
    }

    [Test] public static void Crash_WithNoEntries_StillDetected()
    {
        var path = TempFile();
        new RecoveryJournal(path, NullLog.Instance).BeginSession(1);
        var res = new RecoveryJournal(path, NullLog.Instance).BeginSession(2);
        Assert.True(res.PreviousRunUnclean);
        Assert.Equal(0, res.EntriesFound);
    }

    [Test] public static void RecoverOnly_ClearsEntries_AndReportsCrash()
    {
        var path = TempFile();
        var j = new RecoveryJournal(path, NullLog.Instance);
        j.BeginSession(1);
        j.Add("x", new());
        var j2 = new RecoveryJournal(path, NullLog.Instance);
        j2.RegisterHandler("x", _ => true);
        var res = j2.RecoverOnly();
        Assert.True(res.PreviousRunUnclean);
        Assert.Equal(1, res.EntriesUndone);
        Assert.Equal(0, new RecoveryJournal(path, NullLog.Instance).RecoverOnly().EntriesFound);
    }

    [Test] public static void MissingHandler_CountsAsFailed()
    {
        var path = TempFile();
        var j = new RecoveryJournal(path, NullLog.Instance);
        j.BeginSession(1);
        j.Add("unknown-kind", new());
        var res = new RecoveryJournal(path, NullLog.Instance).BeginSession(2);
        Assert.Equal(1, res.EntriesFailed);
    }

    [Test] public static void ExitKinds_AreDistinguished()
    {
        // First start: nothing known.
        var path = TempFile();
        Assert.Equal(PreviousExit.None, new RecoveryJournal(path, NullLog.Instance).BeginSession(1).PreviousExit);

        // Terminated (Task Manager / power loss): the session was never closed and no crash was recorded.
        var r = new RecoveryJournal(path, NullLog.Instance).BeginSession(2);
        Assert.Equal(PreviousExit.Terminated, r.PreviousExit);

        // Crash: the crash handler ran.
        var j = new RecoveryJournal(path, NullLog.Instance);
        j.BeginSession(3);
        j.MarkCrashed("InvalidOperationException");
        r = new RecoveryJournal(path, NullLog.Instance).BeginSession(4);
        Assert.Equal(PreviousExit.Crashed, r.PreviousExit);
        Assert.Equal("InvalidOperationException", r.PreviousDetail);

        // Orderly exits (user, installer/uninstaller, sign-out) are clean and carry their reason.
        foreach (var reason in new[] { "user-exit", "installer", "sign-out" })
        {
            var k = new RecoveryJournal(path, NullLog.Instance);
            k.BeginSession(5);
            k.EndSession(reason);
            var next = new RecoveryJournal(path, NullLog.Instance).BeginSession(6);
            Assert.Equal(PreviousExit.Clean, next.PreviousExit, reason);
            Assert.Equal(reason, next.PreviousDetail);
            Assert.False(next.PreviousRunUnclean);
            new RecoveryJournal(path, NullLog.Instance).EndSession(); // tidy for the next iteration
        }
    }

    [Test] public static void MarkCrashed_UndoesWhatItCan_KeepsTheRest()
    {
        var path = TempFile();
        var j = new RecoveryJournal(path, NullLog.Instance);
        j.RegisterHandler("ok", _ => true);
        j.RegisterHandler("stuck", _ => false);
        j.BeginSession(1);
        j.Add("ok", new());
        j.Add("stuck", new());
        j.MarkCrashed("X");
        Assert.Equal(1, j.Count);
        var next = new RecoveryJournal(path, NullLog.Instance);
        int calls = 0;
        next.RegisterHandler("stuck", _ => { calls++; return true; });
        var res = next.BeginSession(2);
        Assert.Equal(PreviousExit.Crashed, res.PreviousExit);
        Assert.Equal(1, calls);
    }

    [Test] public static void Remove_DeletesEntry()
    {
        var j = new RecoveryJournal(TempFile(), NullLog.Instance);
        j.BeginSession(1);
        var e = j.Add("x", new());
        Assert.Equal(1, j.Count);
        j.Remove(e.Id);
        Assert.Equal(0, j.Count);
    }
}

public static class LogTests
{
    [Test] public static void FileLog_RespectsLevel_AndRotates()
    {
        var dir = Path.Combine(Path.GetTempPath(), "tessera-log-" + Guid.NewGuid().ToString("N"));
        using var log = new FileLog(dir) { Level = LogLevel.Info };
        log.Write(LogLevel.Debug, "hidden");
        log.Write(LogLevel.Info, "shown");
        log.Dispose();
        var text = File.ReadAllText(Path.Combine(dir, "tessera.log"));
        Assert.True(text.Contains("shown")); Assert.False(text.Contains("hidden"));

        using var big = new FileLog(dir) { Level = LogLevel.Info };
        var line = new string('x', 1000);
        for (int i = 0; i < 2500; i++) big.Write(LogLevel.Info, line);
        big.Dispose();
        Assert.True(File.Exists(Path.Combine(dir, "tessera.1.log")), "rotated");
        Assert.True(Directory.GetFiles(dir, "tessera*.log").Length <= 5, "capped");
    }
}

public static class DiagnosticsFormatterTests
{
    [Test] public static void Text_ContainsKeyFacts()
    {
        var r = new Diagnostics.DiagnosticsReport
        {
            TesseraVersion = "0.1.0",
            Os = new() { ProductName = "Windows 11 Pro", DisplayVersion = "25H2", Build = 26200, Revision = 7000, Architecture = "X64" },
            Monitors =
            {
                new() { Index = 1, DeviceName = @"\\.\DISPLAY1", IsPrimary = true, Width = 2560, Height = 1440, RefreshHz = 164.999, ScalePercent = 150, Dpi = 144, Orientation = "Landscape", BitsPerPixel = 32 },
                new() { Index = 2, DeviceName = @"\\.\DISPLAY2", Width = 1080, Height = 1920, RefreshHz = 60, ScalePercent = 100, Dpi = 96, Orientation = "Portrait", BitsPerPixel = 32 },
            },
        };
        var t = Diagnostics.DiagnosticsFormatter.ToText(r);
        Assert.True(t.Contains("build 26200.7000"), t);
        Assert.True(t.Contains("[PRIMARY]"));
        Assert.True(t.Contains("2560x1440 @ 164.999 Hz, 150% scale"), t);
        Assert.True(t.Contains("Portrait"));
    }
}

public static class PrivacyTests
{
    [Test] public static void Redacts_ProfilePath_UserName_Machine()
    {
        string text = @"Settings: C:\Users\Zee\AppData\Roaming\Tessera\settings.json; other D:\Users\zee\x; json ""C:\\Users\\Zee\\AppData""; host ZEE-DESKTOP crashed";
        var r = Diagnostics.Privacy.Redact(text, @"C:\Users\Zee", "Zee", "ZEE-DESKTOP");
        Assert.False(r.Contains("Zee", StringComparison.OrdinalIgnoreCase), r);
        Assert.True(r.Contains(@"%USERPROFILE%\AppData\Roaming"), r);
        Assert.True(r.Contains(@"D:\Users\<user>\x"), r);
        Assert.True(r.Contains("<computer>"), r);
    }

    [Test] public static void ShortOrCommonWords_NotMangled()
    {
        // A user named "app" must not turn every "app" in the text into <user>; only path segments are replaced.
        var r = Diagnostics.Privacy.Redact(@"the app opened C:\Users\app\file", @"C:\Users\app", "app", null);
        Assert.True(r.StartsWith("the app opened"), r);
        Assert.True(r.Contains("%USERPROFILE%"), r);
    }
}
