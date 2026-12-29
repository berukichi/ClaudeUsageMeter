namespace ClaudeUsageMeter.Taskbar;

/// <summary>
/// 表示の出し入れや重なり順に関わるウインドウの変化を知らせる。UI スレッドで使う。
///
/// 位置の変化はマウスの動きなども含めて大量に届くので、タスクバーと、アクティブなウインドウのスレッドのものだけを受け取る。
/// </summary>
internal sealed class WindowEvents : IDisposable
{
    private readonly Win32.WinEventProc _proc; // GC に回収されないよう保持する
    private readonly List<IntPtr> _always = new();
    private readonly Dictionary<uint, IntPtr> _taskbarThreads = new();
    private HashSet<IntPtr> _taskbars = new();
    private IntPtr _front;
    private uint _frontThread;
    private IntPtr _frontHook;

    /// <summary>アクティブなウインドウが変わった。</summary>
    public event Action? ForegroundChanged;

    /// <summary>重なり順、最小化、タスクバーやアクティブなウインドウの位置が変わった(続けて何度も届く)。</summary>
    public event Action? Moved;

    public WindowEvents()
    {
        _proc = OnEvent;
        _always.Add(Hook(Win32.EVENT_SYSTEM_FOREGROUND, Win32.EVENT_SYSTEM_FOREGROUND, 0));
        _always.Add(Hook(Win32.EVENT_SYSTEM_MINIMIZESTART, Win32.EVENT_SYSTEM_MINIMIZEEND, 0));
        _always.Add(Hook(Win32.EVENT_OBJECT_REORDER, Win32.EVENT_OBJECT_REORDER, 0));
        FollowFront(Win32.GetForegroundWindow());
    }

    /// <summary>位置を見張るタスクバー。エクスプローラーが再起動するとスレッドも変わるので、そのたびに渡す。</summary>
    public void Follow(IReadOnlyCollection<IntPtr> taskbars)
    {
        _taskbars = taskbars.ToHashSet();
        var threads = _taskbars.Select(t => Win32.GetWindowThreadProcessId(t, out _)).Where(t => t != 0).ToHashSet();
        foreach (uint gone in _taskbarThreads.Keys.Where(t => !threads.Contains(t)).ToList())
        {
            _taskbarThreads.Remove(gone, out var hook);
            Win32.UnhookWinEvent(hook);
        }
        foreach (uint thread in threads.Where(t => !_taskbarThreads.ContainsKey(t)))
        {
            _taskbarThreads[thread] = Hook(Win32.EVENT_OBJECT_LOCATIONCHANGE, Win32.EVENT_OBJECT_LOCATIONCHANGE, thread);
        }
    }

    private void FollowFront(IntPtr hwnd)
    {
        _front = hwnd;
        uint thread = Win32.GetWindowThreadProcessId(hwnd, out _);
        if (thread == _frontThread)
        {
            return;
        }
        Win32.UnhookWinEvent(_frontHook);
        _frontThread = thread;
        _frontHook = thread == 0 ? IntPtr.Zero : Hook(Win32.EVENT_OBJECT_LOCATIONCHANGE, Win32.EVENT_OBJECT_LOCATIONCHANGE, thread);
    }

    private IntPtr Hook(uint min, uint max, uint thread) =>
        Win32.SetWinEventHook(min, max, IntPtr.Zero, _proc, 0, thread, Win32.WINEVENT_OUTOFCONTEXT);

    private void OnEvent(IntPtr hook, uint eventId, IntPtr hwnd, int idObject, int idChild, uint thread, uint time)
    {
        switch (eventId)
        {
            case Win32.EVENT_SYSTEM_FOREGROUND:
                FollowFront(hwnd);
                ForegroundChanged?.Invoke();
                break;
            case Win32.EVENT_OBJECT_LOCATIONCHANGE:
                // カーソルや、ウインドウの中の部品の動きは関係ない。
                if (idObject == 0 /* OBJID_WINDOW */ && idChild == 0 && (hwnd == _front || _taskbars.Contains(hwnd)))
                {
                    Moved?.Invoke();
                }
                break;
            case Win32.EVENT_OBJECT_REORDER:
                // ウインドウどうしの重なり順の変化は、デスクトップの子の並びの変化として届く。
                if (hwnd == Win32.GetDesktopWindow())
                {
                    Moved?.Invoke();
                }
                break;
            default:
                Moved?.Invoke();
                break;
        }
    }

    public void Dispose()
    {
        foreach (var hook in _always.Concat(_taskbarThreads.Values).Append(_frontHook).Where(h => h != IntPtr.Zero))
        {
            Win32.UnhookWinEvent(hook);
        }
        _always.Clear();
        _taskbarThreads.Clear();
        _frontHook = IntPtr.Zero;
    }
}
