using ClaudeUsageMeter.Core;
using ClaudeUsageMeter.Services;
using Microsoft.UI.Text;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;
using Windows.Graphics;
using Windows.UI;

namespace ClaudeUsageMeter.Taskbar;

/// <summary>タスクバーの表示から呼ぶ処理。</summary>
internal sealed record StripActions(UsageReader Reader, Action Refresh, Action Login, Action OpenPage, Action OpenSettings);

/// <summary>
/// 1つのタスクバーに重ねる、使用量の表示。Kotoha の TaskbarStrip と同じ方法で重ねる(枠のない透明なウインドウを、
/// タスクバーの空いているところにぴったり重ねる。タスクバーの子ウインドウにはしない)。
///
/// 設定で選んだ項目を「見出し・数値・細いバー」で横に並べる。ホバーで、すべての項目とリセットまでの時間を出す。
/// クリックで読み直し、右クリックでメニュー。空きが足りないとき、タスクバーが縦置きのときは、アイコンだけにする。
/// </summary>
internal sealed partial class TaskbarStrip : Window
{
    private const double CompactLength = 44; // 標準のアプリのボタンと同じ幅(DIP)
    private const double Gap = 6;
    private const double StripPadding = 2;
    private const double ItemSpacing = 12;
    private const double CellPadding = 8;
    private const double BarHeight = 2;

    private readonly SettingsStore _settings;
    private readonly StripActions _actions;
    private readonly Grid _root = new() { Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent) };
    private readonly IntPtr _hwnd;
    private readonly List<ItemView> _views = new();
    private Border? _cell;
    private Border? _compact;
    private MenuFlyout? _openMenu;
    private Palette _palette = Palette.Dark;

    private TaskbarSnapshot? _snapshot;
    private bool _measuring;
    private bool _measureAgain;
    private bool _shown;
    private string _contentSignature = "";
    private string _placeSignature = "";
    private string _othersKey = "";
    private RectInt32 _rect;

    public IntPtr Taskbar { get; }

    public TaskbarStrip(IntPtr taskbar, SettingsStore settings, StripActions actions)
    {
        Taskbar = taskbar;
        _settings = settings;
        _actions = actions;
        Title = AppInfo.Name;
        Content = _root;
        SystemBackdrop = new WinUIEx.TransparentTintBackdrop();

        _hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
        var presenter = OverlappedPresenter.Create();
        presenter.SetBorderAndTitleBar(false, false);
        presenter.IsResizable = presenter.IsMaximizable = presenter.IsMinimizable = false;
        presenter.IsAlwaysOnTop = true;
        AppWindow.SetPresenter(presenter);
        AppWindow.IsShownInSwitchers = false;
        Win32.RemoveFrame(_hwnd, roundCorners: false);
        Win32.AddExStyle(_hwnd, Win32.WS_EX_NOACTIVATE | Win32.WS_EX_TOOLWINDOW);
        TaskbarProbe.Mark(_hwnd, settings.Current.Taskbar.Side);

        Activated += (_, e) =>
        {
            if (e.WindowActivationState == WindowActivationState.Deactivated)
            {
                _openMenu?.Hide();
            }
        };
    }

    // ===== 位置(Kotoha と同じ) =====

    /// <summary>標準のアイコンの位置を調べ直して、必要なら置き直す。続けて呼ばれたら1回にまとめる。</summary>
    public async void Measure()
    {
        if (_measuring)
        {
            _measureAgain = true;
            return;
        }
        _measuring = true;
        do
        {
            _measureAgain = false;
            var snapshot = await Task.Run(() => TaskbarProbe.Measure(Taskbar));
            if (snapshot != null)
            {
                _snapshot = snapshot;
                Render();
            }
        }
        while (_measureAgain);
        _measuring = false;
    }

    /// <summary>ほかのアプリの表示が出た・消えた・動いた・位置の設定を変えたなら、調べ直して並び直す(軽い)。</summary>
    public void CheckOthers()
    {
        string key = TaskbarProbe.OtherStripsKey(Taskbar);
        if (key != _othersKey)
        {
            _othersKey = key;
            Measure();
        }
    }

    /// <summary>今わかっている位置と設定で表示を作る。前回と同じなら作り直さない。</summary>
    public void Render()
    {
        if (_snapshot is not { } bar)
        {
            return;
        }
        var current = _settings.Current;
        TaskbarProbe.Mark(_hwnd, current.Taskbar.Side);
        bar = bar with { Line = bar.Line with { Others = TaskbarProbe.Avoided(bar.Strips, current.Taskbar.Side) } };
        bool light = Theme.IsTaskbarLight();
        double thickness = (bar.Vertical ? bar.Bounds.Width : bar.Bounds.Height) / bar.Scale;

        string content = string.Join('|', bar.Vertical, thickness, light, string.Join(',', current.Items));
        if (content != _contentSignature)
        {
            _contentSignature = content;
            _placeSignature = "";
            _palette = light ? Palette.Light : Palette.Dark;
            Build(bar, thickness, current.Items);
        }
        ShowValues();
        Place(bar, thickness);
        UpdateVisibility();
    }

    private void Build(TaskbarSnapshot bar, double thickness, IReadOnlyList<UsageItem> items)
    {
        _root.Children.Clear();
        _views.Clear();
        _cell = null;
        _compact = null;
        if (!bar.Vertical && items.Count > 0)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = ItemSpacing, VerticalAlignment = VerticalAlignment.Center };
            foreach (var item in items)
            {
                var view = new ItemView(item, _palette);
                _views.Add(view);
                row.Children.Add(view.Root);
            }
            _cell = Cell(row, thickness);
            _cell.Padding = new Thickness(CellPadding, 0, CellPadding, 0);
            _root.Children.Add(_cell);
        }
        _root.Padding = bar.Vertical ? new Thickness(0, StripPadding, 0, StripPadding) : new Thickness(StripPadding, 0, StripPadding, 0);
    }

    /// <summary>読み取った値を表示へ入れる。</summary>
    public void ShowValues()
    {
        var reader = _actions.Reader;
        var snapshot = reader.Latest;
        foreach (var view in _views)
        {
            view.Show(snapshot, _palette);
        }
        // 読めなかった・ログインが必要なときは、値を薄くする(最後に読めた値は残す)。
        double opacity = reader.State is ReadState.NeedsLogin or ReadState.Failed ? 0.45 : 1;
        if (_cell != null)
        {
            _cell.Opacity = opacity;
        }
    }

    /// <summary>入るなら項目を並べ、入らなければアイコンだけにして、ウインドウを置く。</summary>
    private void Place(TaskbarSnapshot bar, double thickness)
    {
        var config = _settings.Current.Taskbar;
        int Px(double dip) => (int)Math.Round(dip * bar.Scale);

        Placement? placement = null;
        double width = 0;
        if (_cell != null)
        {
            _cell.Visibility = Visibility.Visible;
            _cell.Measure(new Size(double.PositiveInfinity, thickness));
            width = Math.Ceiling(_cell.DesiredSize.Width);
            placement = TaskbarPlacement.Compute(bar.Line, config.Side, 1, Px(width), Px(Gap), Px(StripPadding));
        }
        bool compact = placement == null;
        if (_cell != null)
        {
            _cell.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
        }
        if (compact)
        {
            placement = TaskbarPlacement.Compute(bar.Line, config.Side, 1, Px(CompactLength), Px(Gap), Px(StripPadding));
        }
        ShowCompact(compact && placement != null, bar, thickness);

        string signature = $"{bar.Bounds}|{bar.Scale}|{placement}|{compact}";
        if (signature == _placeSignature)
        {
            return;
        }
        _placeSignature = signature;
        if (placement is not { } p)
        {
            _rect = default;
            return;
        }
        _rect = bar.Vertical
            ? new RectInt32(bar.Bounds.Left, p.Span.Start, bar.Bounds.Width, p.Span.Length)
            : new RectInt32(p.Span.Start, bar.Bounds.Top, p.Span.Length, bar.Bounds.Height);
        AppWindow.MoveAndResize(_rect);
        if (AppWindow.Size.Width != _rect.Width || AppWindow.Size.Height != _rect.Height)
        {
            AppWindow.MoveAndResize(_rect); // 表示倍率の違うモニターへ移ると大きさが変えられるため、もう一度指定する
        }
    }

    /// <summary>項目を並べられないときの、アイコンだけのボタン。</summary>
    private void ShowCompact(bool show, TaskbarSnapshot bar, double thickness)
    {
        if (!show)
        {
            if (_compact != null)
            {
                _compact.Visibility = Visibility.Collapsed;
            }
            return;
        }
        if (_compact == null)
        {
            var icon = new FontIcon
            {
                Glyph = "\uEC4A", // Speed High(メーターの形)
                FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
                FontSize = 16,
                Foreground = new SolidColorBrush(_palette.Text),
            };
            _compact = Cell(icon, thickness);
            _root.Children.Add(_compact);
        }
        var (w, h) = bar.Vertical ? (thickness, CompactLength) : (CompactLength, thickness);
        _compact.Width = w;
        _compact.Height = h;
        _compact.Visibility = Visibility.Visible;
    }

    /// <summary>クリックで読み直し、右クリックでメニュー、ホバーで全項目を出す枠。</summary>
    private Border Cell(UIElement child, double thickness)
    {
        var cell = new Border
        {
            Child = child,
            Height = thickness - 8,
            Margin = new Thickness(0, 4, 0, 4),
            CornerRadius = new CornerRadius(4),
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
            VerticalAlignment = VerticalAlignment.Center,
        };
        cell.PointerEntered += (_, _) => cell.Background = new SolidColorBrush(_palette.Hover);
        cell.PointerExited += (_, _) => cell.Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
        cell.Tapped += (_, e) =>
        {
            e.Handled = true;
            _actions.Refresh();
        };
        cell.RightTapped += (_, e) =>
        {
            e.Handled = true;
            ShowMenu(cell, Menu());
        };
        // ホバーの中身は開くたびに作る(リセットまでの時間を、その時点の値にするため)。
        var tip = new ToolTip();
        tip.Opened += (_, _) => tip.Content = UsageTip.Build(_actions.Reader);
        ToolTipService.SetToolTip(cell, tip);
        return cell;
    }

    // ===== メニュー =====

    private MenuFlyout Menu()
    {
        var menu = new MenuFlyout();
        void Add(string text, Action action)
        {
            var item = new MenuFlyoutItem { Text = text };
            item.Click += (_, _) => action();
            menu.Items.Add(item);
        }
        Add(Loc.T("今すぐ更新", "Refresh now"), _actions.Refresh);
        Add(Loc.T("使用量のページを開く", "Open the usage page"), _actions.OpenPage);
        Add(Loc.T("Claude にログイン...", "Sign in to Claude..."), _actions.Login);
        menu.Items.Add(new MenuFlyoutSeparator());
        Add(Loc.T("設定...", "Settings..."), _actions.OpenSettings);
        return menu;
    }

    private async void ShowMenu(FrameworkElement target, MenuFlyout menu)
    {
        // ふだんはクリックしてもアクティブにならないウインドウなので、メニューの外を押したときに閉じられるよう、
        // メニューを開く間だけアクティブにする(Kotoha と同じ)。
        Win32.SetForegroundWindow(_hwnd);
        await Task.Delay(50);
        _openMenu = menu;
        menu.Closed += (_, _) => _openMenu = _openMenu == menu ? null : _openMenu;
        menu.ShowAt(target);
    }

    // ===== 表示/非表示と重なり順(Kotoha と同じ) =====

    /// <summary>重なり順などを確かめる。軽いので頻繁に呼んでよい。</summary>
    public void UpdateVisibility()
    {
        bool show = _rect.Width > 0 && _snapshot is { } bar && IsTaskbarOnScreen(bar) && !Win32.IsCoveredByFullScreen(Taskbar);
        if (show != _shown)
        {
            _shown = show;
            if (show)
            {
                AppWindow.Show(activateWindow: false);
            }
            else
            {
                AppWindow.Hide();
            }
        }
        if (show)
        {
            Win32.KeepInPlace(_hwnd, new Win32.RECT(_rect.X, _rect.Y, _rect.X + _rect.Width, _rect.Y + _rect.Height));
        }
        if (show && !Win32.IsAbove(_hwnd, Taskbar))
        {
            Win32.SetWindowPos(_hwnd, Win32.HWND_TOPMOST, 0, 0, 0, 0, Win32.SWP_NOMOVE | Win32.SWP_NOSIZE | Win32.SWP_NOACTIVATE);
        }
    }

    /// <summary>自動的に隠れる設定で、タスクバーが画面の外へ引っ込んでいないか。</summary>
    private bool IsTaskbarOnScreen(TaskbarSnapshot bar)
    {
        if (!Win32.GetWindowRect(Taskbar, out var now))
        {
            return false;
        }
        var monitor = Win32.MonitorBounds(Taskbar);
        int visible = bar.Vertical
            ? Math.Min(now.Right, monitor.Right) - Math.Max(now.Left, monitor.Left)
            : Math.Min(now.Bottom, monitor.Bottom) - Math.Max(now.Top, monitor.Top);
        return visible * 2 > (bar.Vertical ? now.Width : now.Height);
    }

    // ===== 1項目の表示 =====

    /// <summary>見出し(小さく)・数値・細いバー。数値の幅は一番長くなる値に合わせて固定する(値が変わってもずれないように)。</summary>
    private sealed class ItemView
    {
        private readonly UsageItem _item;
        private readonly TextBlock _value;
        private readonly Border _fill;
        private readonly Border _track;
        private readonly double _width;

        public StackPanel Root { get; }

        public ItemView(UsageItem item, Palette palette)
        {
            _item = item;
            var label = new TextBlock
            {
                Text = UsageFormat.Label(item),
                FontSize = 9,
                CharacterSpacing = 60,
                Foreground = new SolidColorBrush(palette.SubText),
            };
            _value = new TextBlock
            {
                Text = "--",
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(palette.Text),
                TextAlignment = TextAlignment.Right,
                HorizontalAlignment = HorizontalAlignment.Right,
            };
            var sample = new TextBlock { Text = UsageFormat.WidestValue(item), FontSize = 13, FontWeight = FontWeights.SemiBold };
            sample.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            label.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            _width = Math.Ceiling(Math.Max(sample.DesiredSize.Width, label.DesiredSize.Width));
            _value.Width = _width;
            _fill = new Border { Height = BarHeight, Width = 0, HorizontalAlignment = HorizontalAlignment.Left, CornerRadius = new CornerRadius(1) };
            _track = new Border
            {
                Height = BarHeight,
                Width = _width,
                CornerRadius = new CornerRadius(1),
                Background = new SolidColorBrush(palette.Track),
                Child = _fill,
                Margin = new Thickness(0, 2, 0, 0),
            };
            Root = new StackPanel { Spacing = 0, VerticalAlignment = VerticalAlignment.Center, Children = { label, _value, _track } };
        }

        public void Show(UsageSnapshot snapshot, Palette palette)
        {
            _value.Text = UsageFormat.Value(_item, snapshot);
            var fraction = UsageFormat.Fraction(_item, snapshot);
            // バーのない項目(CREDIT など)も同じ高さにして、見出しと数値の位置をほかの項目とそろえる。
            _track.Opacity = fraction == null ? 0 : 1;
            _fill.Width = Math.Round((fraction ?? 0) * _width);
            _fill.Background = new SolidColorBrush(palette.Level(UsageFormat.Level(_item, snapshot)));
        }
    }
}

/// <summary>タスクバーの明暗ごとの色。バーの色は Leaves と同じ考え方(ふつう=青、75% 超=オレンジ、90% 超=赤)。</summary>
internal sealed record Palette(Color Text, Color SubText, Color Track, Color Hover, Color Normal, Color Warm, Color Hot)
{
    public static readonly Palette Dark = new(
        Color.FromArgb(255, 0xF5, 0xF5, 0xF5), Color.FromArgb(255, 0xB0, 0xB0, 0xB4), Color.FromArgb(0x38, 0xFF, 0xFF, 0xFF),
        Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF), Color.FromArgb(255, 0x2F, 0x8C, 0xFF), Color.FromArgb(255, 0xF7, 0xA2, 0x3B), Color.FromArgb(255, 0xFF, 0x5A, 0x5A));

    public static readonly Palette Light = new(
        Color.FromArgb(255, 0x1A, 0x1A, 0x1A), Color.FromArgb(255, 0x5F, 0x5F, 0x63), Color.FromArgb(0x30, 0x00, 0x00, 0x00),
        Color.FromArgb(0x10, 0x00, 0x00, 0x00), Color.FromArgb(255, 0x00, 0x67, 0xC0), Color.FromArgb(255, 0xC2, 0x6A, 0x00), Color.FromArgb(255, 0xC4, 0x2B, 0x1C));

    public Color Level(int level) => level switch
    {
        2 => Hot,
        1 => Warm,
        _ => Normal,
    };
}
