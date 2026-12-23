using System.Runtime.InteropServices;

namespace ClaudeUsageMeter;

/// <summary>通知領域のアイコンと右クリックメニュー。</summary>
internal sealed class TrayIcon : IDisposable
{
    public sealed record Item(string Text, Action Action, bool Checked = false);

    private const uint WM_TRAY = 0x8001, WM_LBUTTONUP = 0x0202, WM_CONTEXTMENU = 0x007B, WM_NULL = 0;
    private const uint NIM_ADD = 0, NIM_DELETE = 2, NIM_SETVERSION = 4;

    private readonly IntPtr _hwnd;
    private readonly IntPtr _icon;
    private readonly uint _taskbarCreated = RegisterWindowMessageW("TaskbarCreated");
    private readonly Action _clicked;
    private readonly Func<IReadOnlyList<Item?>> _menu;

    /// <param name="menu">開くたびに呼ばれ、メニューの項目を返す(null は区切り線)。</param>
    public TrayIcon(MessageWindow window, string iconPath, Action clicked, Func<IReadOnlyList<Item?>> menu)
    {
        _clicked = clicked;
        _menu = menu;
        _hwnd = window.Handle;
        window.Received += OnMessage;
        _icon = LoadImageW(IntPtr.Zero, iconPath, 1 /* IMAGE_ICON */, GetSystemMetrics(49), GetSystemMetrics(50), 0x10 /* LR_LOADFROMFILE */);
        Show();
    }

    private void Show()
    {
        var data = Data();
        Shell_NotifyIconW(NIM_ADD, ref data);
        Shell_NotifyIconW(NIM_SETVERSION, ref data);
    }

    /// <summary>通知(Windows 11 ではトーストとして出る)。</summary>
    public void Notify(string title, string text, bool silent)
    {
        var data = Data();
        data.Flags = 0x10; // NIF_INFO
        data.InfoTitle = title.Length > 63 ? title[..63] : title;
        data.Info = text.Length > 255 ? text[..255] : text;
        data.InfoFlags = 0x1 | (silent ? 0x10u : 0u); // NIIF_INFO(| NIIF_NOSOUND)
        Shell_NotifyIconW(1 /* NIM_MODIFY */, ref data);
    }

    private NOTIFYICONDATA Data() => new()
    {
        Size = Marshal.SizeOf<NOTIFYICONDATA>(),
        Hwnd = _hwnd,
        Id = 1,
        Flags = 0x1 | 0x2 | 0x4 | 0x80, // メッセージ・アイコン・ツールチップ(標準の表示を使う)
        CallbackMessage = WM_TRAY,
        Icon = _icon,
        Tip = AppInfo.Name,
        Info = "",
        InfoTitle = "",
        Version = 4,
    };

    private void OnMessage(uint msg, IntPtr wParam, IntPtr lParam)
    {
        if (msg == _taskbarCreated)
        {
            Show(); // エクスプローラーが再起動すると、アイコンは消えてしまう
        }
        else if (msg == WM_TRAY)
        {
            uint what = (uint)(lParam.ToInt64() & 0xFFFF);
            if (what == WM_LBUTTONUP)
            {
                _clicked();
            }
            else if (what == WM_CONTEXTMENU)
            {
                ShowMenu();
            }
        }
    }

    private void ShowMenu()
    {
        var items = _menu();
        var menu = CreatePopupMenu();
        for (int i = 0; i < items.Count; i++)
        {
            AppendMenuW(menu, items[i] == null ? 0x800u /* MF_SEPARATOR */ : items[i]!.Checked ? 0x8u /* MF_CHECKED */ : 0, (nuint)(i + 1), items[i]?.Text);
        }
        Win32.GetCursorPos(out var cursor);
        Win32.SetForegroundWindow(_hwnd); // メニューの外を押したときに閉じるために必要
        int chosen = TrackPopupMenuEx(menu, 0x100 /* TPM_RETURNCMD */ | 0x2 /* TPM_RIGHTBUTTON */, cursor.X, cursor.Y, _hwnd, IntPtr.Zero);
        PostMessageW(_hwnd, WM_NULL, IntPtr.Zero, IntPtr.Zero);
        DestroyMenu(menu);
        if (chosen > 0)
        {
            items[chosen - 1]?.Action();
        }
    }

    public void Dispose()
    {
        var data = Data();
        Shell_NotifyIconW(NIM_DELETE, ref data);
        DestroyIcon(_icon);
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NOTIFYICONDATA
    {
        public int Size;
        public IntPtr Hwnd;
        public uint Id, Flags, CallbackMessage;
        public IntPtr Icon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Tip;
        public uint State, StateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Info;
        public uint Version;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string InfoTitle;
        public uint InfoFlags;
        public Guid GuidItem;
        public IntPtr BalloonIcon;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern bool Shell_NotifyIconW(uint message, ref NOTIFYICONDATA data);

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr icon);

    [DllImport("user32.dll")]
    private static extern bool PostMessageW(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern uint RegisterWindowMessageW(string name);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr LoadImageW(IntPtr instance, string name, uint type, int width, int height, uint flags);

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int index);

    [DllImport("user32.dll")]
    private static extern IntPtr CreatePopupMenu();

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool AppendMenuW(IntPtr menu, uint flags, nuint id, string? text);

    [DllImport("user32.dll")]
    private static extern int TrackPopupMenuEx(IntPtr menu, uint flags, int x, int y, IntPtr hwnd, IntPtr param);

    [DllImport("user32.dll")]
    private static extern bool DestroyMenu(IntPtr menu);
}
