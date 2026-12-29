using ClaudeUsageMeter.Services;
using ClaudeUsageMeter.Taskbar;
using ClaudeUsageMeter.Views;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Windows.UI.ViewManagement;

namespace ClaudeUsageMeter;

/// <summary>
/// 通知領域に常駐し、タスクバーに Claude の使用量を重ねる。
/// 2つ目の起動(もう一度 exe を開いたときなど)は、動いているほうの設定画面を開く(<see cref="Program"/>)。
/// </summary>
public partial class App : Application
{
    /// <summary>2つ目の起動から送られる「設定画面を開いて」の知らせ。</summary>
    public const uint ShowSettingsMessage = 0x8000 + 0x51; // WM_APP + 0x51

    private readonly UISettings _uiSettings = new();
    private SettingsStore _settings = null!;
    private UsageReader _reader = null!;
    private MessageWindow? _messages;
    private TrayIcon? _tray;
    private ScreenState? _screen;
    private TaskbarHost? _taskbar;
    private SettingsWindow? _settingsWindow;
    private HelpWindow? _helpWindow;

    public App()
    {
        InitializeComponent();
        DispatcherShutdownMode = DispatcherShutdownMode.OnExplicitShutdown;
        UnhandledException += (_, e) =>
        {
            Log.Write("App", $"未処理の例外: {e.Exception}");
            e.Handled = true;
        };
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        var queue = DispatcherQueue.GetForCurrentThread();
        _settings = new SettingsStore();
        Startup.Refresh();
        _reader = new UsageReader(queue, _settings);

        _messages = new MessageWindow();
        _messages.Received += (msg, _, _) =>
        {
            if (msg == ShowSettingsMessage)
            {
                queue.TryEnqueue(ShowSettings);
            }
        };
        _tray = new TrayIcon(_messages, Path.Combine(AppContext.BaseDirectory, "Assets", "app.ico"), ShowSettings, TrayMenu);

        _screen = new ScreenState(_messages);
        _taskbar = new TaskbarHost(_settings, queue, _messages, _screen, new StripActions(_reader, Refresh, _reader.ShowLogin, OpenUsagePage, ShowSettings));
        _reader.Changed += () => _taskbar?.ShowValues();
        // タスクバーの明暗が変わったら、文字とバーの色を合わせ直す。
        _uiSettings.ColorValuesChanged += (_, _) => queue.TryEnqueue(() => _taskbar?.Rebuild());

        if (!_settings.Current.Welcomed)
        {
            _settings.Update(s => s.Welcomed = true);
            ShowSettings();
        }
        Refresh();
        Log.Write("App", $"起動しました({AppInfo.Version})");
    }

    private void Refresh() => _ = _reader.RefreshAsync();

    private static void OpenUsagePage()
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(UsageReader.UsagePageUrl) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Log.Write("App", $"使用量のページを開けません: {ex.Message}");
        }
    }

    private IReadOnlyList<TrayIcon.Item?> TrayMenu()
    {
        var taskbar = _settings.Current.Taskbar;
        return new List<TrayIcon.Item?>
        {
            new(Loc.T("今すぐ更新", "Refresh now"), Refresh),
            new(Loc.T("タスクバーに表示", "Show on the taskbar"), () => _settings.Update(_ => taskbar.Enabled = !taskbar.Enabled), taskbar.Enabled),
            null,
            new(Loc.T("Claude にログイン...", "Sign in to Claude..."), _reader.ShowLogin),
            new(Loc.T("設定...", "Settings..."), ShowSettings),
            new(Loc.T("ヘルプ", "Help"), ShowHelp),
            null,
            new(Loc.T("終了", "Exit"), Quit),
        };
    }

    private void ShowSettings()
    {
        if (_settingsWindow == null)
        {
            _settingsWindow = new SettingsWindow(_settings, _reader, Refresh, _reader.ShowLogin, OpenUsagePage, ShowHelp);
            _settingsWindow.Closed += (_, _) => _settingsWindow = null;
        }
        _settingsWindow.Activate();
        Win32.SetForegroundWindow(WinRT.Interop.WindowNative.GetWindowHandle(_settingsWindow));
    }

    private void ShowHelp()
    {
        if (_helpWindow == null)
        {
            _helpWindow = new HelpWindow();
            _helpWindow.Closed += (_, _) => _helpWindow = null;
        }
        _helpWindow.Activate();
    }

    private void Quit()
    {
        _settingsWindow?.Close();
        _helpWindow?.Close();
        _taskbar?.Dispose();
        _reader.Dispose();
        _tray?.Dispose();
        _screen?.Dispose();
        _messages?.Dispose();
        Exit();
    }
}
