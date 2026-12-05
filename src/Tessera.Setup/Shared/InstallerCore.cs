using System.Buffers.Binary;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using Microsoft.Win32;
using Tessera.Platform;

namespace Tessera.Setup;

/// <summary>Install/uninstall operations shared by Tessera.Setup and Tessera.Uninstall. Per-user only, never elevated.</summary>
public static unsafe partial class InstallerCore
{
    public const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\Tessera";
    public const string Publisher = "Tessera contributors";
    public const string ProjectUrl = "https://github.com/zlubz/tessera";

    public static string StartMenuShortcut =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "Tessera.lnk");

    private static readonly string LogFile = Path.Combine(Path.GetTempPath(), "Tessera-setup.log");

    public static void Log(string m)
    {
        try { File.AppendAllText(LogFile, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {m}{Environment.NewLine}"); } catch { }
    }

    public static string LogPath => LogFile;

    // ---------- registration ----------

    public static string? InstalledVersion()
    {
        using var k = Registry.CurrentUser.OpenSubKey(UninstallKey);
        return k?.GetValue("DisplayVersion") as string;
    }

    public static string? InstalledLocation()
    {
        using var k = Registry.CurrentUser.OpenSubKey(UninstallKey);
        return k?.GetValue("InstallLocation") as string;
    }

    public static void RegisterUninstall(string dir, string version, long sizeBytes)
    {
        using var k = Registry.CurrentUser.CreateSubKey(UninstallKey);
        var uninstaller = Path.Combine(dir, "Tessera.Uninstall.exe");
        k.SetValue("DisplayName", "Tessera");
        k.SetValue("DisplayVersion", version);
        k.SetValue("Publisher", Publisher);
        k.SetValue("DisplayIcon", Path.Combine(dir, "Tessera.Settings.exe") + ",0");
        k.SetValue("InstallLocation", dir);
        k.SetValue("UninstallString", $"\"{uninstaller}\"");
        k.SetValue("QuietUninstallString", $"\"{uninstaller}\" /quiet");
        k.SetValue("URLInfoAbout", ProjectUrl);
        k.SetValue("HelpLink", ProjectUrl + "/issues");
        k.SetValue("InstallDate", DateTime.Now.ToString("yyyyMMdd"));
        k.SetValue("NoModify", 1, RegistryValueKind.DWord);
        k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
        k.SetValue("EstimatedSize", (int)Math.Min(int.MaxValue, sizeBytes / 1024), RegistryValueKind.DWord);
    }

    public static void UnregisterUninstall() => Registry.CurrentUser.DeleteSubKeyTree(UninstallKey, throwOnMissingSubKey: false);

    /// <summary>Removes the Run value only if it points into <paramref name="dir"/> (never someone else's entry).</summary>
    public static void RemoveAutostartIfOurs(string dir)
    {
        var cmd = Autostart.CurrentCommand();
        if (cmd is not null && cmd.Contains(dir, StringComparison.OrdinalIgnoreCase)) Autostart.Disable();
    }

    // ---------- processes ----------

    /// <summary>Stops Tessera processes running from <paramref name="dir"/>: polite exit first, then terminate.</summary>
    public static void StopRunningInstances(string dir)
    {
        if (CoreLink.IsRunning)
        {
            Log("Asking Tessera.Core to exit.");
            CoreLink.RequestExitAndWait(8000, CoreLink.Command.ExitForInstaller);
        }
        foreach (var name in new[] { "Tessera.Settings", "Tessera.Core" })
        {
            foreach (var p in Process.GetProcessesByName(name))
            {
                try
                {
                    string? path = null;
                    try { path = p.MainModule?.FileName; } catch { }
                    if (path is not null && !path.StartsWith(dir, StringComparison.OrdinalIgnoreCase)) continue;
                    if (name == "Tessera.Settings" && p.CloseMainWindow() && p.WaitForExit(3000)) continue;
                    if (!p.HasExited) { Log($"Terminating {name} ({p.Id})."); p.Kill(); p.WaitForExit(3000); }
                }
                catch (Exception ex) { Log($"Could not stop {name}: {ex.Message}"); }
                finally { p.Dispose(); }
            }
        }
    }

    // ---------- files ----------

    public static void DeleteDirectoryWithRetry(string dir, int attempts = 10)
    {
        for (int i = 0; i < attempts; i++)
        {
            try
            {
                if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
                return;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Log($"Delete {dir} attempt {i + 1}: {ex.Message}");
                Thread.Sleep(400);
            }
        }
        if (Directory.Exists(dir)) throw new InstallerException($"Could not remove {dir}. Close any program using it and try again.");
    }

    public static void ReplaceFileWithRetry(string source, string dest, int attempts = 15)
    {
        for (int i = 0; ; i++)
        {
            try { File.Copy(source, dest, overwrite: true); return; }
            catch (Exception ex) when ((ex is IOException or UnauthorizedAccessException) && i < attempts)
            {
                Log($"Copy to {dest} attempt {i + 1}: {ex.Message}");
                Thread.Sleep(400);
            }
        }
    }

    public static long DirectorySize(string dir) =>
        Directory.Exists(dir) ? new DirectoryInfo(dir).EnumerateFiles("*", SearchOption.AllDirectories).Sum(f => f.Length) : 0;

    // ---------- shortcut (IShellLinkW via source-generated COM) ----------

    [LibraryImport("ole32.dll")]
    private static partial int CoInitializeEx(nint pvReserved, uint dwCoInit);

    [LibraryImport("ole32.dll")]
    private static partial int CoCreateInstance(in Guid rclsid, nint pUnkOuter, uint dwClsContext, in Guid riid, out nint ppv);

    private static readonly Guid CLSID_ShellLink = new("00021401-0000-0000-C000-000000000046");

    public static void CreateShortcut(string lnkPath, string target, string workingDir, string description, string iconPath)
    {
        CoInitializeEx(0, 2 /* COINIT_APARTMENTTHREADED */);
        int hr = CoCreateInstance(CLSID_ShellLink, 0, 1 /* CLSCTX_INPROC_SERVER */, typeof(IShellLinkW).GUID, out nint p);
        if (hr != 0) throw new InstallerException($"Could not create shortcut (0x{hr:X8}).");
        var cw = new StrategyBasedComWrappers();
        var obj = cw.GetOrCreateObjectForComInstance(p, CreateObjectFlags.None);
        Marshal.Release(p);
        var link = (IShellLinkW)obj;
        link.SetPath(target);
        link.SetWorkingDirectory(workingDir);
        link.SetDescription(description);
        link.SetIconLocation(iconPath, 0);
        Directory.CreateDirectory(Path.GetDirectoryName(lnkPath)!);
        ((IPersistFile)obj).Save(lnkPath, 1);
    }

    // ---------- icon ----------

    /// <summary>Loads a size-appropriate HICON from an embedded .ico resource.</summary>
    public static nint LoadEmbeddedIcon(string resourceName, int size)
    {
        using var s = typeof(InstallerCore).Assembly.GetManifestResourceStream(resourceName);
        if (s is null) return 0;
        var data = new byte[s.Length];
        s.ReadExactly(data);
        int count = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(4));
        int best = -1, bestSize = int.MaxValue;
        for (int i = 0; i < count; i++)
        {
            int w = data[6 + i * 16] == 0 ? 256 : data[6 + i * 16];
            if (w >= size && w < bestSize) { best = i; bestSize = w; }
        }
        if (best < 0) best = count - 1;
        int e = 6 + best * 16;
        int len = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(e + 8));
        int off = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(e + 12));
        fixed (byte* pb = &data[off])
            return Native.CreateIconFromResourceEx(pb, (uint)len, true, 0x00030000, size, size, 0);
    }
}

[GeneratedComInterface(StringMarshalling = StringMarshalling.Utf16)]
[Guid("000214F9-0000-0000-C000-000000000046")]
internal partial interface IShellLinkW
{
    void GetPath(nint pszFile, int cch, nint pfd, uint fFlags);
    void GetIDList(out nint ppidl);
    void SetIDList(nint pidl);
    void GetDescription(nint pszName, int cch);
    void SetDescription(string pszName);
    void GetWorkingDirectory(nint pszDir, int cch);
    void SetWorkingDirectory(string pszDir);
    void GetArguments(nint pszArgs, int cch);
    void SetArguments(string pszArgs);
    void GetHotkey(out ushort pwHotkey);
    void SetHotkey(ushort wHotkey);
    void GetShowCmd(out int piShowCmd);
    void SetShowCmd(int iShowCmd);
    void GetIconLocation(nint pszIconPath, int cch, out int piIcon);
    void SetIconLocation(string pszIconPath, int iIcon);
    void SetRelativePath(string pszPathRel, uint dwReserved);
    void Resolve(nint hwnd, uint fFlags);
    void SetPath(string pszFile);
}

[GeneratedComInterface(StringMarshalling = StringMarshalling.Utf16)]
[Guid("0000010b-0000-0000-C000-000000000046")]
internal partial interface IPersistFile
{
    void GetClassID(out Guid pClassID);   // IPersist
    [PreserveSig] int IsDirty();
    void Load(string pszFileName, uint dwMode);
    void Save(string pszFileName, int fRemember);
    void SaveCompleted(string pszFileName);
    void GetCurFile(out nint ppszFileName);
}
