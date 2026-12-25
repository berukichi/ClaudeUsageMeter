namespace ClaudeUsageMeter.Core;

/// <summary>表示できる項目。値は設定ファイルに名前で保存する。</summary>
public enum UsageItem
{
    /// <summary>現在のセッション(5 時間枠)の使用率。</summary>
    Session,

    /// <summary>週の使用率(すべてのモデル)。</summary>
    Weekly,

    /// <summary>Claude Duet の無料クレジットの残り。</summary>
    Duet,

    /// <summary>購入した使用量クレジット(前払い)の残り。</summary>
    Credit,

    /// <summary>追加の使用量(月の上限つきの従量課金)の、今月の残り。</summary>
    Extra,
}

/// <summary>金額。Amount は通貨の単位(ドルなど)。</summary>
public readonly record struct Money(decimal Amount, string Currency)
{
    public override string ToString() => UsageFormat.Money(this);
}

/// <summary>使用率の枠ひとつ(セッション、週、モデルごとの週)。Percent は 0〜100(超えることもある)。</summary>
public sealed record UsageWindow(double Percent, DateTimeOffset? ResetsAt);

/// <summary>月の上限つきの追加の使用量。</summary>
public sealed record ExtraUsage(bool Enabled, Money? Limit, Money? Used)
{
    /// <summary>今月の残り。上限がなければ null。</summary>
    public Money? Remaining => Limit is { } limit && Used is { } used ? limit with { Amount = Math.Max(0, limit.Amount - used.Amount) } : null;
}

/// <summary>
/// Claude Duet のクレジット。Remaining は今の枠(週)の残り、Total はその枠の額(わからなければ null)。
/// Daily は 1 日(24 時間)の上限までの残り(上限がなければ null)。
/// </summary>
public sealed record DuetCredit(Money Remaining, Money? Total, DateTimeOffset? ResetsAt = null, Money? Daily = null, DateTimeOffset? DailyResetsAt = null);

/// <summary>
/// 読み取った結果のまとめ。読めなかった項目は null。
/// Sources は、どこから読めたか(診断用。値は入れない)。
/// </summary>
public sealed record UsageSnapshot(
    UsageWindow? Session,
    UsageWindow? Weekly,
    IReadOnlyList<(string Name, UsageWindow Window)> ModelWeekly,
    ExtraUsage? Extra,
    Money? Credit,
    DuetCredit? Duet,
    IReadOnlyList<string> Sources)
{
    public static readonly UsageSnapshot Empty = new(null, null, Array.Empty<(string, UsageWindow)>(), null, null, null, Array.Empty<string>());

    public bool HasAny => Session != null || Weekly != null || Extra != null || Credit != null || Duet != null;

    /// <summary>other で読めている項目が、こちらでもすべて読めているか(値は比べない)。</summary>
    public bool Covers(UsageSnapshot other) =>
        (Session != null || other.Session == null) &&
        (Weekly != null || other.Weekly == null) &&
        (ModelWeekly.Count > 0 || other.ModelWeekly.Count == 0) &&
        (Extra != null || other.Extra == null) &&
        (Credit != null || other.Credit == null) &&
        (Duet != null || other.Duet == null);

    /// <summary>other で読めた項目で埋める(こちらで読めているものは残す)。</summary>
    public UsageSnapshot Merge(UsageSnapshot other) => new(
        Session ?? other.Session,
        Weekly ?? other.Weekly,
        ModelWeekly.Count > 0 ? ModelWeekly : other.ModelWeekly,
        Extra ?? other.Extra,
        Credit ?? other.Credit,
        Duet ?? other.Duet,
        Sources.Concat(other.Sources).Distinct().ToList());
}
