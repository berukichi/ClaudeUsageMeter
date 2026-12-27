using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;
using ClaudeUsageMeter.Core;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Web.WebView2.Core;
using Windows.Graphics;

namespace ClaudeUsageMeter.Services;

/// <summary>読み取りの状態。</summary>
public enum ReadState { Waiting, Reading, Ok, NeedsLogin, Failed }

/// <summary>
/// claude.ai の使用量ページ(/settings/usage)を、見えないところに置いた WebView2 で開いて読む(Leaves の ClaudeUsagePanel と同じ方法)。
///
/// - ページが自分で読み込むデータ(JSON)の応答を横で見るだけで、このアプリから claude.ai へ追加の問い合わせはしない。
/// - ログインは、ふつうに見えるログイン用のウインドウで本人がする。WebView2 は同じプロセスの中でクッキーを共有するので、
///   そこでログインすれば読み取り用の WebView2 もログインした状態になる。
/// - 読み終わったらページを空にする。開いたままだと、次の読み取りまでの間もページが動き続けて CPU を使うため。
/// - ページを開くときに CPU の使用率が跳ね上がらないよう、使う論理プロセッサを絞る(<see cref="CpuLimit"/>)。
/// - ログイン情報は %LocalAppData%\ClaudeUsageMeter\webview2 の WebView2 のプロファイルにだけ残る(このアプリは読まない)。
/// claude.ai の非公開のページとデータを読んでいるので、claude.ai 側の変更で読めなくなることがある。
/// </summary>
internal sealed class UsageReader : IDisposable
{
    public const string UsagePageUrl = "https://claude.ai/settings/usage";
    private const string BlankPageUrl = "about:blank";
    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(250);

    /// <summary>前の回の項目がそろったあと、続けて届くデータを待つ時間。</summary>
    private static readonly TimeSpan QuietTime = TimeSpan.FromMilliseconds(500);

    /// <summary>早く終えずに最後まで待つ間隔。前の回になかった項目(買ったばかりのクレジットなど)を見つけるため。</summary>
    private static readonly TimeSpan FullReadInterval = TimeSpan.FromHours(1);

    /// <summary>応答を控えておくデータのパス(使用量・クレジット・請求に関係しそうなもの)。</summary>
    private static readonly Regex InterestingPath = new(@"usage|credit|prepaid|billing|duet|overage|spend|promo|grant", RegexOptions.IgnoreCase);

    private readonly DispatcherQueue _queue;
    private readonly SettingsStore _settings;
    private readonly DispatcherQueueTimer _poll;
    private readonly List<(string Path, string Json)> _responses = new();
    private readonly HashSet<string> _loggedShapes = new();
    private Window? _host;
    private WebView2? _web;
    private Window? _login;
    private bool _reading;
    private long _lastResponse;
    private long? _lastFullRead;

    public UsageSnapshot Latest { get; private set; } = UsageSnapshot.Empty;
    public ReadState State { get; private set; } = ReadState.Waiting;
    public DateTimeOffset? UpdatedAt { get; private set; }

    /// <summary>読み取りが終わった・状態が変わった(UI スレッドで呼ばれる)。</summary>
    public event Action? Changed;

    static UsageReader()
    {
        // WebView2 のプロファイル(クッキーなど)を、書き込める決まった場所に置く。プロセスで最初の WebView2 を作る前に設定する
        // (Leaves で、Program Files に置いたときに WebView2 が起動できなかった問題への対応と同じ)。
        try
        {
            Environment.SetEnvironmentVariable("WEBVIEW2_USER_DATA_FOLDER", Path.Combine(AppInfo.DataDirectory, "webview2"));
        }
        catch (Exception ex)
        {
            Log.Write("Reader", $"WebView2 の保存先を決められません: {ex.Message}");
        }
    }

    public UsageReader(DispatcherQueue queue, SettingsStore settings)
    {
        _queue = queue;
        _settings = settings;
        _poll = queue.CreateTimer();
        _poll.Tick += (_, _) => _ = RefreshAsync();
        settings.Changed += ApplyInterval;
        ApplyInterval();
    }

    private void ApplyInterval()
    {
        var interval = TimeSpan.FromMinutes(_settings.Current.RefreshMinutes);
        if (_poll.Interval != interval || !_poll.IsRunning)
        {
            _poll.Interval = interval;
            _poll.Start();
        }
    }

    // ===== 読み取り用の WebView2 =====

    /// <summary>
    /// 読み取り用の WebView2 を置くウインドウ。画面の外に置き、タスクの切り替えにも出さない。
    /// WebView2 は表示されている(最小化されていない)ウインドウの中でないと描画を止めるので、隠すのではなく画面の外へ動かす。
    /// </summary>
    private async Task<CoreWebView2?> EnsureWebViewAsync()
    {
        if (_web?.CoreWebView2 is { } ready)
        {
            return ready;
        }
        if (_host == null)
        {
            _web = new WebView2();
            _host = new Window { Title = AppInfo.Name + " (reader)", Content = _web };
            var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(_host);
            var presenter = OverlappedPresenter.Create();
            presenter.SetBorderAndTitleBar(false, false);
            presenter.IsResizable = presenter.IsMaximizable = presenter.IsMinimizable = false;
            _host.AppWindow.SetPresenter(presenter);
            _host.AppWindow.IsShownInSwitchers = false;
            Win32.AddExStyle(hwnd, Win32.WS_EX_NOACTIVATE | Win32.WS_EX_TOOLWINDOW);
            var (left, top) = (Win32.GetSystemMetrics(76 /* SM_XVIRTUALSCREEN */), Win32.GetSystemMetrics(77 /* SM_YVIRTUALSCREEN */));
            _host.AppWindow.MoveAndResize(new RectInt32(left - 2000, top - 2000, 640, 480));
            _host.AppWindow.Show(activateWindow: false);
        }
        Log.Write("Reader", "WebView2 を起動します");
        await _web!.EnsureCoreWebView2Async();
        var core = _web.CoreWebView2;
        core.WebResourceResponseReceived += OnResponse;
        try
        {
            // ページが狭い画面・見えていない画面として扱って使用量の欄を描かないことがあるので、ふつうの大きさの、
            // フォーカスのある画面として振る舞わせる(Leaves と同じ)。
            await core.CallDevToolsProtocolMethodAsync("Emulation.setDeviceMetricsOverride",
                """{"width":1280,"height":900,"deviceScaleFactor":1,"mobile":false}""");
            await core.CallDevToolsProtocolMethodAsync("Emulation.setFocusEmulationEnabled", """{"enabled":true}""");
        }
        catch (Exception ex)
        {
            Log.Write("Reader", $"画面の大きさの指定に失敗(続行): {ex.Message}");
        }
        CpuLimit.Apply(core, limited: _login == null);
        return core;
    }

    /// <summary>ページが受け取ったデータのうち、使用量やクレジットに関係しそうなものを控える。</summary>
    private async void OnResponse(CoreWebView2 sender, CoreWebView2WebResourceResponseReceivedEventArgs args)
    {
        try
        {
            if (!Uri.TryCreate(args.Request.Uri, UriKind.Absolute, out var uri) || uri.Host != "claude.ai" ||
                !uri.AbsolutePath.StartsWith("/api/", StringComparison.Ordinal) || !InterestingPath.IsMatch(uri.AbsolutePath) ||
                args.Response.StatusCode != 200)
            {
                return;
            }
            using var content = await args.Response.GetContentAsync();
            if (content == null)
            {
                return;
            }
            using var reader = new StreamReader(content.AsStreamForRead());
            string body = await reader.ReadToEndAsync();
            if (body.Length > 512 * 1024 || !body.TrimStart().StartsWith('{'))
            {
                return;
            }
            string path = Regex.Replace(uri.AbsolutePath, @"[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}", "{id}");
            _responses.Add((path, body));
            _lastResponse = Stopwatch.GetTimestamp();
            // 形(パスと項目名。値は含めない)が初めてのものだけ記録する。Duet のクレジットがどこにあるかを確かめる手がかり。
            string shape = $"{path} {UsageParser.DescribeKeys(body)}";
            if (_loggedShapes.Add(shape))
            {
                Log.Write("Reader", $"データ: {shape}");
            }
        }
        catch (Exception ex)
        {
            Log.Write("Reader", $"データの受け取りに失敗: {ex.GetType().Name}: {ex.Message}");
        }
    }

    // ===== 読み取り =====

    private const string PageScript = """
        (() => ({ path: location.pathname, text: document.body ? document.body.innerText : '' }))()
        """;

    /// <summary>使用量のページを開き直して読む。読み取り中なら何もしない。</summary>
    public async Task RefreshAsync()
    {
        if (_reading)
        {
            return;
        }
        _reading = true;
        SetState(ReadState.Reading);
        try
        {
            var core = await EnsureWebViewAsync();
            if (core == null)
            {
                SetState(ReadState.Failed);
                return;
            }
            _responses.Clear();
            // 読み終わってすぐにまた読むと、前の回でページを空にした分の完了があとから届くことがあるので、番号で見分ける。
            var done = new TaskCompletionSource<bool>();
            ulong? navigation = null;
            void OnStarting(CoreWebView2 s, CoreWebView2NavigationStartingEventArgs e)
            {
                if (navigation == null && e.Uri == UsagePageUrl)
                {
                    navigation = e.NavigationId;
                }
            }
            void OnCompleted(CoreWebView2 s, CoreWebView2NavigationCompletedEventArgs e)
            {
                if (e.NavigationId == navigation)
                {
                    done.TrySetResult(e.IsSuccess);
                }
            }
            core.NavigationStarting += OnStarting;
            core.NavigationCompleted += OnCompleted;
            bool complete = false;
            try
            {
                core.Navigate(UsagePageUrl);
                var loaded = Task.WhenAny(done.Task, Task.Delay(TimeSpan.FromSeconds(20)));
                while (!loaded.IsCompleted && !(complete = HasAllOfLast()))
                {
                    await Task.WhenAny(loaded, Task.Delay(PollInterval));
                }
            }
            finally
            {
                core.NavigationStarting -= OnStarting;
                core.NavigationCompleted -= OnCompleted;
            }

            // claude.ai は読み込み後に画面を組み立てるので、データが届くまで最大 20 秒待つ。
            // 前の回に読めた項目がそろったら、そこで終える(開いている間はページが CPU を使うため)。
            // そろわないときは、クレジットのデータが続けて届くことがあるので、開いてから 5 秒は待ち、データが途切れてから終える。
            string pagePath = "", text = "";
            var waited = Stopwatch.StartNew();
            var nextLook = TimeSpan.FromSeconds(8);
            while (!complete && waited.Elapsed < TimeSpan.FromSeconds(20))
            {
                await Task.Delay(PollInterval);
                complete = HasAllOfLast();
                bool usage = UsageParser.FromResponses(_responses.ToList()) is { Session: not null } or { Weekly: not null };
                bool settled = usage && waited.Elapsed >= TimeSpan.FromSeconds(5) && Stopwatch.GetElapsedTime(_lastResponse) >= TimeSpan.FromSeconds(1);
                if (!complete && (settled || waited.Elapsed >= nextLook))
                {
                    nextLook = waited.Elapsed + TimeSpan.FromSeconds(1);
                    (pagePath, text) = ReadPage(await core.ExecuteScriptAsync(PageScript));
                    if (settled || IsLoginPage(pagePath))
                    {
                        break;
                    }
                }
            }
            var result = UsageParser.FromResponses(_responses.ToList());
            // データにないもの(Duet のクレジットなど)は、本文の文字からも探す。
            result = result.Merge(UsageParser.FromText(text));

            if (result.HasAny)
            {
                Latest = result;
                if (!complete)
                {
                    _lastFullRead = Stopwatch.GetTimestamp();
                }
                UpdatedAt = DateTimeOffset.Now;
                Log.Write("Reader", $"読み取りました({string.Join(",", result.Sources)})");
                WriteFile();
                SetState(ReadState.Ok);
            }
            else
            {
                bool login = IsLoginPage(pagePath);
                Log.Write("Reader", login ? "ログインが必要です" : $"読み取れませんでした(場所={pagePath} 本文={text.Length}字 データ={_responses.Count}件)");
                SetState(login ? ReadState.NeedsLogin : ReadState.Failed);
            }
        }
        catch (Exception ex)
        {
            Log.Write("Reader", $"読み取りに失敗: {ex.GetType().Name}: {ex.Message}");
            SetState(ReadState.Failed);
        }
        finally
        {
            _reading = false;
            LeavePage();
        }
    }

    /// <summary>読み取った値(使用率・残り・戻る時刻だけ)を、ほかの自作アプリが読めるようにファイルに書く。</summary>
    private void WriteFile()
    {
        try
        {
            string path = Path.Combine(AppInfo.DataDirectory, UsageFile.Name);
            File.WriteAllText(path + ".tmp", UsageFile.ToJson(Latest, UpdatedAt!.Value));
            File.Move(path + ".tmp", path, overwrite: true); // 書きかけを読まれないように
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Write("Reader", $"値をファイルに書けません: {ex.Message}");
        }
    }

    /// <summary>読み終わったページを空にする。見える画面として開いているので、残しておくと次の読み取りまで動き続ける。</summary>
    private void LeavePage()
    {
        try
        {
            _web?.CoreWebView2?.Navigate(BlankPageUrl);
        }
        catch (Exception ex)
        {
            Log.Write("Reader", $"ページを空にできません: {ex.GetType().Name}: {ex.Message}");
        }
    }

    /// <summary>前の回に読めた項目が、受け取ったデータだけでそろって、続くデータも来なくなったか。</summary>
    private bool HasAllOfLast() =>
        _responses.Count > 0 && Latest.HasAny &&
        _lastFullRead is { } full && Stopwatch.GetElapsedTime(full) < FullReadInterval &&
        Stopwatch.GetElapsedTime(_lastResponse) >= QuietTime &&
        UsageParser.FromResponses(_responses.ToList()).Covers(Latest);

    private static bool IsLoginPage(string path) => path.StartsWith("/login", StringComparison.Ordinal) || path.StartsWith("/auth", StringComparison.Ordinal);

    private static (string Path, string Text) ReadPage(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            return root.ValueKind == JsonValueKind.Object
                ? (root.GetProperty("path").GetString() ?? "", root.GetProperty("text").GetString() ?? "")
                : ("", "");
        }
        catch (Exception)
        {
            return ("", "");
        }
    }

    private void SetState(ReadState state)
    {
        State = state;
        Changed?.Invoke();
    }

    // ===== ログイン =====

    /// <summary>ログイン用のウインドウを開く(開いていれば手前に出す)。閉じたら読み直す。</summary>
    public async void ShowLogin()
    {
        if (_login != null)
        {
            _login.Activate();
            return;
        }
        var web = new WebView2();
        var window = new Window { Title = Loc.T("Claude にログイン", "Sign in to Claude"), Content = web };
        _login = window;
        LimitCpu(false); // 本人が使う間は、ふつうの速さにする
        window.Closed += (_, _) =>
        {
            _login = null;
            LimitCpu(true);
            _queue.TryEnqueue(() => _ = RefreshAsync());
        };
        const int width = 480, height = 760;
        var area = DisplayArea.GetFromWindowId(window.AppWindow.Id, DisplayAreaFallback.Primary).WorkArea;
        window.AppWindow.MoveAndResize(new RectInt32(area.X + (area.Width - width) / 2, area.Y + (area.Height - height) / 2, width, height));
        window.Activate();
        try
        {
            await web.EnsureCoreWebView2Async();
            web.CoreWebView2.Navigate(UsagePageUrl);
        }
        catch (Exception ex)
        {
            Log.Write("Reader", $"ログイン用の WebView2 を起動できません: {ex.Message}");
        }
    }

    private void LimitCpu(bool limited)
    {
        if (_web?.CoreWebView2 is { } core)
        {
            CpuLimit.Apply(core, limited);
        }
    }

    public void Dispose()
    {
        _settings.Changed -= ApplyInterval;
        _poll.Stop();
        _login?.Close();
        _host?.Close();
    }
}
