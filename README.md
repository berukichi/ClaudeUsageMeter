# Claude Usage Meter

Claude の使用量を Windows 11 のタスクバーに小さく表示する、個人用の単機能アプリ。
Leaves Dock の「Claude 使用率」を、Kotoha と同じタスクバーへの組み込みで単体のアプリにしたもの。

> Anthropic の公式のアプリではありません。claude.ai の非公開のページとデータを読んでいるので、claude.ai 側の変更で読めなくなることがあります。
> Claude は Anthropic の商標です。

## 表示

| 見出し | 内容 |
|---|---|
| SESSION | 現在のセッション(5 時間の枠)の使用率 |
| WEEKLY | 週の使用率(すべてのモデル)。ホバーではモデルごとの週の枠も |
| DUET | Claude Duet の無料クレジットの残り |
| CREDIT | 購入した使用量クレジット(前払い)の残高 |
| EXTRA | 追加の使用量(従量課金)の、今月の上限までの残り。オフなら OFF |

- 既定でタスクバーに出すのは SESSION と WEEKLY。設定で切り替えられる。
- ホバーで、すべての項目とリセットまでの時間を出す。
- クリックで今すぐ更新、右クリックでメニュー(更新・使用量のページ・ログイン・設定)。
- 画面にはラベルと数値だけを出し、説明はヘルプ(設定画面で F1)にまとめている。

## 読み取りのしかた

Leaves の ClaudeUsagePanel と同じ。`https://claude.ai/settings/usage` を画面の外に置いた WebView2 で開き、
ページが自分で読み込むデータ(`/api/organizations/{id}/usage` など)と本文から数値を取り出す。このアプリから claude.ai へ追加の問い合わせはしない。
CPU の使いかたを抑えるための工夫:

- 前の回に読めた項目がそろったら、5 秒待たずに読み取りを終える(新しく増えた項目を見つけるため、1 時間に 1 回は最後まで待つ)。
- 読み終わるたびにページを空(`about:blank`)にする。開いたままだと、次の読み取りまでの間もページが動き続けるため。
- 読み取り用の WebView2 が使う論理プロセッサを 1 つに絞る。claude.ai のページは開くときに大量のスクリプトを多くのスレッドで一気に処理するため。
  その分、読み取りには少し長くかかる。ログイン用のウインドウを開いている間は絞らない。

| 項目 | 読むところ | 確かめたか |
|---|---|---|
| SESSION / WEEKLY | usage の `five_hour` / `seven_day`(`utilization`・`resets_at`) | Leaves で読めている |
| EXTRA | usage の `extra_usage`(`is_enabled`・`monthly_limit`・`used_credits`。整数はセント単位と見ている) | 2026-12-23 のデータにはこの項目がなく、「--」になる |
| CREDIT | `/api/organizations/{id}/prepaid/credits` の `amount`(セント単位) | 2026-12-23 に読めた |
| DUET | usage の `maple_sundial`(`remaining_dollars`・`limit_dollars`・`resets_at`、1 日の枠の `daily_remaining_dollars`・`daily_resets_at`)。項目名は符丁なので、同じ形の項目や本文も探す | 項目名は 2026-12-23 のデータで確認 |

読めないときは、ログ(`%LocalAppData%\ClaudeUsageMeter\logs\app.log`)に、受け取ったデータのパスと項目名(値は含めない)が残る。
それを見て `src/ClaudeUsageMeter.Core/UsageParser.cs` を直す。

ログイン情報は `%LocalAppData%\ClaudeUsageMeter\webview2`(WebView2 のプロファイル)にだけ残る。

## タスクバーでの並び

QuickSlot・Kotoha・TrayAudioMixer と同じ決まり(`docs/taskbar-order.md`)で、番号 4 の「いちばん外側」として並ぶ。
ほかの 3 アプリの今の版は知らない番号をいちばん外側として扱うので、ほかのアプリを変えずに重ならない。

## 入れかた(配布の zip)

1. [リリース](https://github.com/berukichi/ClaudeUsageMeter/releases/latest)から `ClaudeUsageMeter-win-x64.zip`(ARM の PC は `ClaudeUsageMeter-win-arm64.zip`)をダウンロードする。
2. zip を右クリック → プロパティ → 「許可する」にチェック → OK(しないと、展開した exe を開くたびに警告が出ることがある)。
3. 好きな場所(例: `%LocalAppData%\Programs`)に展開し、`ClaudeUsageMeter\ClaudeUsageMeter.exe` を開く。
4. 署名していないので、初回は「Windows によって PC が保護されました」が出ることがある。「詳細情報」→「実行」で開く。
5. 設定画面の「ログイン...」から claude.ai にログインする。

Windows 11 が必要(WebView2 ランタイムは Windows 11 に入っている)。.NET と Windows App SDK は zip に入っているので、別に入れる必要はない。

アンインストール: 設定で「Windows の起動時に自動で起動する」をオフにして終了し、展開したフォルダーと `%LocalAppData%\ClaudeUsageMeter` を削除する。

## ほかのアプリから値を読む

読み取るたびに、最後に読めた値を `%LocalAppData%\ClaudeUsageMeter\usage.json` に書く(UTF-8 の JSON。読めなかった項目は書かない)。値は使用率・残り・戻る時刻だけで、ログインの情報は入らない。

```json
{"updatedAt":"2026-12-28T00:10:00+09:00",
 "session":{"percent":23,"resetsAt":"…"}, "weekly":{"percent":41,"resetsAt":"…"},
 "duet":{"remaining":420.5,"currency":"USD","total":500,"resetsAt":"…"}, "duetDaily":{"remaining":60,"currency":"USD","total":null,"resetsAt":"…"},
 "credit":{"remaining":4.62,"currency":"USD","total":null,"resetsAt":null}}
```

## 構成

- `src/ClaudeUsageMeter` … アプリ(WinUI 3、パッケージなし)。
  - `Taskbar` … タスクバーへの表示(Kotoha と同じ `TaskbarProbe` → `TaskbarPlacement` → `TaskbarStrip`、`TaskbarHost` が見張る)。
  - `Services/UsageReader.cs` … claude.ai の読み取り(WebView2)とログイン用のウインドウ。
  - `Views` … 設定画面とヘルプ。
- `src/ClaudeUsageMeter.Core` … 画面を使わない処理(データの読み取り・表示の文字)。
- `tests/ClaudeUsageMeter.Tests` … Core のテスト(`dotnet test tests/ClaudeUsageMeter.Tests`)。
- `tests/LinuxCompileCheck` … Windows がない環境でアプリのコードの型チェックだけをする(`dotnet build tests/LinuxCompileCheck`)。

## ビルド

- 手元で: `dotnet build ClaudeUsageMeter.slnx -p:Platform=x64`(Visual Studio でも開ける)。
- 配布用の zip: `powershell -ExecutionPolicy Bypass -File scripts\build-release.ps1`(`-Arch arm64` も)→ `dist\`。
- GitHub Actions(`.github/workflows/build.yml`): push ごとにビルドとテストをし、zip を成果物に置く。GitHub でリリースを公開する(Releases → Draft a new release → タグ `v1.0.0` など → Publish release)か、`v` で始まるタグを push すると、10 分ほどで zip がリリースに載る。
