using ClaudeUsageMeter.Taskbar;
using Xunit;

/// <summary>全画面のアプリに覆われているかの決まり。</summary>
public class FullScreenRuleTests
{
    private static ScreenWindow W(ScreenWindowKind kind, bool here = true, bool full = false, bool topmost = false) => new(kind, here, full, topmost);

    [Fact]
    public void JudgesEachMonitorFromTheFrontWindow()
    {
        var app = W(ScreenWindowKind.App);
        var game = W(ScreenWindowKind.App, full: true);
        var elsewhere = W(ScreenWindowKind.App, here: false);
        var desktop = W(ScreenWindowKind.Desktop);
        var overlay = W(ScreenWindowKind.Overlay, full: true, topmost: true);
        var mini = W(ScreenWindowKind.App, topmost: true);
        var shell = W(ScreenWindowKind.Shell, topmost: true);

        Assert.True(FullScreenRule.IsCovered(game, [game, desktop])); // アクティブなゲームが覆っている
        Assert.True(FullScreenRule.IsCovered(elsewhere, [elsewhere, game, desktop])); // 別のモニターのアプリを使っていても、覆われている
        Assert.True(FullScreenRule.IsCovered(desktop, [game, desktop])); // 別のモニターのデスクトップを押しても、覆われている
        Assert.True(FullScreenRule.IsCovered(null, [shell, mini, game, desktop])); // タスクバーやミニプレーヤーの奥のゲームを見つける
        Assert.False(FullScreenRule.IsCovered(app, [app, game, desktop])); // ゲームの手前でふつうのアプリを使っている
        Assert.False(FullScreenRule.IsCovered(elsewhere, [elsewhere, app, game, desktop])); // ふつうのアプリの奥に隠れたゲームは数えない
        Assert.False(FullScreenRule.IsCovered(elsewhere, [elsewhere, overlay, desktop])); // 透明なオーバーレイは数えない
        Assert.False(FullScreenRule.IsCovered(desktop, [desktop, game])); // 「デスクトップを表示」の奥のゲームは数えない
        Assert.False(FullScreenRule.IsCovered(shell, [shell, game, desktop])); // このモニターのスタートメニューやタスクバーを使っている
    }

    [Fact]
    public void TellsFullScreenFromMaximized()
    {
        Assert.True(FullScreenRule.IsFullScreen(true, true, true, false)); // タスクバーの場所まで覆っていれば、枠があっても全画面
        Assert.False(FullScreenRule.IsFullScreen(true, false, true, false)); // 自動的に隠れるタスクバーでの最大化は全画面ではない
        Assert.True(FullScreenRule.IsFullScreen(true, false, true, true)); // 枠を残したままのゲーム
        Assert.False(FullScreenRule.IsFullScreen(false, true, false, false)); // 覆っていない
    }
}
