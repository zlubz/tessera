using System.Runtime.InteropServices;

namespace Tessera.Setup;

/// <summary>Minimal wrapper over the native Windows task dialog (comctl32 v6), used by the installer and uninstaller.</summary>
public static unsafe partial class TaskDialog
{
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct TASKDIALOG_BUTTON
    {
        public int nButtonID;
        public char* pszButtonText;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct TASKDIALOGCONFIG
    {
        public uint cbSize;
        public nint hwndParent;
        public nint hInstance;
        public int dwFlags;
        public int dwCommonButtons;
        public char* pszWindowTitle;
        public nint hMainIcon;
        public char* pszMainInstruction;
        public char* pszContent;
        public uint cButtons;
        public TASKDIALOG_BUTTON* pButtons;
        public int nDefaultButton;
        public uint cRadioButtons;
        public TASKDIALOG_BUTTON* pRadioButtons;
        public int nDefaultRadioButton;
        public char* pszVerificationText;
        public char* pszExpandedInformation;
        public char* pszExpandedControlText;
        public char* pszCollapsedControlText;
        public nint hFooterIcon;
        public char* pszFooter;
        public delegate* unmanaged<nint, uint, nuint, nint, nint, int> pfCallback;
        public nint lpCallbackData;
        public uint cxWidth;
    }

    [LibraryImport("comctl32.dll")]
    private static partial int TaskDialogIndirect(TASKDIALOGCONFIG* pTaskConfig, int* pnButton, int* pnRadioButton, int* pfVerificationFlagChecked);

    [LibraryImport("user32.dll", EntryPoint = "SendMessageW")]
    private static partial nint SendMessage(nint hWnd, uint msg, nuint wParam, nint lParam);

    private const int TDF_ENABLE_HYPERLINKS = 0x1, TDF_USE_HICON_MAIN = 0x2, TDF_ALLOW_DIALOG_CANCELLATION = 0x8, TDF_USE_COMMAND_LINKS = 0x10,
        TDF_VERIFICATION_FLAG_CHECKED = 0x100, TDF_SHOW_MARQUEE_PROGRESS_BAR = 0x400, TDF_CALLBACK_TIMER = 0x800, TDF_SIZE_TO_CONTENT = 0x1000000;
    public const int TDCBF_OK = 0x1, TDCBF_YES = 0x2, TDCBF_NO = 0x4, TDCBF_CANCEL = 0x8, TDCBF_CLOSE = 0x20;
    public const int IDOK = 1, IDCANCEL = 2, IDYES = 6, IDNO = 7, IDCLOSE = 8;
    private const uint TDN_CREATED = 0, TDN_TIMER = 4;
    private const uint WM_USER = 0x400, TDM_CLICK_BUTTON = WM_USER + 102, TDM_SET_PROGRESS_BAR_MARQUEE = WM_USER + 107, TDM_ENABLE_BUTTON = WM_USER + 111;

    public static readonly nint IconWarning = unchecked((nint)(ushort)-1), IconError = unchecked((nint)(ushort)-2),
        IconInformation = unchecked((nint)(ushort)-3), IconShield = unchecked((nint)(ushort)-4);

    public sealed class Options
    {
        public string Title = "Tessera";
        public string Instruction = "";
        public string Content = "";
        public string? Footer;
        public string? Verification;
        public bool VerificationChecked;
        public (int Id, string Text)[] Buttons = Array.Empty<(int, string)>();
        public int CommonButtons;
        public int DefaultButton;
        public bool CommandLinks = true;
        /// <summary>Either a stock icon (IconInformation…) or an HICON.</summary>
        public nint Icon;
        public bool IconIsHandle;
        public string? Expanded;
    }

    public readonly record struct Result(int Button, bool VerificationChecked);

    public static Result Show(Options o)
    {
        var strings = new List<nint>();
        char* S(string? s)
        {
            if (s is null) return null;
            nint p = Marshal.StringToHGlobalUni(s);
            strings.Add(p);
            return (char*)p;
        }
        var buttons = new TASKDIALOG_BUTTON[o.Buttons.Length];
        for (int i = 0; i < buttons.Length; i++) buttons[i] = new TASKDIALOG_BUTTON { nButtonID = o.Buttons[i].Id, pszButtonText = S(o.Buttons[i].Text) };
        try
        {
            fixed (TASKDIALOG_BUTTON* pb = buttons)
            {
                var cfg = new TASKDIALOGCONFIG
                {
                    cbSize = (uint)sizeof(TASKDIALOGCONFIG),
                    dwFlags = TDF_ALLOW_DIALOG_CANCELLATION | TDF_SIZE_TO_CONTENT
                              | (o.CommandLinks && buttons.Length > 0 ? TDF_USE_COMMAND_LINKS : 0)
                              | (o.VerificationChecked ? TDF_VERIFICATION_FLAG_CHECKED : 0)
                              | (o.IconIsHandle ? TDF_USE_HICON_MAIN : 0),
                    dwCommonButtons = o.CommonButtons,
                    pszWindowTitle = S(o.Title),
                    hMainIcon = o.Icon,
                    pszMainInstruction = S(o.Instruction),
                    pszContent = S(o.Content),
                    cButtons = (uint)buttons.Length,
                    pButtons = buttons.Length > 0 ? pb : null,
                    nDefaultButton = o.DefaultButton,
                    pszVerificationText = S(o.Verification),
                    pszFooter = S(o.Footer),
                    pszExpandedInformation = S(o.Expanded),
                };
                int button = 0, verified = 0;
                int hr = TaskDialogIndirect(&cfg, &button, null, &verified);
                if (hr != 0) throw new COMException("TaskDialogIndirect failed", hr);
                return new Result(button, verified != 0);
            }
        }
        finally
        {
            foreach (var p in strings) Marshal.FreeHGlobal(p);
        }
    }

    // ---------- progress dialog ----------

    private static volatile int s_workDone;

    /// <summary>Shows a marquee progress dialog while <paramref name="work"/> runs on a worker thread. Rethrows its exception.</summary>
    public static void RunWithProgress(string instruction, string content, nint icon, bool iconIsHandle, Action work)
    {
        s_workDone = 0;
        Exception? error = null;
        var worker = new Thread(() =>
        {
            try { work(); }
            catch (Exception ex) { error = ex; }
            finally { s_workDone = 1; }
        }) { IsBackground = true, Name = "Installer work" };

        var strings = new List<nint>();
        char* S(string s) { nint p = Marshal.StringToHGlobalUni(s); strings.Add(p); return (char*)p; }
        try
        {
            var cfg = new TASKDIALOGCONFIG
            {
                cbSize = (uint)sizeof(TASKDIALOGCONFIG),
                dwFlags = TDF_SHOW_MARQUEE_PROGRESS_BAR | TDF_CALLBACK_TIMER | TDF_SIZE_TO_CONTENT | (iconIsHandle ? TDF_USE_HICON_MAIN : 0),
                dwCommonButtons = TDCBF_CLOSE,
                pszWindowTitle = S("Tessera"),
                hMainIcon = icon,
                pszMainInstruction = S(instruction),
                pszContent = S(content),
                pfCallback = &ProgressCallback,
            };
            worker.Start();
            int button = 0;
            TaskDialogIndirect(&cfg, &button, null, null);
            worker.Join();
        }
        finally
        {
            foreach (var p in strings) Marshal.FreeHGlobal(p);
        }
        if (error is not null) throw new InstallerException(error.Message, error);
    }

    [UnmanagedCallersOnly]
    private static int ProgressCallback(nint hwnd, uint msg, nuint wParam, nint lParam, nint refData)
    {
        switch (msg)
        {
            case TDN_CREATED:
                SendMessage(hwnd, TDM_SET_PROGRESS_BAR_MARQUEE, 1, 30);
                SendMessage(hwnd, TDM_ENABLE_BUTTON, IDCLOSE, 0);
                break;
            case TDN_TIMER:
                if (s_workDone == 1)
                {
                    SendMessage(hwnd, TDM_ENABLE_BUTTON, IDCLOSE, 1);
                    SendMessage(hwnd, TDM_CLICK_BUTTON, IDCLOSE, 0);
                }
                break;
            case 2: /* TDN_BUTTON_CLICKED */
                return s_workDone == 1 ? 0 : 1; // S_FALSE keeps the dialog open until work finishes
        }
        return 0;
    }
}

public sealed class InstallerException(string message, Exception? inner = null) : Exception(message, inner);
