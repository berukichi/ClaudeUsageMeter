using System.Runtime.InteropServices;
using System.Text;
using ClaudeUsageMeter.Taskbar;

namespace ClaudeUsageMeter;

/// <summary>ウインドウの制御に使う Win32 API。</summary>
internal static class Win32
{
    [StructLayout(LayoutKind.Sequential)]
    public struct POINT
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    public record struct RECT(int Left, int Top, int Right, int Bottom)
    {
        public readonly int Width => Right - Left;
        public readonly int Height => Bottom - Top;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MONITORINFO
    {
        public int Size;
        public RECT Monitor;
        public RECT Work;
        public uint Flags;
    }

    public static readonly IntPtr HWND_TOPMOST = new(-1);
    public const int GWL_EXSTYLE = -20;
    public const int WS_EX_TOOLWINDOW = 0x00000080;
    public const int WS_EX_NOACTIVATE = 0x08000000;
    public const uint SWP_NOSIZE = 0x0001;
    public const uint SWP_NOMOVE = 0x0002;
    public const uint SWP_NOZORDER = 0x0004;
    public const uint SWP_NOACTIVATE = 0x0010;
    public const uint SWP_FRAMECHANGED = 0x0020;
    private const uint GW_HWNDNEXT = 2;

    public delegate void WinEventProc(IntPtr hook, uint eventId, IntPtr hwnd, int idObject, int idChild, uint thread, uint time);

    public const uint EVENT_SYSTEM_FOREGROUND = 0x0003;
    public const uint EVENT_SYSTEM_MINIMIZESTART = 0x0016;
    public const uint EVENT_SYSTEM_MINIMIZEEND = 0x0017;
    public const uint EVENT_OBJECT_REORDER = 0x8004;
    public const uint EVENT_OBJECT_LOCATIONCHANGE = 0x800B;
    public const uint WINEVENT_OUTOFCONTEXT = 0;

    [DllImport("user32.dll")]
    public static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr module, WinEventProc proc, uint process, uint thread, uint flags);

    [DllImport("user32.dll")]
    public static extern bool UnhookWinEvent(IntPtr hook);

    [DllImport("user32.dll")]
    public static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint processId);

    [DllImport("user32.dll")]
    public static extern bool IsWindow(IntPtr hwnd);

    [DllImport("user32.dll")]
    public static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);

    [DllImport("user32.dll")]
    public static extern uint GetDpiForWindow(IntPtr hwnd);

    [DllImport("user32.dll")]
    public static extern bool GetCursorPos(out POINT point);

    [DllImport("user32.dll")]
    public static extern int GetSystemMetrics(int index);

    [DllImport("user32.dll")]
    public static extern bool PostMessageW(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    public static extern bool ScreenToClient(IntPtr hwnd, ref POINT point);

    [DllImport("user32.dll")]
    public static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    public static extern IntPtr GetDesktopWindow();

    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "RegisterWindowMessageW")]
    public static extern uint RegisterWindowMessage(string name);

    [DllImport("user32.dll")]
    public static extern bool SetForegroundWindow(IntPtr hwnd);

    [DllImport("user32.dll")]
    public static extern bool AllowSetForegroundWindow(int processId);

    [DllImport("user32.dll")]
    public static extern bool SetWindowPos(IntPtr hwnd, IntPtr insertAfter, int x, int y, int cx, int cy, uint flags);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    public static extern IntPtr GetWindowLongPtr(IntPtr hwnd, int index);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    public static extern IntPtr SetWindowLongPtr(IntPtr hwnd, int index, IntPtr value);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "FindWindowExW")]
    public static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string? className, string? title);

    [DllImport("user32.dll")]
    private static extern IntPtr GetWindow(IntPtr hwnd, uint command);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassNameW(IntPtr hwnd, StringBuilder name, int count);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);

    [DllImport("user32.dll")]
    private static extern bool GetMonitorInfoW(IntPtr monitor, ref MONITORINFO info);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hwnd, int command);

    /// <summary>
    /// 「デスクトップを表示」やほかのアプリの操作で、最小化されたり、隠されたり、動かされたりしていたら元に戻す。
    /// </summary>
    public static void KeepInPlace(IntPtr hwnd, RECT place)
    {
        if (IsIconic(hwnd) || !IsWindowVisible(hwnd))
        {
            ShowWindow(hwnd, 4 /* SW_SHOWNOACTIVATE */);
        }
        if (GetWindowRect(hwnd, out var now) && now != place)
        {
            SetWindowPos(hwnd, IntPtr.Zero, place.Left, place.Top, place.Width, place.Height, SWP_NOZORDER | SWP_NOACTIVATE);
        }
    }

    public static string ClassName(IntPtr hwnd)
    {
        var name = new StringBuilder(256);
        return GetClassNameW(hwnd, name, name.Capacity) > 0 ? name.ToString() : "";
    }

    public static RECT MonitorBounds(IntPtr hwnd)
    {
        var info = new MONITORINFO { Size = Marshal.SizeOf<MONITORINFO>() };
        return GetMonitorInfoW(MonitorFromWindow(hwnd, 2 /* MONITOR_DEFAULTTONEAREST */), ref info) ? info.Monitor : default;
    }

    /// <summary>upper が lower より手前にあるか。</summary>
    public static bool IsAbove(IntPtr upper, IntPtr lower)
    {
        var hwnd = upper;
        for (int i = 0; i < 2000 && hwnd != IntPtr.Zero; i++)
        {
            if (hwnd == lower)
            {
                return true;
            }
            hwnd = GetWindow(hwnd, GW_HWNDNEXT);
        }
        return false;
    }

    // ===== 全画面のアプリ =====

    private const int GWL_STYLE = -16;
    private const long WS_CAPTION = 0x00C00000, WS_THICKFRAME = 0x00040000;
    private const long WS_EX_TOPMOST = 0x00000008, WS_EX_TRANSPARENT = 0x00000020;

    [DllImport("user32.dll")]
    private static extern IntPtr GetTopWindow(IntPtr parent);

    [DllImport("user32.dll")]
    private static extern bool IsZoomed(IntPtr hwnd);

    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(IntPtr hwnd, int attribute, out int value, int size);

    [DllImport("shell32.dll")]
    private static extern int SHQueryUserNotificationState(out int state);

    /// <summary>
    /// このウインドウと同じモニターを、全画面のアプリ(ゲームや動画など)が覆っているか。
    /// 別のモニターのアプリがアクティブなときも、このモニターの手前にあるウインドウで判断する(<see cref="FullScreenRule"/>)。
    /// </summary>
    public static bool IsCoveredByFullScreen(IntPtr hwnd)
    {
        var monitor = MonitorFromWindow(hwnd, 2 /* MONITOR_DEFAULTTONEAREST */);
        var info = new MONITORINFO { Size = Marshal.SizeOf<MONITORINFO>() };
        if (!GetMonitorInfoW(monitor, ref info))
        {
            return false;
        }
        var front = GetForegroundWindow();
        return FullScreenRule.IsCovered(Describe(front, front, monitor, info), WindowsFromTop().Select(w => Describe(w, front, monitor, info)).OfType<ScreenWindow>());
    }

    private static IEnumerable<IntPtr> WindowsFromTop()
    {
        var hwnd = GetTopWindow(IntPtr.Zero);
        for (int i = 0; i < 2000 && hwnd != IntPtr.Zero; i++)
        {
            yield return hwnd;
            hwnd = GetWindow(hwnd, GW_HWNDNEXT);
        }
    }

    /// <summary>判定に使う情報。画面に見えていないウインドウなら null。</summary>
    private static ScreenWindow? Describe(IntPtr hwnd, IntPtr front, IntPtr monitor, in MONITORINFO info)
    {
        if (hwnd == IntPtr.Zero || !IsWindowVisible(hwnd) || IsIconic(hwnd) || !GetWindowRect(hwnd, out var r) || r.Width <= 1 || r.Height <= 1)
        {
            return null;
        }
        // 別の仮想デスクトップのウインドウや、休止中のストアアプリは、「見えている」のに画面には出ていない。
        if (DwmGetWindowAttribute(hwnd, 14 /* DWMWA_CLOAKED */, out int cloaked, sizeof(int)) == 0 && cloaked != 0)
        {
            return null;
        }
        long ex = GetWindowLongPtr(hwnd, GWL_EXSTYLE);
        var kind = ClassName(hwnd) switch
        {
            "Progman" or "WorkerW" => ScreenWindowKind.Desktop,
            "Shell_TrayWnd" or "Shell_SecondaryTrayWnd" or "XamlExplorerHostIslandWindow" or "Windows.UI.Core.CoreWindow" => ScreenWindowKind.Shell,
            _ => (ex & (WS_EX_TRANSPARENT | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW)) != 0 ? ScreenWindowKind.Overlay : ScreenWindowKind.App,
        };
        bool covers = r.Left <= info.Monitor.Left && r.Top <= info.Monitor.Top && r.Right >= info.Monitor.Right && r.Bottom >= info.Monitor.Bottom;
        bool fullScreen = false;
        if (covers)
        {
            bool framed = IsZoomed(hwnd) && (GetWindowLongPtr(hwnd, GWL_STYLE) & (WS_CAPTION | WS_THICKFRAME)) != 0;
            bool reserved = info.Work != info.Monitor;
            bool exclusive = framed && !reserved && hwnd == front && SHQueryUserNotificationState(out int state) == 0 && state == 3 /* QUNS_RUNNING_D3D_FULL_SCREEN */;
            fullScreen = FullScreenRule.IsFullScreen(covers, reserved, framed, exclusive);
        }
        return new ScreenWindow(kind, MonitorFromWindow(hwnd, 0 /* MONITOR_DEFAULTTONULL */) == monitor, fullScreen, (ex & WS_EX_TOPMOST) != 0);
    }

    // ===== 枠のないウインドウ =====

    private const uint WM_GETMINMAXINFO = 0x0024;
    private const uint WM_NCCALCSIZE = 0x0083;

    private delegate IntPtr SubclassProcDelegate(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam, UIntPtr id, UIntPtr refData);

    [DllImport("comctl32.dll")]
    private static extern bool SetWindowSubclass(IntPtr hwnd, SubclassProcDelegate proc, UIntPtr id, UIntPtr refData);

    [DllImport("comctl32.dll")]
    private static extern IntPtr DefSubclassProc(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    private static readonly SubclassProcDelegate NoFrame = (hwnd, msg, wParam, lParam, _, _) =>
    {
        if (msg == WM_NCCALCSIZE && wParam != IntPtr.Zero)
        {
            return IntPtr.Zero;
        }
        var result = DefSubclassProc(hwnd, msg, wParam, lParam);
        if (msg == WM_GETMINMAXINFO)
        {
            Marshal.StructureToPtr(new POINT { X = 1, Y = 1 }, lParam + 3 * Marshal.SizeOf<POINT>(), false); // ptMinTrackSize
        }
        return result;
    };

    /// <summary>
    /// 枠を消す。WinUI で枠とタイトルバーを外しても細い枠(WS_DLGFRAME)が残り、スタイルを外しても付け直されるため、
    /// WM_NCCALCSIZE に「縁の大きさは 0」と答えて、ウインドウ全体を中身で埋める。
    /// 縦一列のパネルなども作れるように、Windows が決めている最小の幅の制限もなくす。
    /// </summary>
    public static void RemoveFrame(IntPtr hwnd, bool roundCorners)
    {
        SetWindowSubclass(hwnd, NoFrame, 1, 0);
        SetWindowPos(hwnd, IntPtr.Zero, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE | SWP_FRAMECHANGED);
        int corner = roundCorners ? 2 /* DWMWCP_ROUND */ : 1 /* DWMWCP_DONOTROUND */;
        DwmSetWindowAttribute(hwnd, 33 /* DWMWA_WINDOW_CORNER_PREFERENCE */, ref corner, sizeof(int));
        int noBorder = unchecked((int)0xFFFFFFFE); // DWMWA_COLOR_NONE
        DwmSetWindowAttribute(hwnd, 34 /* DWMWA_BORDER_COLOR */, ref noBorder, sizeof(int));
    }

    public static void AddExStyle(IntPtr hwnd, int style) =>
        SetWindowLongPtr(hwnd, GWL_EXSTYLE, GetWindowLongPtr(hwnd, GWL_EXSTYLE) | style);
}
