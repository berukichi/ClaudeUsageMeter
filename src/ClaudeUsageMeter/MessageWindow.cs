using System.Runtime.InteropServices;

namespace ClaudeUsageMeter;

/// <summary>
/// 通知領域のアイコンやショートカットキーの知らせを受け取るための、表示しないウインドウ。
/// エクスプローラーの再起動の知らせ(TaskbarCreated)も受け取れるよう、メッセージ専用ではない普通のウインドウにする。
/// </summary>
internal sealed class MessageWindow : IDisposable
{
    private readonly WndProc _proc; // GC に回収されないよう保持する

    /// <summary>ウインドウクラスの名前(2つ目の起動が、動いているほうを探すのに使う)。</summary>
    public const string ClassName = AppInfo.Id + ".Messages";

    public IntPtr Handle { get; }

    /// <summary>メッセージを受け取った(番号、wParam、lParam)。</summary>
    public event Action<uint, IntPtr, IntPtr>? Received;

    public MessageWindow()
    {
        _proc = (hwnd, msg, wParam, lParam) =>
        {
            Received?.Invoke(msg, wParam, lParam);
            return DefWindowProcW(hwnd, msg, wParam, lParam);
        };
        var cls = new WNDCLASS { Proc = Marshal.GetFunctionPointerForDelegate(_proc), Instance = GetModuleHandleW(null), ClassName = ClassName };
        RegisterClassW(ref cls);
        Handle = CreateWindowExW(0, cls.ClassName, AppInfo.Name, 0, 0, 0, 0, 0, IntPtr.Zero, IntPtr.Zero, cls.Instance, IntPtr.Zero);
    }

    public void Dispose() => DestroyWindow(Handle);

    private delegate IntPtr WndProc(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WNDCLASS
    {
        public uint Style;
        public IntPtr Proc;
        public int ClassExtra, WindowExtra;
        public IntPtr Instance, Icon, Cursor, Background;
        public string? MenuName;
        public string ClassName;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern ushort RegisterClassW(ref WNDCLASS cls);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr CreateWindowExW(uint exStyle, string className, string title, uint style, int x, int y, int width, int height, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr param);

    [DllImport("user32.dll")]
    private static extern IntPtr DefWindowProcW(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool DestroyWindow(IntPtr hwnd);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr GetModuleHandleW(string? name);
}
