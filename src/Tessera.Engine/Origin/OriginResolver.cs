namespace Tessera.Engine.Origin;

/// <summary>What kind of shell surface the user was interacting with.</summary>
public enum InteractionSurface
{
    Taskbar,
    StartMenu,
    Search,
    Desktop,
    FileExplorer,
    Application,
}

/// <summary>A moment the user interacted with something on a monitor (a foreground change).</summary>
/// <param name="Tick">Milliseconds on the Environment.TickCount64 clock.</param>
/// <param name="WindowHandle">The foreground window (as a number), so a new window's own activation is never mistaken for its origin.</param>
public readonly record struct Interaction(long Tick, string MonitorId, InteractionSurface Surface, int ProcessId, long WindowHandle = 0);

/// <summary>Fixed-size, allocation-free ring buffer of recent interactions (newest last).</summary>
public sealed class InteractionHistory
{
    private readonly Interaction[] _items;
    private int _start;
    private int _count;
    private readonly object _gate = new();

    public InteractionHistory(int capacity = 64)
    {
        _items = new Interaction[Math.Max(4, capacity)];
    }

    public int Count { get { lock (_gate) return _count; } }

    public void Add(Interaction i)
    {
        lock (_gate)
        {
            // Collapse repeats of the same surface on the same monitor by the same process (keep the newest time).
            if (_count > 0)
            {
                ref var last = ref _items[(_start + _count - 1) % _items.Length];
                if (last.MonitorId == i.MonitorId && last.Surface == i.Surface && last.ProcessId == i.ProcessId &&
                    last.WindowHandle == i.WindowHandle && i.Tick >= last.Tick)
                {
                    last = i;
                    return;
                }
            }
            if (_count < _items.Length)
            {
                _items[(_start + _count) % _items.Length] = i;
                _count++;
            }
            else
            {
                _items[_start] = i;
                _start = (_start + 1) % _items.Length;
            }
        }
    }

    /// <summary>Newest interaction with Tick &lt;= <paramref name="notAfter"/>, Tick &gt;= <paramref name="notBefore"/>, not from the excluded process or window.</summary>
    public Interaction? LatestBetween(long notBefore, long notAfter, int excludeProcessId, long excludeWindow = 0)
    {
        lock (_gate)
        {
            for (int k = _count - 1; k >= 0; k--)
            {
                var it = _items[(_start + k) % _items.Length];
                if (it.Tick > notAfter) continue;
                if (it.Tick < notBefore) break; // entries are chronological
                if (excludeProcessId != 0 && it.ProcessId == excludeProcessId) continue;
                if (excludeWindow != 0 && it.WindowHandle == excludeWindow) continue;
                return it;
            }
            return null;
        }
    }

    public Interaction[] Snapshot()
    {
        lock (_gate)
        {
            var r = new Interaction[_count];
            for (int k = 0; k < _count; k++) r[k] = _items[(_start + k) % _items.Length];
            return r;
        }
    }
}

public enum PlacementMode
{
    /// <summary>Monitor the app was launched from; cursor monitor as fallback.</summary>
    LaunchOrigin,
    /// <summary>Monitor under the mouse cursor.</summary>
    CursorMonitor,
    /// <summary>Only windows launched from the Start menu or Search are moved (to the Start/Search monitor).</summary>
    StartMenuOnly,
    Off,
}

public enum OriginSource
{
    None,
    /// <summary>Not placed: no user input near the launch (started automatically, e.g. at sign-in or by an updater).</summary>
    Automatic,
    Interaction,
    ParentWindow,
    Cursor,
}

/// <summary>Everything the resolver needs to know about a newly shown window.</summary>
public sealed record OriginQuery
{
    public required long ShowTick { get; init; }
    /// <summary>Process creation time on the TickCount64 clock, if known.</summary>
    public long? ProcessStartTick { get; init; }
    public required int ProcessId { get; init; }
    /// <summary>Monitor of a visible window owned by the parent process (not Explorer), if any.</summary>
    public string? ParentWindowMonitorId { get; init; }
    public required string CursorMonitorId { get; init; }
    /// <summary>The new window's handle (as a number).</summary>
    public long WindowHandle { get; init; }
    /// <summary>Time of the last keyboard/mouse input (GetLastInputInfo) on the TickCount64 clock, if known.</summary>
    public long? LastInputTick { get; init; }
    /// <summary>True during the grace period after Tessera itself starts at sign-in: only shell-surface launches are placed.</summary>
    public bool StartupGrace { get; init; }
}

public sealed record OriginOptions
{
    public PlacementMode Mode { get; init; } = PlacementMode.LaunchOrigin;
    /// <summary>A process younger than this at first show is treated as "just launched".</summary>
    public int NewProcessWindowMs { get; init; } = 30_000;
    /// <summary>Interactions older than this before the reference time are ignored.</summary>
    public int MaxInteractionAgeMs { get; init; } = 120_000;
    /// <summary>Allowance for clock skew between the foreground event and process creation.</summary>
    public int ToleranceMs { get; init; } = 250;
    /// <summary>An interaction with an ordinary app window older than this is weaker evidence than the cursor position.</summary>
    public int StaleAppInteractionMs { get; init; } = 5_000;
    /// <summary>A launch with no keyboard/mouse input within this time before it is treated as automatic (not placed).</summary>
    public int UserInputWindowMs { get; init; } = 5_000;
}

public readonly record struct OriginResult(string? MonitorId, OriginSource Source, InteractionSurface? Surface, string Reason)
{
    public bool ShouldPlace => MonitorId is not null;
}

/// <summary>
/// Decides which monitor a new window "belongs to" (ADR-0003). Pure and deterministic, so it can be tested
/// by replaying recorded event traces.
/// </summary>
public static class OriginResolver
{
    public static OriginResult Resolve(OriginQuery q, InteractionHistory history, OriginOptions o)
    {
        switch (o.Mode)
        {
            case PlacementMode.Off:
                return new(null, OriginSource.None, null, "placement off");
        }

        bool youngProcess = q.ProcessStartTick is long st && q.ShowTick - st >= 0 && q.ShowTick - st <= o.NewProcessWindowMs;
        long reference = youngProcess ? q.ProcessStartTick!.Value : q.ShowTick;
        string refName = youngProcess ? "process start" : "window show";

        // A just-launched app's own windows (splash screens) are not launch origins. For an app that was already
        // running (new browser window via Ctrl+N, a new File Explorer window — explorer.exe also hosts the taskbar),
        // its own windows ARE the origin, so they are not excluded.
        int exclude = youngProcess ? q.ProcessId : 0;
        var hit = history.LatestBetween(reference - o.MaxInteractionAgeMs, reference + o.ToleranceMs, exclude, q.WindowHandle);

        // Only user-initiated launches are placed. With no keyboard/mouse input shortly before the launch, the window
        // was opened automatically (autostart, scheduled task, updater, notification): leave it where the app put it.
        if (q.LastInputTick is long input && input < reference - o.UserInputWindowMs)
            return new(null, OriginSource.Automatic, hit?.Surface, $"no user input in the {o.UserInputWindowMs} ms before {refName} (automatic launch)");

        // While Tessera is starting at sign-in, autostart apps activate each other's windows; only explicit shell launches count.
        if (q.StartupGrace && !(hit is { } g && IsShellSurface(g.Surface)))
            return new(null, OriginSource.Automatic, hit?.Surface, "sign-in grace period: no taskbar/Start/desktop/Explorer launch");

        if (o.Mode == PlacementMode.CursorMonitor)
            return new(q.CursorMonitorId, OriginSource.Cursor, null, "mode=cursor");

        // Shell surfaces (taskbar, Start, Search, desktop, File Explorer) are strong launch signals. A click on an
        // ordinary app window long before the launch is weak: if the cursor is now on another monitor, trust the cursor.
        if (hit is { } weak && weak.Surface == InteractionSurface.Application && reference - weak.Tick > o.StaleAppInteractionMs &&
            weak.MonitorId != q.CursorMonitorId && o.Mode == PlacementMode.LaunchOrigin)
        {
            return new(q.CursorMonitorId, OriginSource.Cursor, weak.Surface,
                $"cursor: last app interaction ({reference - weak.Tick} ms earlier) on another monitor is stale");
        }

        if (o.Mode == PlacementMode.StartMenuOnly)
        {
            if (hit is { } s && (s.Surface == InteractionSurface.StartMenu || s.Surface == InteractionSurface.Search))
                return new(s.MonitorId, OriginSource.Interaction, s.Surface, $"start-only: {s.Surface} before {refName}");
            return new(null, OriginSource.None, hit?.Surface, "start-only: not launched from Start/Search");
        }

        if (hit is { } h)
            return new(h.MonitorId, OriginSource.Interaction, h.Surface, $"{h.Surface} interaction {reference - h.Tick} ms before {refName}");

        if (q.ParentWindowMonitorId is not null)
            return new(q.ParentWindowMonitorId, OriginSource.ParentWindow, null, "parent process window");

        return new(q.CursorMonitorId, OriginSource.Cursor, null, "fallback: cursor monitor");
    }

    public static bool IsShellSurface(InteractionSurface s) => s is InteractionSurface.Taskbar or InteractionSurface.StartMenu
        or InteractionSurface.Search or InteractionSurface.Desktop or InteractionSurface.FileExplorer;
}
