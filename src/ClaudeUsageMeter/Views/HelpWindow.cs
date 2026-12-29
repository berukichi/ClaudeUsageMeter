using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Graphics;

namespace ClaudeUsageMeter.Views;

/// <summary>ヘルプ(設定画面の F1)。アプリの画面には説明の文を出さず、ここにまとめる。</summary>
internal sealed partial class HelpWindow : Window
{
    private static readonly (string Title, string Ja, string En)[] Sections =
    {
        ("Claude Usage Meter",
         "Claude の使用量を、タスクバーに小さく表示する個人用のアプリです。Anthropic の公式のアプリではありません。",
         "A personal app that shows your Claude usage on the taskbar. It is not an official Anthropic app."),
        ("SESSION / WEEKLY / DUET / CREDIT / EXTRA",
         "SESSION: 現在のセッション(5 時間の枠)の使用率。\nWEEKLY: 週の使用率(すべてのモデル)。ホバーではモデルごとの週の枠も出します。\nDUET: Claude Duet の無料クレジットの残り。ホバーでは、枠の額・リセットまでの時間・24 時間の上限までの残り(24h)も出します。\nCREDIT: 購入した使用量クレジット(前払い)の残高。\nEXTRA: 追加の使用量(従量課金)の、今月の上限までの残り。オフのときは OFF。\n読めなかった項目は「--」です。タスクバーに出す項目は設定で選べます。ホバーすると、すべての項目と、リセットまでの時間(SESSION は 時:分、WEEKLY は 日と時間)を出します。",
         "SESSION: current 5-hour session. WEEKLY: weekly usage (all models); hover also shows per-model weekly limits. DUET: Claude Duet free credit left. CREDIT: prepaid usage credit balance. EXTRA: extra usage left this month (OFF when turned off). \"--\" means it could not be read. Hover shows every item and the time until reset."),
        (Loc.T("操作", "Using it"),
         "クリック: 今すぐ更新。\n右クリック: 今すぐ更新・使用量のページを開く・ログイン・設定。\n通知領域のアイコン: クリックで設定、右クリックで終了など。\n読めなかったとき・ログインが必要なときは、タスクバーの値が薄くなります(最後に読めた値を出したまま)。",
         "Click: refresh now. Right-click: refresh, open the usage page, sign in, settings. Notification area icon: click for settings, right-click to exit. Values are dimmed when they could not be read or you need to sign in."),
        (Loc.T("しくみ", "How it works"),
         "claude.ai の使用量のページ(https://claude.ai/settings/usage)を、画面の外に置いた組み込みのブラウザー(WebView2)で開き、ページが自分で読み込むデータと本文から数値を読み取ります(Leaves と同じ方法)。このアプリから claude.ai へ追加の問い合わせはしません。\nclaude.ai の非公開のページとデータを読んでいるので、claude.ai 側の変更で読めなくなることがあります。\nEXTRA の読み取り方は、まだ実際のデータで確かめていません。読めないときは、ログに残るデータの項目名(値は含みません)が手がかりになります。",
         "It opens the claude.ai usage page (https://claude.ai/settings/usage) in an off-screen WebView2 and reads the data the page loads by itself and its text, the same way as Leaves. It sends no extra requests. Because it reads claude.ai's private page and data, changes on claude.ai can break it. EXTRA has not been checked against real data yet."),
        (Loc.T("ログイン", "Signing in"),
         "初めて使うときは、設定の「ログイン...」か、右クリックの「Claude にログイン...」で開くウインドウから、claude.ai にログインしてください。閉じると読み直します。\nログインの情報は、このパソコンの %LocalAppData%\\ClaudeUsageMeter\\webview2 にだけ残ります。ほかへは送りません。",
         "Sign in to claude.ai from Settings > Sign in... or right-click > Sign in to Claude... It reads again when you close the window. The sign-in is kept only in %LocalAppData%\\ClaudeUsageMeter\\webview2 on this PC."),
        (Loc.T("表示する場所", "Position"),
         "QuickSlot・Kotoha・TrayAudioMixer と同じ 5 つから選びます。いっしょに使うときは、このアプリがいちばん外側に並びます(標準のアイコンから QuickSlot → Kotoha → TrayAudioMixer → Claude Usage Meter。右端・左端を選んだときは、端から Claude Usage Meter → TrayAudioMixer → Kotoha → QuickSlot)。空きが足りないときや、タスクバーが縦置きのときは、アイコンだけになります。",
         "Same five choices as QuickSlot, Kotoha and TrayAudioMixer. With them, this app goes outermost. When there is no room, or the taskbar is vertical, only an icon is shown."),
        (Loc.T("ファイルの場所とアンインストール", "Files and uninstalling"),
         "設定: %LocalAppData%\\ClaudeUsageMeter\\settings.json\n最後に読めた値(使用率・残り・戻る時刻だけ): %LocalAppData%\\ClaudeUsageMeter\\usage.json。同じパソコンのほかのアプリが読めるように置いています。\nログ: %LocalAppData%\\ClaudeUsageMeter\\logs\\app.log\nアンインストール: 設定で「Windows の起動時に自動で起動する」をオフにしてから終了し、展開したフォルダーと %LocalAppData%\\ClaudeUsageMeter を削除します。",
         "Settings: %LocalAppData%\\ClaudeUsageMeter\\settings.json. Last values (percentages, amounts left and reset times only), for other apps on this PC: %LocalAppData%\\ClaudeUsageMeter\\usage.json. Log: %LocalAppData%\\ClaudeUsageMeter\\logs\\app.log. To uninstall, turn off Start with Windows, exit, then delete the app folder and %LocalAppData%\\ClaudeUsageMeter."),
    };

    public HelpWindow()
    {
        Title = Loc.T($"{AppInfo.Name} のヘルプ", $"{AppInfo.Name} help");
        SystemBackdrop = new MicaBackdrop();
        var panel = new StackPanel { Spacing = 6, Padding = new Thickness(24, 20, 24, 24) };
        foreach (var (title, ja, en) in Sections)
        {
            panel.Children.Add(new TextBlock { Text = title, FontSize = 15, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 10, 0, 0) });
            panel.Children.Add(new TextBlock { Text = Loc.T(ja, en), TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true, LineHeight = 20 });
        }
        panel.Children.Add(new TextBlock { Text = $"{AppInfo.Name} {AppInfo.Version}", FontSize = 12, Opacity = 0.6, Margin = new Thickness(0, 16, 0, 0) });
        panel.Children.Add(ThirdPartyNotices());
        Content = new ScrollViewer { Content = panel };
        AppWindow.Resize(new SizeInt32(620, 760));
    }

    private static Expander ThirdPartyNotices()
    {
        string text;
        try
        {
            text = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "THIRD-PARTY-NOTICES.txt"));
        }
        catch (IOException ex)
        {
            text = ex.Message;
        }
        return new Expander
        {
            Header = Loc.T("サードパーティーのライセンス", "Third-party licenses"),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Content = new TextBlock { Text = text, FontFamily = new FontFamily("Consolas"), FontSize = 11, TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true },
        };
    }
}
