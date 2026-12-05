using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Data;
using Tessera.Engine.Origin;
using Tessera.Engine.Placement;
using Tessera.Engine.Settings;
using Tessera.Platform;

namespace Tessera.Settings;

/// <summary>Binds the settings document to the UI. Every change raises <see cref="Changed"/> so the window can save.</summary>
public sealed class SettingsViewModel : INotifyPropertyChanged
{
    private TesseraSettings _s;

    public event PropertyChangedEventHandler? PropertyChanged;
    public event Action? Changed;

    public SettingsViewModel(TesseraSettings s)
    {
        _s = s;
        Exclusions = new ObservableCollection<AppRule>(s.LaunchPlacement.Exclusions);
        Exclusions.CollectionChanged += (_, _) => { _s.LaunchPlacement.Exclusions = Exclusions.ToList(); Changed?.Invoke(); };
    }

    public TesseraSettings Model => _s;

    public void Replace(TesseraSettings s)
    {
        _s = s;
        Exclusions.Clear();
        foreach (var r in s.LaunchPlacement.Exclusions) Exclusions.Add(r);
        OnPropertyChanged(string.Empty); // refresh every binding
    }

    // ---- general ----
    public bool FeaturesEnabled { get => _s.Enabled; set => Set(() => _s.Enabled = value); }
    public bool SuspendDuringFullscreen { get => _s.General.SuspendDuringFullscreen; set => Set(() => _s.General.SuspendDuringFullscreen = value); }
    public ThemePreference Theme
    {
        get => _s.General.Theme;
        set { Set(() => _s.General.Theme = value); App.ApplyTheme(value); }
    }
    public LogLevel LogLevel { get => _s.General.LogLevel; set => Set(() => _s.General.LogLevel = value); }

    /// <summary>Stored in the registry (HKCU Run), not in settings.json.</summary>
    public bool StartWithWindows
    {
        get { try { return Autostart.IsEnabled(); } catch { return false; } }
        set
        {
            try { if (value) Autostart.Enable(AppPaths.CoreExe); else Autostart.Disable(); }
            catch (Exception ex) { MessageBox.Show("Could not change the startup setting: " + ex.Message, "Tessera"); }
            OnPropertyChanged();
        }
    }

    // ---- launch placement ----
    public bool PlacementEnabled { get => _s.LaunchPlacement.Enabled; set => Set(() => _s.LaunchPlacement.Enabled = value); }
    public PlacementMode PlacementMode { get => _s.LaunchPlacement.Mode; set => Set(() => _s.LaunchPlacement.Mode = value); }
    public PlacementStyle PlacementStyle { get => _s.LaunchPlacement.Style; set => Set(() => _s.LaunchPlacement.Style = value); }
    public bool PlaceNewWindowsOfRunningApps { get => _s.LaunchPlacement.PlaceNewWindowsOfRunningApps; set => Set(() => _s.LaunchPlacement.PlaceNewWindowsOfRunningApps = value); }
    public bool ReassertIfAppMovesBack { get => _s.LaunchPlacement.ReassertIfAppMovesBack; set => Set(() => _s.LaunchPlacement.ReassertIfAppMovesBack = value); }
    public bool SkipFullscreenWindows { get => _s.LaunchPlacement.SkipFullscreenWindows; set => Set(() => _s.LaunchPlacement.SkipFullscreenWindows = value); }
    public int NewProcessWindowSeconds { get => _s.LaunchPlacement.NewProcessWindowSeconds; set => Set(() => _s.LaunchPlacement.NewProcessWindowSeconds = Math.Clamp(value, 1, 600)); }
    public int MaxInteractionAgeSeconds { get => _s.LaunchPlacement.MaxInteractionAgeSeconds; set => Set(() => _s.LaunchPlacement.MaxInteractionAgeSeconds = Math.Clamp(value, 1, 3600)); }
    public ObservableCollection<AppRule> Exclusions { get; }

    /// <summary>Call after editing an item inside <see cref="Exclusions"/>.</summary>
    public void ExclusionsEdited()
    {
        _s.LaunchPlacement.Exclusions = Exclusions.ToList();
        Changed?.Invoke();
    }

    private void Set(Action apply, [CallerMemberName] string? name = null)
    {
        apply();
        OnPropertyChanged(name);
        Changed?.Invoke();
    }

    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

/// <summary>RadioButton.IsChecked ↔ enum value (ConverterParameter = enum member name).</summary>
public sealed class EnumToBoolConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is not null && parameter is string p && value.ToString() == p;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is true && parameter is string p ? Enum.Parse(targetType, p) : Binding.DoNothing;
}

public sealed class BoolToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        (value is true) != (parameter as string == "invert") ? Visibility.Visible : Visibility.Collapsed;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
}

public sealed class InverseBoolConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => value is not true;
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => value is not true;
}
