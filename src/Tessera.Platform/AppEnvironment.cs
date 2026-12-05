using Microsoft.Win32;

namespace Tessera.Platform;

/// <summary>Well-known paths and names shared by every Tessera process.</summary>
public static class AppPaths
{
    public static string RoamingDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Tessera");
    public static string LocalDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Tessera");
    public static string SettingsFile => Path.Combine(RoamingDir, "settings.json");
    public static string LogDir => Path.Combine(LocalDir, "logs");
    public static string StateDir => Path.Combine(LocalDir, "state");
    public static string RecoveryJournalFile => Path.Combine(StateDir, "recovery-journal.json");
    public static string DefaultInstallDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Tessera");

    public static string AppDir => AppContext.BaseDirectory;
    public static string CoreExe => Path.Combine(AppDir, "Tessera.Core.exe");
    public static string SettingsExe => Path.Combine(AppDir, "Tessera.Settings.exe");

    public static string Version =>
        typeof(AppPaths).Assembly.GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false)
            .OfType<System.Reflection.AssemblyInformationalVersionAttribute>().FirstOrDefault()?.InformationalVersion?.Split('+')[0] ?? "0.0.0";
}

/// <summary>Start-with-Windows via HKCU\...\Run (no admin; visible in Task Manager → Startup apps).</summary>
public static class Autostart
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "Tessera";

    public static bool IsEnabled()
    {
        using var k = Registry.CurrentUser.OpenSubKey(RunKey);
        return k?.GetValue(ValueName) is string s && s.Length > 0;
    }

    public static string? CurrentCommand()
    {
        using var k = Registry.CurrentUser.OpenSubKey(RunKey);
        return k?.GetValue(ValueName) as string;
    }

    public static void Enable(string coreExePath)
    {
        using var k = Registry.CurrentUser.CreateSubKey(RunKey);
        k.SetValue(ValueName, $"\"{coreExePath}\" --autostart", RegistryValueKind.String);
    }

    public static void Disable()
    {
        using var k = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
        if (k?.GetValue(ValueName) is not null) k.DeleteValue(ValueName, throwOnMissingValue: false);
    }
}

/// <summary>Talks to a running Tessera.Core via its hidden host window (no polling, no sockets).</summary>
public static class CoreLink
{
    public const string HostWindowClass = "Tessera.Core.HostWindow";
    public const string CommandMessageName = "Tessera.Command.v1";

    public enum Command : uint
    {
        ReloadSettings = 1,
        Exit = 2,
        OpenSettings = 3,
        CreateDiagnostics = 4,
        /// <summary>Exit requested by the installer or uninstaller (recorded as a clean "installer" exit).</summary>
        ExitForInstaller = 5,
        /// <summary>Test hook: crash on purpose so crash recovery can be verified (Tessera.Core --simulate-crash).</summary>
        SimulateCrash = 99,
    }

    public static nint FindCore() => Native.FindWindow(HostWindowClass, null);

    public static bool IsRunning => FindCore() != 0;

    public static bool Send(Command c)
    {
        var hwnd = FindCore();
        if (hwnd == 0) return false;
        uint msg = Native.RegisterWindowMessage(CommandMessageName);
        return Native.PostMessage(hwnd, msg, (nuint)(uint)c, 0);
    }

    /// <summary>Asks Core to exit and waits for its window to disappear.</summary>
    public static bool RequestExitAndWait(int timeoutMs, Command command = Command.Exit)
    {
        if (!Send(command)) return true;
        var sw = System.Diagnostics.Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < timeoutMs)
        {
            if (FindCore() == 0) return true;
            Thread.Sleep(100);
        }
        return FindCore() == 0;
    }
}

/// <summary>Theme facts from the registry.</summary>
public static class SystemTheme
{
    private const string Personalize = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";

    /// <summary>True when the taskbar / notification area uses the dark theme.</summary>
    public static bool SystemUsesDark()
    {
        using var k = Registry.CurrentUser.OpenSubKey(Personalize);
        return k?.GetValue("SystemUsesLightTheme") is int v && v == 0;
    }

    public static bool AppsUseDark()
    {
        using var k = Registry.CurrentUser.OpenSubKey(Personalize);
        return k?.GetValue("AppsUseLightTheme") is int v && v == 0;
    }
}
