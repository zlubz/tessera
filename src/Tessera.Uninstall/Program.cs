using System.Diagnostics;
using Tessera.Platform;

namespace Tessera.Setup;

/// <summary>
/// Tessera.Uninstall.exe — removes Tessera for the current user and leaves Windows exactly as it was.
///   (no args)   interactive; relaunches itself from %TEMP% so the install folder can be deleted
///   /quiet      silent (keeps settings unless /purge)
///   /purge      also delete settings, backups and logs
/// Order matters for safety: stop Tessera → undo any journaled system changes (Tessera.Core --recover) →
/// remove autostart/shortcut/registration → delete files.
/// </summary>
public static class Program
{
    private const int BtnUninstall = 100;

    [STAThread]
    public static int Main(string[] args)
    {
        bool quiet = args.Any(a => a.Equals("/quiet", StringComparison.OrdinalIgnoreCase));
        bool purge = args.Any(a => a.Equals("/purge", StringComparison.OrdinalIgnoreCase));
        string? fromTempDir = null;
        for (int i = 0; i < args.Length - 1; i++)
            if (args[i].Equals("/fromtemp", StringComparison.OrdinalIgnoreCase)) fromTempDir = args[i + 1];

        string self = Environment.ProcessPath ?? "";
        string dir = fromTempDir ?? Path.GetDirectoryName(self) ?? InstallerCore.InstalledLocation() ?? AppPaths.DefaultInstallDir;
        nint icon = InstallerCore.LoadEmbeddedIcon("tessera.ico", 32);

        // Step 0: run from a temp copy, so this exe is not locked inside the folder being deleted.
        if (fromTempDir is null)
        {
            var temp = Path.Combine(Path.GetTempPath(), $"Tessera-uninstall-{Guid.NewGuid():N}.exe");
            File.Copy(self, temp, overwrite: true);
            var forward = string.Join(" ", args.Where(a => a.StartsWith('/')).Select(a => a)) + $" /fromtemp \"{dir}\"";
            Process.Start(new ProcessStartInfo(temp, forward) { UseShellExecute = false });
            return 0;
        }

        InstallerCore.Log($"Uninstall started. dir={dir} quiet={quiet} purge={purge}");
        try
        {
            if (!quiet)
            {
                var r = TaskDialog.Show(new TaskDialog.Options
                {
                    Instruction = "Uninstall Tessera?",
                    Content = "Tessera will be stopped and removed from your account. Any Windows change Tessera made is undone first.",
                    Icon = icon != 0 ? icon : TaskDialog.IconInformation,
                    IconIsHandle = icon != 0,
                    Buttons = new[] { (BtnUninstall, "Uninstall") },
                    CommonButtons = TaskDialog.TDCBF_CANCEL,
                    DefaultButton = TaskDialog.IDCANCEL,
                    Verification = "Also delete my Tessera settings and logs",
                    VerificationChecked = false,
                    CommandLinks = false,
                });
                if (r.Button != BtnUninstall) { InstallerCore.Log("Cancelled."); ScheduleSelfDelete(self); return 1602; }
                purge = r.VerificationChecked;
                TaskDialog.RunWithProgress("Removing Tessera…", "Stopping Tessera and restoring Windows settings.", icon, icon != 0,
                    () => Uninstall(dir, purge));
                TaskDialog.Show(new TaskDialog.Options
                {
                    Instruction = "Tessera was removed",
                    Content = purge ? "Tessera and its settings were removed." : "Tessera was removed. Your settings were kept in case you reinstall.",
                    Icon = icon != 0 ? icon : TaskDialog.IconInformation,
                    IconIsHandle = icon != 0,
                    CommonButtons = TaskDialog.TDCBF_CLOSE,
                    CommandLinks = false,
                });
            }
            else
            {
                Uninstall(dir, purge);
            }
            InstallerCore.Log("Uninstall finished.");
            ScheduleSelfDelete(self);
            return 0;
        }
        catch (Exception ex)
        {
            InstallerCore.Log("Uninstall failed: " + ex);
            if (!quiet)
                TaskDialog.Show(new TaskDialog.Options
                {
                    Instruction = "Tessera could not be fully removed",
                    Content = ex.Message,
                    Icon = TaskDialog.IconError,
                    CommonButtons = TaskDialog.TDCBF_CLOSE,
                    Expanded = "Details were written to " + InstallerCore.LogPath,
                    CommandLinks = false,
                });
            ScheduleSelfDelete(self);
            return 1603;
        }
    }

    private static void Uninstall(string dir, bool purge)
    {
        InstallerCore.StopRunningInstances(dir);

        // Independent recovery: undo anything a crashed run left behind, using the installed Core itself.
        var core = Path.Combine(dir, "Tessera.Core.exe");
        if (File.Exists(core))
        {
            try
            {
                using var p = Process.Start(new ProcessStartInfo(core, "--recover") { UseShellExecute = false, CreateNoWindow = true });
                if (p is not null && !p.WaitForExit(15_000)) { p.Kill(); InstallerCore.Log("--recover timed out."); }
                else InstallerCore.Log($"--recover exit code {p?.ExitCode}.");
            }
            catch (Exception ex) { InstallerCore.Log("--recover failed: " + ex.Message); }
        }

        InstallerCore.RemoveAutostartIfOurs(dir);
        try { if (File.Exists(InstallerCore.StartMenuShortcut)) File.Delete(InstallerCore.StartMenuShortcut); }
        catch (Exception ex) { InstallerCore.Log("Shortcut removal failed: " + ex.Message); }
        InstallerCore.UnregisterUninstall();

        // Safety: only delete a folder that looks like a Tessera install.
        if (File.Exists(Path.Combine(dir, "Tessera.Core.exe")) || File.Exists(Path.Combine(dir, "Tessera.Settings.exe")))
            InstallerCore.DeleteDirectoryWithRetry(dir);
        else
            InstallerCore.Log($"Skipped deleting {dir}: no Tessera files found there.");

        if (purge)
        {
            InstallerCore.DeleteDirectoryWithRetry(AppPaths.RoamingDir);
            InstallerCore.DeleteDirectoryWithRetry(AppPaths.LocalDir);
        }
    }

    private static void ScheduleSelfDelete(string self)
    {
        if (!self.StartsWith(Path.GetTempPath(), StringComparison.OrdinalIgnoreCase)) return;
        try
        {
            Process.Start(new ProcessStartInfo("cmd.exe", $"/c ping 127.0.0.1 -n 3 > nul & del /f /q \"{self}\"")
            { UseShellExecute = false, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden });
        }
        catch { /* a leftover file in %TEMP% is harmless */ }
    }
}
