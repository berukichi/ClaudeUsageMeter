using ClaudeUsageMeter.Services;
using Microsoft.UI.Dispatching;

namespace ClaudeUsageMeter.Taskbar;

/// <summary>
/// タスクバーの表示の管理。対象のタスクバーごとに <see cref="TaskbarStrip"/> を1つ置き、位置と重なり順を保つ。
///
/// 標準のアイコンの並びは、アプリを開いたり閉じたりすると変わる。変わったことを直接知らせてもらう方法はないので、
/// アクティブなウインドウが変わったときと、数秒おきに位置を調べ直す。
/// </summary>
internal sealed class TaskbarHost : IDisposable
{
    private readonly SettingsStore _settings;
    private readonly StripActions _actions;
    private readonly List<TaskbarStrip> _strips = new();
    private readonly DispatcherQueueTimer _watch;
    private readonly DispatcherQueueTimer _measure;
    private readonly DispatcherQueueTimer _settle;
    private readonly DispatcherQueueTimer _others;
    private readonly Win32.WinEventProc _onForeground;
    private readonly IntPtr _hook;
    private int _settleCount;

    public TaskbarHost(SettingsStore settings, DispatcherQueue queue, StripActions actions)
    {
        _settings = settings;
        _actions = actions;

        // 重なり順・全画面のアプリ・自動的に隠れるタスクバーの確認。ウインドウの情報を少し見るだけなので軽い。
        _watch = queue.CreateTimer();
        _watch.Interval = TimeSpan.FromMilliseconds(250);
        _watch.Tick += (_, _) => _strips.ForEach(s => s.UpdateVisibility());

        // 位置の調べ直し。タスクバーの増減(モニターの抜き差しやエクスプローラーの再起動)もここで見つける。
        _measure = queue.CreateTimer();
        _measure.Interval = TimeSpan.FromSeconds(5);
        _measure.Tick += (_, _) => Sync();

        // QuickSlot・TrayAudioMixer・Kotoha の表示が出た・消えた・動いたら、すぐに並び直す(5 秒待たない)。
        _others = queue.CreateTimer();
        _others.Interval = TimeSpan.FromSeconds(1);
        _others.Tick += (_, _) => _strips.ForEach(s => s.CheckOthers());

        // アクティブなウインドウが変わったあと、ボタンの増減やアニメーションが落ち着くまで何度か調べる。
        _settle = queue.CreateTimer();
        _settle.Interval = TimeSpan.FromMilliseconds(250);
        _settle.Tick += (_, _) =>
        {
            _strips.ForEach(s => s.Measure());
            if (--_settleCount <= 0)
            {
                _settle.Stop();
            }
        };

        _onForeground = (_, _, _, _, _, _, _) =>
        {
            _strips.ForEach(s => s.UpdateVisibility());
            if (_strips.Count > 0)
            {
                _settleCount = 3;
                _settle.Start();
            }
        };
        _hook = Win32.SetWinEventHook(Win32.EVENT_SYSTEM_FOREGROUND, Win32.EVENT_SYSTEM_FOREGROUND, IntPtr.Zero, _onForeground, 0, 0, Win32.WINEVENT_OUTOFCONTEXT);
        _settings.Changed += Apply;
        Apply();
    }

    private void Apply()
    {
        Sync();
        _strips.ForEach(s => s.Render());
        if (_settings.Current.Taskbar.Enabled)
        {
            _watch.Start();
            _measure.Start();
            _others.Start();
        }
        else
        {
            _watch.Stop();
            _measure.Stop();
            _settle.Stop();
            _others.Stop();
        }
    }

    /// <summary>今あるタスクバーに合わせて表示を増減し、位置を調べ直す。</summary>
    private void Sync()
    {
        var config = _settings.Current.Taskbar;
        var taskbars = config.Enabled ? TaskbarProbe.FindTaskbars(config.AllMonitors) : new List<IntPtr>();
        foreach (var strip in _strips.Where(s => !taskbars.Contains(s.Taskbar)).ToList())
        {
            _strips.Remove(strip);
            strip.Close();
        }
        foreach (var taskbar in taskbars.Where(t => _strips.All(s => s.Taskbar != t)))
        {
            _strips.Add(new TaskbarStrip(taskbar, _settings, _actions));
            Log.Write("Taskbar", $"タスクバーに表示します({Win32.ClassName(taskbar)})");
        }
        _strips.ForEach(s => s.Measure());
    }

    /// <summary>読み取った値を表示し直す(配置はそのまま。幅が変われば置き直す)。</summary>
    public void ShowValues() => _strips.ForEach(s => s.ShowValues());

    /// <summary>タスクバーの明暗が変わったときなどに、作り直して置き直す。</summary>
    public void Rebuild() => _strips.ForEach(s => s.Render());

    public void Dispose()
    {
        _settings.Changed -= Apply;
        Win32.UnhookWinEvent(_hook);
        _watch.Stop();
        _measure.Stop();
        _settle.Stop();
        _others.Stop();
        _strips.ForEach(s => s.Close());
        _strips.Clear();
    }
}
