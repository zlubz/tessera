using System.Diagnostics;
using System.IO.Compression;
using Tessera.Platform;

namespace Tessera.Setup;

/// <summary>
/// TesseraSetup.exe — per-user installer (no administrator rights).
///   (no args)        interactive install / update
///   /quiet           silent install with autostart
///   /quiet /noautostart
///   /dir=PATH        custom install folder (default %LOCALAPPDATA%\Programs\Tessera)
/// </summary>
public static class Program
{
    private const int BtnInstall = 100, BtnOpenSettings = 200, BtnFinish = 201;

    [STAThread]
    public static int Main(string[] args)
    {
        bool quiet = args.Any(a => a.Equals("/quiet", StringComparison.OrdinalIgnoreCase) || a.Equals("/silent", StringComparison.OrdinalIgnoreCase));
        bool autostart = !args.Any(a => a.Equals("/noautostart", StringComparison.OrdinalIgnoreCase));
        string dir = args.FirstOrDefault(a => a.StartsWith("/dir=", StringComparison.OrdinalIgnoreCase))?[5..].Trim('"')
                     ?? InstallerCore.InstalledLocation() ?? AppPaths.DefaultInstallDir;
        string version = AppPaths.Version;
        nint icon = InstallerCore.LoadEmbeddedIcon("tessera.ico", 32);
        InstallerCore.Log($"Setup {version} started. quiet={quiet} dir={dir}");

        try
        {
            if (!quiet)
            {
                var installed = InstallerCore.InstalledVersion();
                var r = TaskDialog.Show(new TaskDialog.Options
                {
                    Instruction = installed is null ? $"Install Tessera {version}" : $"Update Tessera {installed} to {version}",
                    Content = "Free, open-source multi-monitor manager for Windows 11.\n\n" +
                              "Tessera is installed for your account only and never needs administrator rights.\n" +
                              $"Location: {dir}",
                    Icon = icon != 0 ? icon : TaskDialog.IconInformation,
                    IconIsHandle = icon != 0,
                    Buttons = new[] { (BtnInstall, installed is null ? "Install\nInstall Tessera and start it now" : "Update\nReplace the installed version and restart Tessera") },
                    CommonButtons = TaskDialog.TDCBF_CANCEL,
                    DefaultButton = BtnInstall,
                    Verification = "Start Tessera automatically when I sign in",
                    VerificationChecked = autostart,
                    Footer = "MIT License · no ads, subscriptions or accounts",
                });
                if (r.Button != BtnInstall) { InstallerCore.Log("Cancelled."); return 1602; }
                autostart = r.VerificationChecked;
                TaskDialog.RunWithProgress("Installing Tessera…", "Copying files and registering Tessera for your account.",
                    icon, icon != 0, () => Install(dir, version, autostart));
            }
            else
            {
                Install(dir, version, autostart);
            }

            StartCore(dir);

            if (!quiet)
            {
                var done = TaskDialog.Show(new TaskDialog.Options
                {
                    Instruction = "Tessera is installed and running",
                    Content = "Tessera runs quietly in the notification area at the right end of the taskbar " +
                              "(click ^ if you don't see its icon).\n\nApps you launch now open on the monitor you launched them from.",
                    Icon = icon != 0 ? icon : TaskDialog.IconInformation,
                    IconIsHandle = icon != 0,
                    Buttons = new[] { (BtnOpenSettings, "Open Tessera settings"), (BtnFinish, "Finish") },
                    DefaultButton = BtnFinish,
                });
                if (done.Button == BtnOpenSettings)
                    Process.Start(new ProcessStartInfo(Path.Combine(dir, "Tessera.Settings.exe")) { UseShellExecute = false, WorkingDirectory = dir });
            }
            InstallerCore.Log("Install finished.");
            return 0;
        }
        catch (Exception ex)
        {
            InstallerCore.Log("Install failed: " + ex);
            if (!quiet)
            {
                TaskDialog.Show(new TaskDialog.Options
                {
                    Instruction = "Tessera could not be installed",
                    Content = ex.Message + "\n\nNothing on your system was changed that Tessera cannot undo. You can run the installer again.",
                    Icon = TaskDialog.IconError,
                    CommonButtons = TaskDialog.TDCBF_CLOSE,
                    Expanded = "Details were written to " + InstallerCore.LogPath,
                    CommandLinks = false,
                });
            }
            return 1603;
        }
    }

    private static void Install(string dir, string version, bool autostart)
    {
        using var payload = typeof(Program).Assembly.GetManifestResourceStream("payload.zip")
            ?? throw new InstallerException("This installer has no application files (development build).");

        InstallerCore.StopRunningInstances(dir);

        // Extract to a staging folder first so a failed extraction never leaves a half-updated install.
        var staging = Path.Combine(Path.GetTempPath(), "Tessera-staging-" + Guid.NewGuid().ToString("N"));
        try
        {
            ZipFile.ExtractToDirectory(payload, staging, overwriteFiles: true);
            if (!File.Exists(Path.Combine(staging, "Tessera.Core.exe")))
                throw new InstallerException("The installer payload is incomplete.");

            Directory.CreateDirectory(dir);
            foreach (var src in Directory.EnumerateFiles(staging, "*", SearchOption.AllDirectories))
            {
                var rel = Path.GetRelativePath(staging, src);
                var dst = Path.Combine(dir, rel);
                Directory.CreateDirectory(Path.GetDirectoryName(dst)!);
                InstallerCore.ReplaceFileWithRetry(src, dst);
            }
        }
        finally
        {
            try { Directory.Delete(staging, recursive: true); } catch { }
        }

        InstallerCore.RegisterUninstall(dir, version, InstallerCore.DirectorySize(dir));
        InstallerCore.CreateShortcut(InstallerCore.StartMenuShortcut, Path.Combine(dir, "Tessera.Settings.exe"), dir,
            "Tessera multi-monitor manager", Path.Combine(dir, "Tessera.Settings.exe"));

        var core = Path.Combine(dir, "Tessera.Core.exe");
        if (autostart) Autostart.Enable(core); else InstallerCore.RemoveAutostartIfOurs(dir);
        InstallerCore.Log($"Installed {version} to {dir} (autostart={autostart}).");
    }

    private static void StartCore(string dir)
    {
        var core = Path.Combine(dir, "Tessera.Core.exe");
        if (File.Exists(core) && !CoreLink.IsRunning)
            Process.Start(new ProcessStartInfo(core) { UseShellExecute = false, WorkingDirectory = dir });
    }
}
