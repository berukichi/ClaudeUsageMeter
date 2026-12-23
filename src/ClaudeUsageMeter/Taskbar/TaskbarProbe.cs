using System.Runtime.InteropServices;
using ClaudeUsageMeter.Services;
using Windows.Win32;
using Windows.Win32.System.Com;
using Windows.Win32.UI.Accessibility;

namespace ClaudeUsageMeter.Taskbar;

/// <summary>あるタスクバーの、ある時点の状態。</summary>
/// <param name="Line">タスクバーの並び。Others は空(どれを避けるかは、選んでいる位置で決まるので、並べるときに <see cref="TaskbarProbe.Avoided"/> で入れる)。</param>
/// <param name="Strips">このタスクバーに出ている、同じ作者のほかのアプリの表示。</param>
internal sealed record TaskbarSnapshot(IntPtr Hwnd, Win32.RECT Bounds, double Scale, bool Vertical, TaskbarLine Line, IReadOnlyList<OtherStrip> Strips);

/// <summary>同じ作者のほかのアプリの表示。Side は、位置の目印を付けない古い版なら null。Rule は並べ方の決まりの版(目印がなければ 1)。</summary>
internal sealed record OtherStrip(int Rank, TaskbarSide? Side, Span Span, int Rule);

/// <summary>
/// 標準のタスクバーのボタンの位置を調べる。
///
/// Windows 11 のタスクバーは1枚の画面として描かれていて、ボタンごとのウインドウがないため、画面の読み上げなどに
/// 使われる UI オートメーションから位置を読み取る。読むだけで、タスクバーやエクスプローラーには手を加えない。
/// </summary>
internal static class TaskbarProbe
{
    private static readonly Lazy<(IUIAutomation Automation, IUIAutomationCondition All, IUIAutomationCacheRequest Cache)> Uia = new(() =>
    {
        var automation = (IUIAutomation)new CUIAutomation();
        // 必要な項目をまとめて取り寄せる(1つずつ聞くと、そのたびにエクスプローラーとのやり取りが発生する)。
        var cache = automation.CreateCacheRequest();
        cache.AddProperty(UIA_PROPERTY_ID.UIA_ClassNamePropertyId);
        cache.AddProperty(UIA_PROPERTY_ID.UIA_AutomationIdPropertyId);
        cache.AddProperty(UIA_PROPERTY_ID.UIA_BoundingRectanglePropertyId);
        return (automation, automation.CreateTrueCondition(), cache);
    });

    /// <summary>メイン(と、all なら他のモニター)のタスクバー。</summary>
    public static List<IntPtr> FindTaskbars(bool all)
    {
        var found = new List<IntPtr>();
        foreach (string name in all ? new[] { "Shell_TrayWnd", "Shell_SecondaryTrayWnd" } : new[] { "Shell_TrayWnd" })
        {
            for (var hwnd = IntPtr.Zero; (hwnd = Win32.FindWindowEx(IntPtr.Zero, hwnd, name, null)) != IntPtr.Zero;)
            {
                found.Add(hwnd);
            }
        }
        return found;
    }

    /// <summary>このアプリの優先順位(<see cref="TaskbarOrder"/>)。</summary>
    private const int Rank = TaskbarOrder.UsageMeter;

    /// <summary>表示のウインドウに、優先順位と選んでいる位置の目印を付ける。位置を変えたら付け直す。</summary>
    public static void Mark(IntPtr strip, TaskbarSide side)
    {
        SetPropW(strip, TaskbarOrder.RankProperty, Rank);
        SetPropW(strip, TaskbarOrder.SideProperty, (int)side + 1);
        SetPropW(strip, TaskbarOrder.RuleProperty, TaskbarOrder.RuleVersion);
    }

    /// <summary>
    /// strips のうち、side を選んでいるこのアプリが避けるもの。
    /// 古い決まりで動く版が 1 つでも出ていれば、全員が古い決まりに合わせる(新旧の決まりが混ざると、
    /// 避ける向きが 3 つで一周して、いつまでも位置が決まらないことがあるため)。
    /// </summary>
    public static List<Span> Avoided(IReadOnlyList<OtherStrip> strips, TaskbarSide side)
    {
        bool legacy = strips.Any(o => o.Rule < TaskbarOrder.RuleVersion);
        return strips.Where(o => TaskbarOrder.Avoids(Rank, side, o.Rank, o.Side, legacy ? 1 : o.Rule)).Select(o => o.Span).ToList();
    }

    /// <summary>このタスクバーに出ている、同じ作者のほかのアプリの表示(重ならないかを確かめる相手)。</summary>
    private static List<OtherStrip> FindOtherStrips(Win32.RECT bar, bool vertical)
    {
        var found = new List<OtherStrip>();
        EnumWindows((hwnd, _) =>
        {
            int rank = (int)GetPropW(hwnd, TaskbarOrder.RankProperty);
            if (rank > 0 && rank != Rank && IsWindowVisible(hwnd) && Win32.GetWindowRect(hwnd, out var r) &&
                r.Left < bar.Right && r.Right > bar.Left && r.Top < bar.Bottom && r.Bottom > bar.Top)
            {
                int side = (int)GetPropW(hwnd, TaskbarOrder.SideProperty) - 1;
                int rule = Math.Max(1, (int)GetPropW(hwnd, TaskbarOrder.RuleProperty));
                found.Add(new OtherStrip(rank, Enum.IsDefined(typeof(TaskbarSide), side) ? (TaskbarSide)side : null, Along(r, vertical), rule));
            }
            return true;
        }, IntPtr.Zero);
        return found;
    }

    /// <summary>
    /// ほかのアプリの表示の今の様子(位置・選んでいる位置・出ているか)。変わったら並び直すための比較用で、
    /// ウインドウの目印を見るだけなので軽い(UI オートメーションは使わない)。
    /// </summary>
    public static string OtherStripsKey(IntPtr taskbar)
    {
        if (!Win32.GetWindowRect(taskbar, out var bounds))
        {
            return "";
        }
        var strips = FindOtherStrips(bounds, bounds.Height > bounds.Width);
        return string.Join(";", strips.OrderBy(o => o.Rank).Select(o => $"{o.Rank}:{o.Side}:{o.Rule}:{o.Span.Start}-{o.Span.End}"));
    }

    private delegate bool EnumProc(IntPtr hwnd, IntPtr param);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumProc proc, IntPtr param);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hwnd);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool SetPropW(IntPtr hwnd, string name, IntPtr value);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr GetPropW(IntPtr hwnd, string name);

    /// <summary>位置を調べる。読み取れなければ null。時間がかかることがあるので、UI スレッド以外(MTA)から呼ぶ。</summary>
    public static TaskbarSnapshot? Measure(IntPtr taskbar)
    {
        if (!Win32.GetWindowRect(taskbar, out var bounds) || bounds.Width <= 0 || bounds.Height <= 0)
        {
            return null;
        }
        bool vertical = bounds.Height > bounds.Width;
        var bar = Along(bounds, vertical);
        var buttons = new List<Span>();
        var others = new List<Span>();
        bool hasStart = false;
        try
        {
            var (automation, all, cache) = Uia.Value;
            var root = automation.ElementFromHandle(new(taskbar));
            var elements = root.FindAllBuildCache(TreeScope.TreeScope_Descendants, all, cache);
            for (int i = 0; i < elements.Length; i++)
            {
                var element = elements.GetElement(i);
                string className = Text(element.CachedClassName), id = Text(element.CachedAutomationId);
                var r = element.CachedBoundingRectangle;
                var span = Along(new Win32.RECT(r.left, r.top, r.right, r.bottom), vertical);
                if (span.Length <= 0 || span.Length >= bar.Length)
                {
                    continue;
                }
                if (id == "WidgetsButton" || className.StartsWith("SystemTray.", StringComparison.Ordinal))
                {
                    others.Add(span);
                }
                else if (id.EndsWith("Button", StringComparison.Ordinal) || className.StartsWith("Taskbar.", StringComparison.Ordinal))
                {
                    hasStart |= id == "StartButton";
                    buttons.Add(span);
                }
            }
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException)
        {
            return null; // エクスプローラーの再起動中など。次の機会に調べ直す。
        }
        if (!hasStart)
        {
            return null;
        }
        var icons = new Span(buttons.Min(b => b.Start), buttons.Max(b => b.End));
        int leading = others.Where(o => o.End <= icons.Start).Select(o => o.End).DefaultIfEmpty(bar.Start).Max();
        int trailing = others.Where(o => o.Start >= icons.End).Select(o => o.Start).DefaultIfEmpty(bar.End).Min();
        var strips = FindOtherStrips(bounds, vertical);
        return new TaskbarSnapshot(taskbar, bounds, Win32.GetDpiForWindow(taskbar) / 96.0, vertical,
            new TaskbarLine(bar, icons, Array.Empty<Span>(), leading, trailing), strips);
    }

    private static Span Along(Win32.RECT r, bool vertical) => vertical ? new Span(r.Top, r.Bottom) : new Span(r.Left, r.Right);

    private static unsafe string Text(Windows.Win32.Foundation.BSTR value)
    {
        string text = value.ToString() ?? "";
        Marshal.FreeBSTR((IntPtr)value.Value);
        return text;
    }
}
