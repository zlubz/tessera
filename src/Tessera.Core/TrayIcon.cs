using System.Buffers.Binary;
using Tessera.Engine.Logging;
using Tessera.Platform;

namespace Tessera.Core;

/// <summary>Tessera's own notification-area icon and menu (Win32, follows light/dark taskbar theme).</summary>
public sealed unsafe class TrayIcon
{
    public const uint CallbackMessage = Native.WM_APP + 1;
    private const uint IconId = 1;

    private const int CmdSettings = 1, CmdPlacement = 2, CmdPause = 3, CmdDiagnostics = 4, CmdLogs = 5, CmdAutostart = 6, CmdExit = 9;

    private readonly Host _host;
    private readonly ILog _log;
    private nint _icon;
    private string _iconKey = "";
    private bool _added;

    public TrayIcon(Host host, ILog log)
    {
        _host = host;
        _log = log;
    }

    public void Add()
    {
        var nid = Base();
        nid.uFlags = Native.NIF_MESSAGE | Native.NIF_ICON | Native.NIF_TIP | Native.NIF_SHOWTIP;
        nid.uCallbackMessage = CallbackMessage;
        nid.hIcon = CurrentIcon();
        Native.WriteFixed(nid.szTip, 128, Tooltip());
        Native.Shell_NotifyIcon(Native.NIM_DELETE, &nid); // in case Explorer kept a stale one
        _added = Native.Shell_NotifyIcon(Native.NIM_ADD, &nid);
        if (!_added) { _log.Warn("Shell_NotifyIcon(NIM_ADD) failed; will retry when the taskbar is created."); return; }
        nid.uVersion = Native.NOTIFYICON_VERSION_4;
        Native.Shell_NotifyIcon(Native.NIM_SETVERSION, &nid);
    }

    public void Update()
    {
        if (!_added) return;
        var nid = Base();
        nid.uFlags = Native.NIF_ICON | Native.NIF_TIP | Native.NIF_SHOWTIP;
        nid.hIcon = CurrentIcon();
        Native.WriteFixed(nid.szTip, 128, Tooltip());
        Native.Shell_NotifyIcon(Native.NIM_MODIFY, &nid);
    }

    public void Remove()
    {
        var nid = Base();
        Native.Shell_NotifyIcon(Native.NIM_DELETE, &nid);
        _added = false;
        if (_icon != 0) { Native.DestroyIcon(_icon); _icon = 0; _iconKey = ""; }
    }

    public void ShowInfo(string title, string text)
    {
        if (!_added) return;
        var nid = Base();
        nid.uFlags = Native.NIF_INFO;
        nid.dwInfoFlags = Native.NIIF_INFO | Native.NIIF_NOSOUND;
        Native.WriteFixed(nid.szInfoTitle, 64, title);
        Native.WriteFixed(nid.szInfo, 256, text);
        Native.Shell_NotifyIcon(Native.NIM_MODIFY, &nid);
    }

    private NOTIFYICONDATAW Base() => new()
    {
        cbSize = (uint)sizeof(NOTIFYICONDATAW),
        hWnd = _host.Hwnd,
        uID = IconId,
    };

    private string Tooltip()
    {
        if (_host.IsPaused) return "Tessera — paused";
        if (_host.IsSuspendedForFullscreen) return "Tessera — standing by (fullscreen app)";
        return "Tessera — running";
    }

    private nint CurrentIcon()
    {
        bool dark = SystemTheme.SystemUsesDark();
        string key = (_host.IsPaused ? "tray-paused-" : "tray-") + (dark ? "dark" : "light") + ".ico";
        uint dpi = Native.GetDpiForSystem();
        if (key == _iconKey && _icon != 0) return _icon;
        var newIcon = IconLoader.Load(key, Native.GetSystemMetricsForDpi(Native.SM_CXSMICON, dpi));
        if (newIcon == 0) return _icon;
        if (_icon != 0) Native.DestroyIcon(_icon);
        _icon = newIcon;
        _iconKey = key;
        return _icon;
    }

    public void OnCallback(nuint wParam, nint lParam)
    {
        // NOTIFYICON_VERSION_4: LOWORD(lParam) = event, wParam = anchor x/y.
        uint evt = (uint)(lParam & 0xFFFF);
        int x = (short)((long)wParam & 0xFFFF), y = (short)(((long)wParam >> 16) & 0xFFFF);
        switch (evt)
        {
            case Native.NIN_SELECT:
            case Native.NIN_KEYSELECT:
                _host.OpenSettingsApp();
                break;
            case Native.WM_CONTEXTMENU:
                ShowMenu(x, y);
                break;
        }
    }

    private void ShowMenu(int x, int y)
    {
        var s = _host.Settings;
        nint menu = Native.CreatePopupMenu();
        try
        {
            Native.AppendMenu(menu, Native.MF_STRING | Native.MF_DEFAULT, CmdSettings, "Open Tessera settings");
            Native.AppendMenu(menu, Native.MF_SEPARATOR, 0, null);
            Native.AppendMenu(menu, Native.MF_STRING | (s.LaunchPlacement.Enabled ? Native.MF_CHECKED : 0), CmdPlacement, "Open apps on the monitor they were launched from");
            Native.AppendMenu(menu, Native.MF_STRING | (!s.Enabled ? Native.MF_CHECKED : 0), CmdPause, "Pause Tessera");
            Native.AppendMenu(menu, Native.MF_SEPARATOR, 0, null);
            Native.AppendMenu(menu, Native.MF_STRING, CmdDiagnostics, "Create diagnostics report");
            Native.AppendMenu(menu, Native.MF_STRING, CmdLogs, "Open log folder");
            Native.AppendMenu(menu, Native.MF_STRING | (Autostart.IsEnabled() ? Native.MF_CHECKED : 0), CmdAutostart, "Start with Windows");
            Native.AppendMenu(menu, Native.MF_SEPARATOR, 0, null);
            Native.AppendMenu(menu, Native.MF_STRING, CmdExit, "Exit Tessera");

            Native.SetForegroundWindow(_host.Hwnd); // required so the menu closes when clicking elsewhere
            int cmd = Native.TrackPopupMenuEx(menu, Native.TPM_RIGHTBUTTON | Native.TPM_RETURNCMD | Native.TPM_NONOTIFY, x, y, _host.Hwnd, 0);
            Native.PostMessage(_host.Hwnd, Native.WM_NULL, 0, 0);
            Execute(cmd);
        }
        finally { Native.DestroyMenu(menu); }
    }

    private void Execute(int cmd)
    {
        var s = _host.Settings;
        switch (cmd)
        {
            case CmdSettings: _host.OpenSettingsApp(); break;
            case CmdPlacement: s.LaunchPlacement.Enabled = !s.LaunchPlacement.Enabled; _host.SaveSettings(); break;
            case CmdPause: s.Enabled = !s.Enabled; _host.SaveSettings(); break;
            case CmdDiagnostics: _host.CreateDiagnostics(); break;
            case CmdLogs: _host.OpenLogFolder(); break;
            case CmdAutostart: _host.ToggleAutostart(); break;
            case CmdExit: _host.Exit(); break;
        }
    }
}

/// <summary>Loads the best-sized image from an embedded .ico (PNG or DIB entries).</summary>
public static unsafe class IconLoader
{
    public static nint Load(string resourceName, int size)
    {
        using var s = typeof(IconLoader).Assembly.GetManifestResourceStream(resourceName);
        if (s is null) return 0;
        var data = new byte[s.Length];
        s.ReadExactly(data);
        if (data.Length < 6) return 0;
        int count = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(4));
        int bestIdx = -1, bestSize = int.MaxValue, fallbackIdx = -1, fallbackSize = 0;
        for (int i = 0; i < count; i++)
        {
            int off = 6 + i * 16;
            if (off + 16 > data.Length) break;
            int w = data[off] == 0 ? 256 : data[off];
            if (w >= size && w < bestSize) { bestSize = w; bestIdx = i; }
            if (w > fallbackSize) { fallbackSize = w; fallbackIdx = i; }
        }
        int idx = bestIdx >= 0 ? bestIdx : fallbackIdx;
        if (idx < 0) return 0;
        int e = 6 + idx * 16;
        int len = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(e + 8));
        int imgOff = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(e + 12));
        if (imgOff < 0 || len <= 0 || imgOff + len > data.Length) return 0;
        fixed (byte* p = &data[imgOff])
            return Native.CreateIconFromResourceEx(p, (uint)len, true, 0x00030000, size, size, Native.LR_DEFAULTCOLOR);
    }
}
