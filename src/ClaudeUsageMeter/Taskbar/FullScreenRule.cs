namespace ClaudeUsageMeter.Taskbar;

/// <summary>全画面の判定で見分けるウインドウの種類。</summary>
public enum ScreenWindowKind
{
    /// <summary>ふつうのアプリ。</summary>
    App,

    /// <summary>ほかのウインドウに重ねて出す補助の表示(ゲームのオーバーレイや、このアプリの表示など)。</summary>
    Overlay,

    /// <summary>タスクバーやスタートメニューなど、Windows の画面。</summary>
    Shell,

    /// <summary>デスクトップ。ここより奥には何も見えない。</summary>
    Desktop,
}

/// <summary>あるモニターから見た、1つのウインドウ。</summary>
/// <param name="OnMonitor">そのモニターにあるか。</param>
/// <param name="FullScreen">そのモニターを全画面で覆っているか。</param>
/// <param name="Topmost">いつも手前に表示されるウインドウか。</param>
public readonly record struct ScreenWindow(ScreenWindowKind Kind, bool OnMonitor, bool FullScreen, bool Topmost);

/// <summary>
/// モニターが全画面のアプリ(ゲームや動画など)に覆われているかの決まり。
/// 別のモニターのアプリを使っている間も、全画面のアプリの上に表示を出さないよう、モニターごとに判断する。
/// </summary>
public static class FullScreenRule
{
    /// <summary>
    /// モニターを覆っているウインドウを、全画面とみなすか。
    /// タスクバーが場所を取っているモニターでは、最大化してもタスクバーの分は残るので、覆っていれば全画面。
    /// 自動的に隠れるタスクバーでは最大化でも全体を覆うため、枠のある最大化は全画面とみなさない。
    /// </summary>
    /// <param name="exclusive">Windows が、全画面のゲームが動いていると言っているか(枠を残したまま全画面にするゲームのため)。</param>
    public static bool IsFullScreen(bool covers, bool taskbarReserved, bool maximizedWithFrame, bool exclusive) =>
        covers && (taskbarReserved || !maximizedWithFrame || exclusive);

    /// <param name="front">アクティブなウインドウ。なければ null。</param>
    /// <param name="fromTop">見えているウインドウを、手前から順に。</param>
    public static bool IsCovered(ScreenWindow? front, IEnumerable<ScreenWindow> fromTop)
    {
        // このモニターのウインドウを使っているなら、それだけで決まる(デスクトップは全モニターにまたがるので除く)。
        if (front is { } f && f.Kind != ScreenWindowKind.Desktop && (f.OnMonitor || f.FullScreen))
        {
            return f.Kind != ScreenWindowKind.Shell && f.FullScreen;
        }
        foreach (var window in fromTop)
        {
            if (window.Kind == ScreenWindowKind.Desktop)
            {
                return false;
            }
            if (window.Kind != ScreenWindowKind.App)
            {
                continue;
            }
            if (window.FullScreen)
            {
                return true;
            }
            // 小さく手前に出し続ける表示(ミニプレーヤーなど)の奥には、全画面のアプリがありうる。
            if (window.OnMonitor && !window.Topmost)
            {
                return false;
            }
        }
        return false;
    }
}
