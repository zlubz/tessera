namespace Tessera.Platform;

/// <summary>Cheap per-process facts, cached by (pid, creation time) so reused pids are never confused.</summary>
public static unsafe class ProcessInfo
{
    public readonly record struct Facts(int Pid, string Name, string Path, long CreationFileTime);

    private static readonly Dictionary<int, Facts> s_cache = new();
    private static readonly object s_gate = new();

    public static Facts? Get(int pid)
    {
        if (pid <= 0) return null;
        nint h = Native.OpenProcess(Native.PROCESS_QUERY_LIMITED_INFORMATION, false, (uint)pid);
        if (h == 0) return null;
        try
        {
            long creation = 0;
            if (Native.GetProcessTimes(h, out long c, out _, out _, out _)) creation = c;
            lock (s_gate)
            {
                if (s_cache.TryGetValue(pid, out var f) && f.CreationFileTime == creation) return f;
            }
            char* buf = stackalloc char[1024];
            uint size = 1024;
            string path = Native.QueryFullProcessImageName(h, 0, buf, ref size) ? new string(buf, 0, (int)size) : "";
            string name = path.Length > 0 ? System.IO.Path.GetFileNameWithoutExtension(path) : "";
            var facts = new Facts(pid, name, path, creation);
            lock (s_gate)
            {
                if (s_cache.Count > 512) s_cache.Clear();
                s_cache[pid] = facts;
            }
            return facts;
        }
        finally { Native.CloseHandle(h); }
    }

    /// <summary>Converts a FILETIME (UTC, 100 ns) to the Environment.TickCount64 clock.</summary>
    public static long FileTimeToTick(long fileTime)
    {
        Native.GetSystemTimeAsFileTime(out long now);
        long nowTick = Environment.TickCount64;
        return nowTick - (now - fileTime) / 10_000;
    }

    /// <summary>Widens a 32-bit GetTickCount-style event timestamp onto the TickCount64 clock.</summary>
    public static long WidenTick(uint eventTime)
    {
        long now = Environment.TickCount64;
        uint low = unchecked((uint)now);
        uint ago = unchecked(low - eventTime);   // wrap-safe
        if (ago > 0x7FFFFFFF) return now;          // event "in the future" (clock race): use now
        return now - ago;
    }

    /// <summary>Parent process id via a Toolhelp snapshot (only called for candidate windows, not per event).</summary>
    public static int ParentOf(int pid)
    {
        nint snap = Native.CreateToolhelp32Snapshot(Native.TH32CS_SNAPPROCESS, 0);
        if (snap == 0 || snap == -1) return 0;
        try
        {
            var e = new PROCESSENTRY32W();
            e.h.dwSize = (uint)sizeof(PROCESSENTRY32W);
            if (!Native.Process32First(snap, &e)) return 0;
            do
            {
                if (e.h.th32ProcessID == (uint)pid) return (int)e.h.th32ParentProcessID;
            } while (Native.Process32Next(snap, &e));
            return 0;
        }
        finally { Native.CloseHandle(snap); }
    }

    /// <summary>Names of all running processes (lower-case, no extension). Used by diagnostics only.</summary>
    public static HashSet<string> RunningProcessNames()
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        nint snap = Native.CreateToolhelp32Snapshot(Native.TH32CS_SNAPPROCESS, 0);
        if (snap == 0 || snap == -1) return set;
        try
        {
            var e = new PROCESSENTRY32W();
            e.h.dwSize = (uint)sizeof(PROCESSENTRY32W);
            if (!Native.Process32First(snap, &e)) return set;
            do
            {
                var exe = Native.ReadFixed(e.szExeFile, 260);
                set.Add(System.IO.Path.GetFileNameWithoutExtension(exe));
            } while (Native.Process32Next(snap, &e));
        }
        finally { Native.CloseHandle(snap); }
        return set;
    }
}
