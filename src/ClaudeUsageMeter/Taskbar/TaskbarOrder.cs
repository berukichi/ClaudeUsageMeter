using ClaudeUsageMeter.Services;

namespace ClaudeUsageMeter.Taskbar;

/// <summary>
/// 同じ作者のアプリ(QuickSlot・TrayAudioMixer・Kotoha・Claude Usage Meter)がタスクバーで重ならないための共通の決まり。
/// 詳しくは docs/taskbar-order.md。Kotoha の Taskbar/TaskbarOrder.cs をもとに、Claude Usage Meter の番号(4)を足したもの。
/// ほかの 3 アプリは知らない番号を「いちばん外側」として扱うので、Claude Usage Meter はほかのアプリを変えずに、いちばん外側に並ぶ。
///
/// 各アプリは、タスクバーに出す表示のウインドウに次の目印(ウインドウのプロパティ)を付ける。
/// - "beruk.TaskbarStrip": アプリの番号(QuickSlot=1、TrayAudioMixer=2、Kotoha=3、Claude Usage Meter=4)。古い版も読むので、値は変えないこと。
/// - "beruk.TaskbarStrip.Side": 選んでいる位置(<see cref="TaskbarSide"/> の値 + 1)。これを付けない古い版もある。
/// - "beruk.TaskbarStrip.Rule": どの決まりで並べているか(<see cref="RuleVersion"/>)。付けていなければ古い決まり。
///
/// 2 つのアプリのうち、相手を避けるのはどちらか片方だけ(両方が避け合うと、いつまでも位置が決まらない)。
/// 避けない側が基準の位置(端・アイコン・真ん中)に近いところを取り、避ける側はその外側に並ぶ。
/// </summary>
public static class TaskbarOrder
{
    public const string RankProperty = "beruk.TaskbarStrip";
    public const string SideProperty = "beruk.TaskbarStrip.Side";
    public const string RuleProperty = "beruk.TaskbarStrip.Rule";

    /// <summary>
    /// 今の決まりの版。2: QuickSlot → Kotoha → TrayAudioMixer(2026-12-23)。
    /// 目印のない版(1)は、QuickSlot → TrayAudioMixer → Kotoha の古い決まり(<see cref="OldAvoids"/>)で動いている。
    /// </summary>
    public const int RuleVersion = 2;

    public const int QuickSlot = 1, TrayAudioMixer = 2, Kotoha = 3, UsageMeter = 4;

    /// <summary>
    /// 並びの順(標準のアイコンに近いほうから)。QuickSlot → Kotoha → TrayAudioMixer → Claude Usage Meter。
    /// Claude Usage Meter(と知らない番号)は 3 で、ほかの 3 アプリの今の版と同じ扱い。
    /// 目印の番号(<see cref="QuickSlot"/> など)とは別。番号は古い版が読むので変えられない。
    /// </summary>
    private static int Position(int rank) => rank switch
    {
        QuickSlot => 0,
        Kotoha => 1,
        TrayAudioMixer => 2,
        _ => 3, // UsageMeter もここ(ほかのアプリの今の版と食い違わないように、番号の分岐は足さない)
    };

    /// <summary>
    /// me(番号 myRank、位置 mySide)が、other を避けるか。otherSide は相手が位置の目印を付けていなければ null。
    /// - ふつうは、並びの順があとのほう(外側)が、前のほう(内側)を避ける。標準のアイコンから QuickSlot → Kotoha → TrayAudioMixer。
    /// - ただし外側のアプリが右端か左端を選んでいるときは、そのアプリが端を取り、内側のアプリが避ける。
    ///   端から TrayAudioMixer → Kotoha → QuickSlot(標準のアイコンにいちばん近いのは、どちらでも QuickSlot)。
    /// - 相手が古い決まりで動く版(otherRule が <see cref="RuleVersion"/> より小さいか、位置の目印がない)なら、
    ///   こちらも古い決まりに合わせる。合わせないと、両方が避け合うか、重なってしまう。
    /// </summary>
    public static bool Avoids(int myRank, TaskbarSide mySide, int otherRank, TaskbarSide? otherSide, int otherRule = RuleVersion)
    {
        if (otherRule < RuleVersion || otherSide is not { } theirs)
        {
            return OldAvoids(myRank, mySide, otherRank, otherSide);
        }
        bool meOuter = Position(myRank) > Position(otherRank);
        bool outerAtEdge = IsEdge(meOuter ? mySide : theirs);
        return meOuter != outerAtEdge;
    }

    /// <summary>
    /// 古い決まり(版 1)。番号の大きいほうが小さいほうを避ける(QuickSlot → TrayAudioMixer → Kotoha)。
    /// ただし TrayAudioMixer が右端か左端を選んでいて、QuickSlot が位置の目印を付けているときは、QuickSlot が避ける。
    /// </summary>
    private static bool OldAvoids(int myRank, TaskbarSide mySide, int otherRank, TaskbarSide? otherSide)
    {
        if (myRank == TrayAudioMixer && otherRank == QuickSlot)
        {
            return !(IsEdge(mySide) && otherSide != null);
        }
        if (myRank == QuickSlot && otherRank == TrayAudioMixer)
        {
            return otherSide is { } side && IsEdge(side);
        }
        return otherRank < myRank;
    }

    public static bool IsEdge(TaskbarSide side) => side is TaskbarSide.FarLeft or TaskbarSide.FarRight;
}
