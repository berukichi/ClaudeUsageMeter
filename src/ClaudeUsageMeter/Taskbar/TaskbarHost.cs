using ClaudeUsageMeter.Services;
using Microsoft.UI.Dispatching;

namespace ClaudeUsageMeter.Taskbar;

/// <summary>
/// タスクバーの表示の管理。対象のタスクバーごとに <see cref="TaskbarStrip"/> を1つ置き、位置と重なり順を保つ。
///
/// 標準のアイコンの並びは、アプリを開いたり閉じたりすると変わる。変わったことを直接知らせてもらう方法はないので、
/// アクティブなウインドウが変わったときと、数秒おきに位置を調べ直す。重なり順や全画面のアプリの確認は、
/// ウインドウの変化の知らせ(<see cref="WindowEvents"/>)を受けて行う。
/// </summary>
internal sealed class TaskbarHost : IDisposable
{
    private readonly SettingsStore _settings;
    private readonly StripActions _actions;
    private readonly List<TaskbarStrip> _strips = new();
    private readonly DispatcherQueueTimer _watch;
    private readonly DispatcherQueueTimer _soon;
    private readonly DispatcherQueueTimer _measure;
    private readonly DispatcherQueueTimer _settle;
    private readonly DispatcherQueueTimer _others;
    private readonly WindowEvents _events = new();
    private readonly MessageWindow _messages;
    private readonly ScreenState _screen;
    private readonly uint _taskbarCreated = Win32.RegisterWindowMessage("TaskbarCreated");
    private int _settleCount;

    public TaskbarHost(SettingsStore settings, DispatcherQueue queue, MessageWindow messages, ScreenState screen, StripActions actions)
    {
        _settings = settings;
        _messages = messages;
        _screen = screen;
        _actions = actions;

        // 重なり順・全画面のアプリ・自動的に隠れるタスクバーの確認。ふだんは変化の知らせ(WindowEvents)で確かめ、
        // これは知らせが届かなかったときの備え。
        _watch = queue.CreateTimer();
        _watch.Interval = TimeSpan.FromSeconds(2);
        _watch.Tick += (_, _) => UpdateVisibility();

        // 知らせは続けて何度も届くので、少し待って1回にまとめる。
        _soon = queue.CreateTimer();
        _soon.Interval = TimeSpan.FromMilliseconds(50);
        _soon.IsRepeating = false;
        _soon.Tick += (_, _) => UpdateVisibility();

        // 位置の調べ直し。タスクバーの増減(モニターの抜き差しなど)もここで見つける。
        _measure = queue.CreateTimer();
        _measure.Interval = TimeSpan.FromSeconds(5);
        _measure.Tick += (_, _) => Sync();

        // QuickSlot・TrayAudioMixer・Kotoha の表示が出た・消えた・動いたら、すぐに並び直す(5 秒待たない)。
        _others = queue.CreateTimer();
        _others.Interval = TimeSpan.FromSeconds(1);
        _others.Tick += (_, _) => _strips.ForEach(s => s.CheckOthers());

        // アクティブなウインドウが変わったあとなど、ボタンの増減やアニメーションが落ち着くまで何度か調べる。
        _settle = queue.CreateTimer();
        _settle.Interval = TimeSpan.FromMilliseconds(250);
        _settle.Tick += (_, _) =>
        {
            Sync();
            if (--_settleCount <= 0)
            {
                _settle.Stop();
            }
        };

        _events.ForegroundChanged += () =>
        {
            if (Running)
            {
                UpdateVisibility();
                Settle(3);
            }
        };
        _events.Moved += () =>
        {
            if (Running && !_soon.IsRunning)
            {
                _soon.Start();
            }
        };
        _messages.Received += OnMessage;
        _screen.Changed += OnScreenChanged;
        _settings.Changed += Apply;
        Apply();
    }

    /// <summary>見張る必要があるか。画面が消えている間やロック中は、誰も見ていないので休む。</summary>
    private bool Running => _settings.Current.Taskbar.Enabled && _screen.Visible;

    private void UpdateVisibility() => _strips.ForEach(s => s.UpdateVisibility());

    /// <summary>しばらくの間、短い間隔で調べ直す。</summary>
    private void Settle(int count)
    {
        _settleCount = Math.Max(_settleCount, count);
        _settle.Start();
    }

    private void OnMessage(uint msg, IntPtr wParam, IntPtr lParam)
    {
        // エクスプローラーが再起動した。ボタンやほかのモニターのタスクバーは遅れてできるので、5 秒ほど続けて調べる。
        if (msg == _taskbarCreated && Running)
        {
            Log.Write("Taskbar", "タスクバーが作り直されました");
            Sync();
            Settle(20);
        }
    }

    private void OnScreenChanged()
    {
        if (!Running)
        {
            StopTimers(); // 休むときに調べ直しを始めない
            return;
        }
        Apply();
        Settle(3); // 戻った直後は、モニターやタスクバーの位置が変わることがある
    }

    private void Apply()
    {
        Sync();
        _strips.ForEach(s => s.Render());
        if (Running)
        {
            _watch.Start();
            _measure.Start();
            _others.Start();
        }
        else
        {
            StopTimers();
        }
    }

    private void StopTimers()
    {
        _watch.Stop();
        _soon.Stop();
        _measure.Stop();
        _settle.Stop();
        _settleCount = 0;
        _others.Stop();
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
        _events.Follow(taskbars);
        _strips.ForEach(s => s.Measure());
    }

    /// <summary>読み取った値を表示し直す(配置はそのまま。幅が変われば置き直す)。</summary>
    public void ShowValues() => _strips.ForEach(s => s.ShowValues());

    /// <summary>タスクバーの明暗が変わったときなどに、作り直して置き直す。</summary>
    public void Rebuild() => _strips.ForEach(s => s.Render());

    public void Dispose()
    {
        _settings.Changed -= Apply;
        _screen.Changed -= OnScreenChanged;
        _messages.Received -= OnMessage;
        _events.Dispose();
        StopTimers();
        _strips.ForEach(s => s.Close());
        _strips.Clear();
    }
}
