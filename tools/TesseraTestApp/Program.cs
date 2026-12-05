using System.Runtime.InteropServices;
using Tessera.Platform;

namespace TesseraTestApp;

/// <summary>
/// Reproduces launch behaviours of real apps so Tessera's placement can be tested deterministically.
///
///   TesseraTestApp.exe [--name N] [--mode default|restore|laterestore] [--delay MS] [--dpi pmv2|system|unaware]
///                      [--start normal|max|min] [--single] [--dialog]
///
///   --mode default      window created with CW_USEDEFAULT (honours the shell's monitor hint)
///   --mode restore      restores the position saved when it was last closed (like browsers, Office, Discord)
///   --mode laterestore  shows at the default position, then jumps to the saved position 400 ms later
///   --delay MS          slow start: the window appears MS milliseconds after the process starts
///   --dpi               DPI awareness to simulate (default pmv2)
///   --start             initial state when no saved position exists
///   --single            single-instance: launching again asks the first process to open a new window (like browsers)
///   --dialog            2 s after showing, opens an owned dialog (must NOT be moved by Tessera)
/// The window shows its process id, mode, current monitor, DPI and rectangle.
/// </summary>
public static unsafe partial class Program
{
    private const string ClassName = "TesseraTestApp.Window";
    private static string s_name = "default", s_mode = "default", s_dpi = "pmv2", s_start = "normal";
    private static int s_delay;
    private static bool s_single, s_dialog;
    private static int s_windows;
    private static readonly Dictionary<nint, bool> s_isDialog = new();

    [LibraryImport("user32.dll")] private static partial nint SetProcessDpiAwarenessContext(nint value);
    [LibraryImport("user32.dll")] private static partial nint BeginPaint(nint hwnd, PAINTSTRUCT* ps);
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool EndPaint(nint hwnd, PAINTSTRUCT* ps);
    [LibraryImport("user32.dll", EntryPoint = "DrawTextW", StringMarshalling = StringMarshalling.Utf16)] private static partial int DrawText(nint hdc, string text, int len, RECT* rc, uint format);
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool InvalidateRect(nint hwnd, nint rc, [MarshalAs(UnmanagedType.Bool)] bool erase);
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool GetClientRect(nint hwnd, RECT* rc);
    [LibraryImport("user32.dll", EntryPoint = "LoadCursorW")] private static partial nint LoadCursor(nint hInst, nint id);
    [LibraryImport("user32.dll", EntryPoint = "SendMessageW")] private static partial nint SendMessage(nint hwnd, uint msg, nuint w, nint l);
    [LibraryImport("gdi32.dll")] private static partial nint GetStockObject(int i);
    [LibraryImport("user32.dll")] private static partial nint GetSysColorBrush(int index);

    [StructLayout(LayoutKind.Sequential)]
    private struct PAINTSTRUCT { public nint hdc; public int fErase; public RECT rcPaint; public int fRestore; public int fIncUpdate; public fixed byte rgbReserved[32]; }

    [StructLayout(LayoutKind.Sequential)]
    private struct COPYDATASTRUCT { public nuint dwData; public uint cbData; public nint lpData; }

    private const int CW_USEDEFAULT = unchecked((int)0x80000000);
    private const uint WS_OVERLAPPEDWINDOW = 0x00CF0000, WS_POPUP = 0x80000000, WS_CAPTION = 0x00C00000, WS_SYSMENU = 0x00080000;
    private const uint WM_PAINT = 0x000F, WM_MOVE = 0x0003, WM_SIZE = 0x0005;

    [STAThread]
    public static int Main(string[] args)
    {
        for (int i = 0; i < args.Length; i++)
        {
            string a = args[i].ToLowerInvariant();
            string Next() => i + 1 < args.Length ? args[++i] : "";
            switch (a)
            {
                case "--name": s_name = Next(); break;
                case "--mode": s_mode = Next().ToLowerInvariant(); break;
                case "--delay": int.TryParse(Next(), out s_delay); break;
                case "--dpi": s_dpi = Next().ToLowerInvariant(); break;
                case "--start": s_start = Next().ToLowerInvariant(); break;
                case "--single": s_single = true; break;
                case "--dialog": s_dialog = true; break;
            }
        }

        SetProcessDpiAwarenessContext(s_dpi switch { "unaware" => -1, "system" => -2, _ => -4 });

        if (s_single)
        {
            var existing = Native.FindWindow(ClassName, null);
            if (existing != 0)
            {
                // Hand the request to the running instance, like a browser does.
                var cds = new COPYDATASTRUCT { dwData = 0x7E57, cbData = 0, lpData = 0 };
                SendMessage(existing, Native.WM_COPYDATA, 0, (nint)(&cds));
                return 0;
            }
        }

        RegisterClass();
        if (s_delay > 0) Thread.Sleep(s_delay);
        CreateMainWindow();

        while (Native.GetMessage(out var msg, 0, 0, 0) > 0)
        {
            Native.TranslateMessage(msg);
            Native.DispatchMessage(msg);
        }
        return 0;
    }

    private static void RegisterClass()
    {
        fixed (char* cls = ClassName)
        {
            var wc = new WNDCLASSEXW
            {
                cbSize = (uint)sizeof(WNDCLASSEXW),
                lpfnWndProc = &WndProc,
                hInstance = Native.GetModuleHandle(null),
                hCursor = LoadCursor(0, 32512),
                hbrBackground = GetSysColorBrush(5 /* COLOR_WINDOW */),
                lpszClassName = cls,
            };
            Native.RegisterClassEx(&wc);
        }
    }

    private static string PosFile => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TesseraTestApp", s_name + ".pos");

    private static void CreateMainWindow()
    {
        s_windows++;
        var hwnd = Native.CreateWindowEx(0, ClassName, $"Tessera Test App — {s_name} ({s_mode}, {s_dpi})", WS_OVERLAPPEDWINDOW,
            CW_USEDEFAULT, CW_USEDEFAULT, 900, 560, 0, 0, Native.GetModuleHandle(null), 0);

        bool restored = false;
        WINDOWPLACEMENT saved = default;
        if (s_mode is "restore" or "laterestore" && TryLoad(out saved)) restored = true;

        if (restored && s_mode == "restore")
        {
            // Like most apps: apply the saved placement before the window is first shown.
            saved.length = (uint)sizeof(WINDOWPLACEMENT);
            Native.SetWindowPlacement(hwnd, ref saved);
        }
        else
        {
            uint show = s_start switch { "max" => Native.SW_SHOWMAXIMIZED, "min" => Native.SW_SHOWMINNOACTIVE, _ => Native.SW_SHOWNORMAL };
            Native.ShowWindow(hwnd, show);
            if (restored && s_mode == "laterestore")
            {
                var copy = saved;
                new Thread(() =>
                {
                    Thread.Sleep(400);
                    copy.length = (uint)sizeof(WINDOWPLACEMENT);
                    Native.SetWindowPlacement(hwnd, ref copy);
                }) { IsBackground = true }.Start();
            }
        }

        if (s_dialog)
        {
            new Thread(() =>
            {
                Thread.Sleep(2000);
                Native.PostMessage(hwnd, Native.WM_APP + 7, 0, 0);
            }) { IsBackground = true }.Start();
        }
    }

    private static void OpenOwnedDialog(nint owner)
    {
        Native.GetWindowRect(owner, out var r);
        var dlg = Native.CreateWindowEx(0, ClassName, "Owned dialog (must stay with its owner)", WS_POPUP | WS_CAPTION | WS_SYSMENU,
            r.Left + 80, r.Top + 80, 420, 220, owner, 0, Native.GetModuleHandle(null), 0);
        s_isDialog[dlg] = true;
        Native.ShowWindow(dlg, Native.SW_SHOWNORMAL);
    }

    private static bool TryLoad(out WINDOWPLACEMENT wp)
    {
        wp = default;
        try
        {
            var parts = File.ReadAllText(PosFile).Split(',').Select(int.Parse).ToArray();
            if (parts.Length != 5) return false;
            wp.showCmd = (uint)parts[0];
            wp.rcNormalPosition = new RECT { Left = parts[1], Top = parts[2], Right = parts[3], Bottom = parts[4] };
            return true;
        }
        catch { return false; }
    }

    private static void Save(nint hwnd)
    {
        var wp = new WINDOWPLACEMENT { length = (uint)sizeof(WINDOWPLACEMENT) };
        if (!Native.GetWindowPlacement(hwnd, ref wp)) return;
        uint show = wp.showCmd == Native.SW_SHOWMAXIMIZED ? Native.SW_SHOWMAXIMIZED : Native.SW_SHOWNORMAL;
        var r = wp.rcNormalPosition;
        Directory.CreateDirectory(Path.GetDirectoryName(PosFile)!);
        File.WriteAllText(PosFile, $"{show},{r.Left},{r.Top},{r.Right},{r.Bottom}");
    }

    [UnmanagedCallersOnly]
    private static nint WndProc(nint hwnd, uint msg, nuint wParam, nint lParam)
    {
        try
        {
            switch (msg)
            {
                case WM_PAINT:
                {
                    PAINTSTRUCT ps;
                    var hdc = BeginPaint(hwnd, &ps);
                    RECT rc; GetClientRect(hwnd, &rc);
                    rc.Left += 16; rc.Top += 16;
                    Native.GetWindowRect(hwnd, out var wr);
                    var mon = MonitorProvider.MonitorIdOfWindow(hwnd);
                    string text =
                        $"Tessera Test App\n\nName: {s_name}\nMode: {s_mode}   DPI awareness: {s_dpi}   Delay: {s_delay} ms\n" +
                        $"Process id: {Environment.ProcessId}   Window #{s_windows}{(s_isDialog.ContainsKey(hwnd) ? " (owned dialog)" : "")}\n\n" +
                        $"Monitor: {mon}\nWindow DPI: {Native.GetDpiForWindow(hwnd)}\n" +
                        $"Rect: {wr.Left},{wr.Top}  {wr.Right - wr.Left}x{wr.Bottom - wr.Top}   {(Native.IsZoomed(hwnd) ? "MAXIMIZED" : "")}\n\n" +
                        "Close this window to save its position (restore modes).";
                    DrawText(hdc, text, -1, &rc, 0x0010 /* DT_WORDBREAK */);
                    EndPaint(hwnd, &ps);
                    return 0;
                }
                case WM_MOVE:
                case WM_SIZE:
                    InvalidateRect(hwnd, 0, true);
                    break;
                case Native.WM_DPICHANGED:
                {
                    // Per-monitor-aware behaviour: accept the suggested rect.
                    var r = (RECT*)lParam;
                    Native.SetWindowPos(hwnd, 0, r->Left, r->Top, r->Right - r->Left, r->Bottom - r->Top, Native.SWP_NOZORDER | Native.SWP_NOACTIVATE);
                    return 0;
                }
                case Native.WM_COPYDATA:
                    CreateMainWindow(); // "open a new window" request from a second launch
                    return 1;
                case Native.WM_APP + 7:
                    OpenOwnedDialog(hwnd);
                    return 0;
                case Native.WM_CLOSE:
                    if (!s_isDialog.ContainsKey(hwnd) && s_mode is "restore" or "laterestore") Save(hwnd);
                    Native.DestroyWindow(hwnd);
                    return 0;
                case Native.WM_DESTROY:
                    if (s_isDialog.Remove(hwnd)) return 0;
                    if (--s_windows <= 0) Native.PostQuitMessage(0);
                    return 0;
            }
        }
        catch { /* never crash in a window procedure */ }
        return Native.DefWindowProc(hwnd, msg, wParam, lParam);
    }
}
