using ClaudeUsageMeter.Core;
using ClaudeUsageMeter.Services;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.Graphics;
using Windows.System;

namespace ClaudeUsageMeter.Views;

/// <summary>
/// 設定画面。変更はその場で保存・反映する(Kotoha の設定画面と同じ作り)。
/// 画面にはラベルと値だけを出し、説明はヘルプ(F1)にまとめる。
/// </summary>
internal sealed partial class SettingsWindow : Window
{
    private readonly SettingsStore _settings;
    private readonly UsageReader _reader;
    private readonly Action _showHelp;
    private readonly TextBlock _status = new() { FontSize = 12, Opacity = 0.75, VerticalAlignment = VerticalAlignment.Center };

    /// <summary>「表示する場所」の選択肢の並び(QuickSlot・TrayAudioMixer・Kotoha と同じ)。</summary>
    private static readonly TaskbarSide[] PositionOrder = { TaskbarSide.FarLeft, TaskbarSide.Left, TaskbarSide.Right, TaskbarSide.FarRight, TaskbarSide.Center };

    public SettingsWindow(SettingsStore settings, UsageReader reader, Action refresh, Action login, Action openPage, Action showHelp)
    {
        _settings = settings;
        _reader = reader;
        _showHelp = showHelp;
        Title = Loc.T($"{AppInfo.Name} の設定", $"{AppInfo.Name} settings");
        SystemBackdrop = new MicaBackdrop();
        var current = settings.Current;

        var root = new StackPanel
        {
            Spacing = 14,
            Padding = new Thickness(24, 20, 24, 24),
            Children =
            {
                Header(Loc.T("タスクバー", "Taskbar")),
                Toggle(Loc.T("タスクバーに表示する", "Show on the taskbar"), current.Taskbar.Enabled, (s, on) => s.Taskbar.Enabled = on),
                Choice(Loc.T("表示する場所", "Position"), Array.IndexOf(PositionOrder, current.Taskbar.Side) is int pi and >= 0 ? pi : 2,
                    (s, i) => s.Taskbar.Side = PositionOrder[i],
                    Loc.T("左端", "Far left"),
                    Loc.T("標準のアイコンの左隣", "Left of the icons"),
                    Loc.T("標準のアイコンの右隣", "Right of the icons"),
                    Loc.T("右端(通知領域の隣)", "Far right (next to the notification area)"),
                    Loc.T("タスクバーの真ん中", "Center of the taskbar")),
                Toggle(Loc.T("ほかのモニターのタスクバーにも表示する", "Also show on the taskbars of other monitors"), current.Taskbar.AllMonitors, (s, on) => s.Taskbar.AllMonitors = on),

                Header(Loc.T("タスクバーに出す項目", "Items on the taskbar")),
                ItemBox(UsageItem.Session, Loc.T("現在のセッション", "Current session")),
                ItemBox(UsageItem.Weekly, Loc.T("週の使用量", "Weekly usage")),
                ItemBox(UsageItem.Duet, Loc.T("Claude Duet のクレジットの残り", "Claude Duet credit left")),
                ItemBox(UsageItem.Credit, Loc.T("使用量クレジットの残り", "Usage credit balance")),
                ItemBox(UsageItem.Extra, Loc.T("追加の使用量の残り(今月)", "Extra usage left this month")),

                Header(Loc.T("更新", "Refresh")),
                Choice(Loc.T("更新の間隔", "Refresh interval"), Array.IndexOf(AppSettings.RefreshChoices, current.RefreshMinutes),
                    (s, i) => s.RefreshMinutes = AppSettings.RefreshChoices[i],
                    AppSettings.RefreshChoices.Select(m => Loc.T($"{m} 分", $"{m} min")).ToArray()),

                Header("Claude"),
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 8,
                    Children =
                    {
                        Button(Loc.T("ログイン...", "Sign in..."), login),
                        Button(Loc.T("今すぐ更新", "Refresh now"), refresh),
                        Button(Loc.T("使用量のページを開く", "Open the usage page"), openPage),
                        _status,
                    },
                },

                Header(Loc.T("起動", "Startup")),
                StartupToggle(),

                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 12,
                    Margin = new Thickness(0, 8, 0, 0),
                    Children =
                    {
                        Button(Loc.T("ヘルプ (F1)", "Help (F1)"), showHelp),
                        new TextBlock { Text = $"{AppInfo.Name} {AppInfo.Version}", FontSize = 12, Opacity = 0.6, VerticalAlignment = VerticalAlignment.Center },
                    },
                },
            },
        };

        var scroll = new ScrollViewer { Content = root };
        // F1 でヘルプ。
        var f1 = new KeyboardAccelerator { Key = VirtualKey.F1 };
        f1.Invoked += (_, e) =>
        {
            e.Handled = true;
            _showHelp();
        };
        scroll.KeyboardAccelerators.Add(f1);
        Content = scroll;

        AppWindow.Resize(new SizeInt32(560, 760));
        reader.Changed += ShowStatus;
        Closed += (_, _) => reader.Changed -= ShowStatus;
        ShowStatus();
    }

    /// <summary>最後に読めた時刻と、読めていない理由(短いラベルだけ)。</summary>
    private void ShowStatus()
    {
        string time = _reader.UpdatedAt is { } at ? at.ToLocalTime().ToString("HH:mm") : "--:--";
        _status.Text = _reader.State switch
        {
            ReadState.NeedsLogin => Loc.T("要ログイン", "Sign-in needed"),
            ReadState.Failed => $"{time}  {Loc.T("読み取り失敗", "Read failed")}",
            ReadState.Reading => Loc.T("更新中", "Updating"),
            _ => time,
        };
    }

    private CheckBox ItemBox(UsageItem item, string text)
    {
        var box = new CheckBox { Content = text, IsChecked = _settings.Current.Items.Contains(item) };
        box.Click += (_, _) => _settings.Update(s =>
        {
            s.Items.Remove(item);
            if (box.IsChecked == true)
            {
                // 並びは項目の決まった順(セッション → 週 → Duet → クレジット → 追加)。
                s.Items.Add(item);
                s.Items.Sort();
            }
        });
        return box;
    }

    private static TextBlock Header(string text) => new()
    {
        Text = text,
        FontSize = 16,
        FontWeight = FontWeights.SemiBold,
        Margin = new Thickness(0, 10, 0, 0),
    };

    private ToggleSwitch Toggle(string header, bool value, Action<AppSettings, bool> set)
    {
        var toggle = new ToggleSwitch { Header = header, IsOn = value, OnContent = Loc.T("オン", "On"), OffContent = Loc.T("オフ", "Off") };
        toggle.Toggled += (_, _) => _settings.Update(s => set(s, toggle.IsOn));
        return toggle;
    }

    private ComboBox Choice(string header, int value, Action<AppSettings, int> set, params string[] options)
    {
        var box = new ComboBox { Header = header, MinWidth = 320, ItemsSource = options, SelectedIndex = Math.Clamp(value, 0, options.Length - 1) };
        box.SelectionChanged += (_, _) => _settings.Update(s => set(s, box.SelectedIndex));
        return box;
    }

    private static Button Button(string text, Action action)
    {
        var button = new Button { Content = text };
        button.Click += (_, _) => action();
        return button;
    }

    private static ToggleSwitch StartupToggle()
    {
        var toggle = new ToggleSwitch
        {
            Header = Loc.T("Windows の起動時に自動で起動する", "Start with Windows"),
            IsOn = Startup.IsEnabled,
            OnContent = Loc.T("オン", "On"),
            OffContent = Loc.T("オフ", "Off"),
        };
        toggle.Toggled += (_, _) => Startup.Set(toggle.IsOn);
        return toggle;
    }
}
