using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Navigation;
using System.Windows.Threading;
using Tessera.Engine.Diagnostics;
using Tessera.Engine.Logging;
using Tessera.Engine.Settings;
using Tessera.Platform;

namespace Tessera.Settings;

public partial class MainWindow : Window
{
    private readonly SettingsStore _store;
    private readonly SettingsViewModel _vm;
    private readonly DispatcherTimer _saveTimer;
    private readonly DispatcherTimer _statusTimer;
    private bool _loadingCombos;

    public MainWindow()
    {
        InitializeComponent();
        _store = new SettingsStore(AppPaths.SettingsFile, NullLog.Instance);
        _vm = new SettingsViewModel(_store.Load());
        _vm.Changed += ScheduleSave;
        DataContext = _vm;
        App.ApplyTheme(_vm.Theme);

        _saveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
        _saveTimer.Tick += (_, _) => { _saveTimer.Stop(); SaveNow(); };

        // Status refresh only while this window is open (the Settings app exits when closed).
        _statusTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        _statusTimer.Tick += (_, _) => RefreshStatus();
        _statusTimer.Start();

        VersionText.Text = "Version " + AppPaths.Version;
        AboutVersion.Text = "Version " + AppPaths.Version;
        SyncCombos();
        Nav.SelectedIndex = 0;
        RefreshStatus();
        Closing += (_, _) => { if (_saveTimer.IsEnabled) { _saveTimer.Stop(); SaveNow(); } };
    }

    public void BringToFront()
    {
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Show();
        Activate();
        Topmost = true;
        Topmost = false;
        Focus();
    }

    // ---------- saving ----------

    private void ScheduleSave()
    {
        _saveTimer.Stop();
        _saveTimer.Start();
    }

    private void SaveNow()
    {
        try
        {
            _store.Save(_vm.Model);
            CoreLink.Send(CoreLink.Command.ReloadSettings);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Settings could not be saved: " + ex.Message, "Tessera", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void SyncCombos()
    {
        _loadingCombos = true;
        SelectByTag(ThemeCombo, _vm.Theme.ToString());
        SelectByTag(LogLevelCombo, _vm.LogLevel.ToString());
        _loadingCombos = false;
    }

    private static void SelectByTag(ComboBox combo, string tag)
    {
        foreach (var item in combo.Items.OfType<ComboBoxItem>())
            if ((item.Tag as string) == tag) { combo.SelectedItem = item; return; }
    }

    // ---------- navigation ----------

    private void Nav_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        var tag = (Nav.SelectedItem as ListBoxItem)?.Tag as string ?? "General";
        PageGeneral.Visibility = tag == "General" ? Visibility.Visible : Visibility.Collapsed;
        PagePlacement.Visibility = tag == "Placement" ? Visibility.Visible : Visibility.Collapsed;
        PageDiagnostics.Visibility = tag == "Diagnostics" ? Visibility.Visible : Visibility.Collapsed;
        PageAbout.Visibility = tag == "About" ? Visibility.Visible : Visibility.Collapsed;
        if (tag == "Diagnostics" && string.IsNullOrEmpty(DiagnosticsText.Text)) RefreshDiagnostics();
    }

    // ---------- status ----------

    private void RefreshStatus()
    {
        bool running = CoreLink.IsRunning;
        StatusDot.Fill = running ? System.Windows.Media.Brushes.LimeGreen : System.Windows.Media.Brushes.Gray;
        if (!running)
        {
            StatusTitle.Text = "Tessera is not running";
            StatusDetail.Text = File.Exists(AppPaths.CoreExe)
                ? "Your settings are saved, but nothing happens until Tessera is running."
                : "Tessera.Core.exe was not found next to this app. Reinstall Tessera.";
        }
        else if (!_vm.FeaturesEnabled)
        {
            StatusTitle.Text = "Tessera is paused";
            StatusDetail.Text = "Running in the notification area with all features paused.";
        }
        else
        {
            StatusTitle.Text = "Tessera is running";
            StatusDetail.Text = "Running quietly in the notification area.";
        }
        StartCoreButton.Visibility = running ? Visibility.Collapsed : Visibility.Visible;
        StartCoreButton.IsEnabled = File.Exists(AppPaths.CoreExe);
        RestartCoreButton.Visibility = running ? Visibility.Visible : Visibility.Collapsed;
    }

    private void StartCore_Click(object sender, RoutedEventArgs e)
    {
        try { Process.Start(new ProcessStartInfo(AppPaths.CoreExe) { UseShellExecute = false, WorkingDirectory = AppPaths.AppDir }); }
        catch (Exception ex) { MessageBox.Show(this, "Could not start Tessera: " + ex.Message, "Tessera"); }
        RefreshStatus();
    }

    private void RestartCore_Click(object sender, RoutedEventArgs e)
    {
        CoreLink.RequestExitAndWait(5000);
        StartCore_Click(sender, e);
    }

    // ---------- general ----------

    private void ThemeCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loadingCombos) return;
        if ((ThemeCombo.SelectedItem as ComboBoxItem)?.Tag is string t && Enum.TryParse<ThemePreference>(t, out var pref))
            _vm.Theme = pref;
    }

    private void RestoreDefaults_Click(object sender, RoutedEventArgs e)
    {
        var answer = MessageBox.Show(this,
            "Restore all Tessera settings to their defaults?\n\nYour current settings are kept as a backup in the settings folder.",
            "Restore defaults", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (answer != MessageBoxResult.Yes) return;
        _saveTimer.Stop();
        var d = _store.RestoreDefaults();
        _vm.Replace(d);
        App.ApplyTheme(d.General.Theme);
        SyncCombos();
        CoreLink.Send(CoreLink.Command.ReloadSettings);
    }

    // ---------- exclusions ----------

    private void ExclusionsGrid_CellEditEnding(object? sender, DataGridCellEditEndingEventArgs e)
    {
        // Commit after the binding has pushed the value into the AppRule.
        Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(_vm.ExclusionsEdited));
    }

    private void AddFromRunning_Click(object sender, RoutedEventArgs e)
    {
        var picker = new AppPickerWindow { Owner = this };
        if (picker.ShowDialog() == true && picker.SelectedProcess is { Length: > 0 } name)
        {
            if (_vm.Exclusions.Any(r => r.ProcessName.Equals(name, StringComparison.OrdinalIgnoreCase) && string.IsNullOrEmpty(r.WindowClass) && string.IsNullOrEmpty(r.TitleContains)))
                return;
            _vm.Exclusions.Add(new AppRule { ProcessName = name });
        }
    }

    private void AddManual_Click(object sender, RoutedEventArgs e)
    {
        _vm.Exclusions.Add(new AppRule { ProcessName = "app-name" });
        ExclusionsGrid.SelectedIndex = _vm.Exclusions.Count - 1;
        ExclusionsGrid.ScrollIntoView(ExclusionsGrid.SelectedItem);
    }

    private void RemoveExclusion_Click(object sender, RoutedEventArgs e)
    {
        foreach (var r in ExclusionsGrid.SelectedItems.OfType<AppRule>().ToList())
            _vm.Exclusions.Remove(r);
    }

    // ---------- diagnostics ----------

    private void RefreshDiagnostics()
    {
        try { DiagnosticsText.Text = DiagnosticsCollector.Redact(DiagnosticsFormatter.ToText(DiagnosticsCollector.Collect(_vm.Model))); }
        catch (Exception ex) { DiagnosticsText.Text = "Could not collect diagnostics: " + ex; }
    }

    private void RefreshDiagnostics_Click(object sender, RoutedEventArgs e) => RefreshDiagnostics();

    private void CopyDiagnostics_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrEmpty(DiagnosticsText.Text)) RefreshDiagnostics();
        try { Clipboard.SetText(DiagnosticsText.Text); } catch { /* clipboard busy */ }
    }

    private void SaveDiagnostics_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var zip = DiagnosticsCollector.WriteBundle(DiagnosticsCollector.Collect(_vm.Model));
            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{zip}\"") { UseShellExecute = false });
        }
        catch (Exception ex) { MessageBox.Show(this, "Could not save the report: " + ex.Message, "Tessera"); }
    }

    private void OpenLogs_Click(object sender, RoutedEventArgs e) => OpenFolder(AppPaths.LogDir);
    private void OpenSettingsFolder_Click(object sender, RoutedEventArgs e) => OpenFolder(AppPaths.RoamingDir);

    private static void OpenFolder(string dir)
    {
        Directory.CreateDirectory(dir);
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{dir}\"") { UseShellExecute = false });
    }

    private void LogLevelCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loadingCombos) return;
        if ((LogLevelCombo.SelectedItem as ComboBoxItem)?.Tag is string t && Enum.TryParse<LogLevel>(t, out var lvl))
            _vm.LogLevel = lvl;
    }

    private void Hyperlink_RequestNavigate(object sender, RequestNavigateEventArgs e)
    {
        Process.Start(new ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true });
        e.Handled = true;
    }
}
