using System.Text.Json.Serialization;
using Tessera.Engine.Origin;
using Tessera.Engine.Placement;

namespace Tessera.Engine.Settings;

public enum ThemePreference { System, Light, Dark }

public enum LogLevel { Error, Warning, Info, Debug }

/// <summary>Root settings document (%AppData%\Tessera\settings.json).</summary>
public sealed class TesseraSettings
{
    public const int CurrentSchemaVersion = 1;

    public int SchemaVersion { get; set; } = CurrentSchemaVersion;

    /// <summary>Master switch: when false every feature module is paused.</summary>
    public bool Enabled { get; set; } = true;

    public GeneralSettings General { get; set; } = new();

    public LaunchPlacementSettings LaunchPlacement { get; set; } = new();

    public static TesseraSettings CreateDefault() => new();
}

public sealed class GeneralSettings
{
    public ThemePreference Theme { get; set; } = ThemePreference.System;
    public LogLevel LogLevel { get; set; } = LogLevel.Info;
    /// <summary>Suspend hooks and overlays while a fullscreen game or presentation is in front.</summary>
    public bool SuspendDuringFullscreen { get; set; } = true;
}

public sealed class LaunchPlacementSettings
{
    public bool Enabled { get; set; } = true;
    public PlacementMode Mode { get; set; } = PlacementMode.LaunchOrigin;
    public PlacementStyle Style { get; set; } = PlacementStyle.PreserveRelative;
    /// <summary>Windows of already-running apps that become visible for the first time (e.g. a new browser window) are placed too.</summary>
    public bool PlaceNewWindowsOfRunningApps { get; set; } = true;
    /// <summary>Re-check shortly after placement and correct apps that move themselves back (at most once).</summary>
    public bool ReassertIfAppMovesBack { get; set; } = true;
    /// <summary>Never touch windows that cover a whole monitor without a caption (borderless fullscreen).</summary>
    public bool SkipFullscreenWindows { get; set; } = true;
    public int NewProcessWindowSeconds { get; set; } = 30;
    public int MaxInteractionAgeSeconds { get; set; } = 120;
    public List<AppRule> Exclusions { get; set; } = new();

    public OriginOptions ToOriginOptions() => new()
    {
        Mode = Mode,
        NewProcessWindowMs = Math.Clamp(NewProcessWindowSeconds, 1, 600) * 1000,
        MaxInteractionAgeMs = Math.Clamp(MaxInteractionAgeSeconds, 1, 3600) * 1000,
    };
}

/// <summary>Per-application rule. Empty fields match anything; matching is case-insensitive.</summary>
public sealed class AppRule
{
    public bool Enabled { get; set; } = true;
    /// <summary>Process name without ".exe" (e.g. "chrome"). "*" or empty matches any process.</summary>
    public string ProcessName { get; set; } = "";
    public string? WindowClass { get; set; }
    public string? TitleContains { get; set; }
    public string? Note { get; set; }

    public bool Matches(string processName, string windowClass, string title)
    {
        if (!Enabled) return false;
        var p = ProcessName.Trim();
        if (p.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) p = p[..^4];
        if (p.Length > 0 && p != "*" && !p.Equals(processName, StringComparison.OrdinalIgnoreCase)) return false;
        if (!string.IsNullOrWhiteSpace(WindowClass) && !WindowClass.Trim().Equals(windowClass, StringComparison.OrdinalIgnoreCase)) return false;
        if (!string.IsNullOrWhiteSpace(TitleContains) && title.IndexOf(TitleContains.Trim(), StringComparison.OrdinalIgnoreCase) < 0) return false;
        // A rule with nothing set would match everything; treat it as inert instead.
        return p.Length > 0 || !string.IsNullOrWhiteSpace(WindowClass) || !string.IsNullOrWhiteSpace(TitleContains);
    }
}

[JsonSourceGenerationOptions(
    WriteIndented = true,
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    UseStringEnumConverter = true,
    ReadCommentHandling = System.Text.Json.JsonCommentHandling.Skip,
    AllowTrailingCommas = true)]
[JsonSerializable(typeof(TesseraSettings))]
[JsonSerializable(typeof(Recovery.RecoveryJournalDocument))]
[JsonSerializable(typeof(Diagnostics.DiagnosticsReport))]
public sealed partial class TesseraJsonContext : JsonSerializerContext
{
}
