using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ClaudeUsageMeter.Core;

/// <summary>
/// claude.ai の使用量ページが自分で読み込むデータ(JSON)と、ページの本文から数値を取り出す。
/// Leaves の ClaudeUsageParser(2026-12-11)をもとにしている。
///
/// 【注意】claude.ai の非公開のデータを読んでいるので、形が変わると読めなくなる。
/// - セッションと週: …/api/organizations/{id}/usage の five_hour / seven_day(utilization は 0〜100、resets_at は ISO 8601)。
///   Leaves で実際に読めている形。
/// - 追加の使用量: 同じデータの extra_usage(is_enabled・monthly_limit・used_credits)。金額の単位は確かめていない
///   (整数なのでセント単位と見ている)。
/// - 前払いのクレジット: パスに prepaid か credit を含むデータの amount / balance / remaining。形は確かめていない。
/// - Claude Duet のクレジット: usage の maple_sundial(2026-12-23 に実際のデータの項目名で確かめた。limit_dollars・
///   remaining_dollars・resets_at と、1 日の上限の daily_remaining_dollars・daily_resets_at がある)。項目名は符丁なので変わりうる。
///   見つからなければ、同じ形(total_limit_dollars か daily_limit_dollars を持つ)の項目、名前に duet を含む項目、
///   本文の「Duet … $12.34」の順に探す。
/// 読み取れなかったときのために、データの項目名(値は含めない)を <see cref="DescribeKeys"/> でログに残す。
/// </summary>
public static class UsageParser
{
    // ===== JSON =====

    /// <summary>ページが受け取ったデータ(パスと JSON)をまとめて読む。読めないものは無視する。</summary>
    public static UsageSnapshot FromResponses(IEnumerable<(string Path, string Json)> responses)
    {
        var result = UsageSnapshot.Empty;
        foreach (var (path, json) in responses)
        {
            try
            {
                using var document = JsonDocument.Parse(json);
                result = result.Merge(FromJson(path, document.RootElement));
            }
            catch (JsonException)
            {
                // JSON でない応答は飛ばす。
            }
        }
        return result;
    }

    public static UsageSnapshot FromJson(string path, JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object)
        {
            return UsageSnapshot.Empty;
        }
        var sources = new List<string>();
        var session = ReadWindow(root, "five_hour");
        var weekly = ReadWindow(root, "seven_day");
        var models = new List<(string, UsageWindow)>();
        foreach (var property in root.EnumerateObject())
        {
            if (property.Name.StartsWith("seven_day_", StringComparison.Ordinal) && ReadWindow(root, property.Name) is { } w)
            {
                models.Add((property.Name["seven_day_".Length..], w));
            }
        }
        if (session != null || weekly != null)
        {
            sources.Add("usage-json");
        }

        ExtraUsage? extra = null;
        if (root.TryGetProperty("extra_usage", out var e) && e.ValueKind == JsonValueKind.Object)
        {
            string currency = Currency(e) ?? Currency(root) ?? "USD";
            extra = new ExtraUsage(
                e.TryGetProperty("is_enabled", out var on) && on.ValueKind == JsonValueKind.True,
                MoneyOf(e, currency, "monthly_limit", "limit", "monthly_limit_cents"),
                MoneyOf(e, currency, "used_credits", "amount_used", "used", "used_cents"));
            sources.Add("extra_usage");
        }

        Money? credit = null;
        string lowerPath = path.ToLowerInvariant();
        if ((lowerPath.Contains("prepaid") || lowerPath.Contains("credit")) && !lowerPath.Contains("duet"))
        {
            credit = MoneyOf(root, Currency(root) ?? "USD", "amount", "balance", "remaining", "available", "amount_cents", "balance_cents");
            if (credit != null)
            {
                sources.Add("credit-json");
            }
        }

        var duet = ReadPromoWindow(root) ?? FindDuet(root);
        if (duet != null)
        {
            sources.Add("duet-json");
        }
        return new UsageSnapshot(session, weekly, models, extra, credit, duet, sources);
    }

    private static UsageWindow? ReadWindow(JsonElement root, string name)
    {
        if (!root.TryGetProperty(name, out var window) || window.ValueKind != JsonValueKind.Object ||
            !window.TryGetProperty("utilization", out var u) || u.ValueKind != JsonValueKind.Number)
        {
            return null;
        }
        DateTimeOffset? resetsAt = window.TryGetProperty("resets_at", out var r) && r.ValueKind == JsonValueKind.String &&
            DateTimeOffset.TryParse(r.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var parsed)
                ? parsed
                : null;
        return new UsageWindow(Math.Max(0, u.GetDouble()), resetsAt);
    }

    /// <summary>
    /// Claude Duet のクレジットの枠。usage のデータでは maple_sundial(週の枠と 1 日の枠がある)。
    /// 項目名は符丁なので、名前が変わっても読めるよう、同じ形の項目も探す。
    /// </summary>
    private static DuetCredit? ReadPromoWindow(JsonElement root)
    {
        JsonElement? found = root.TryGetProperty("maple_sundial", out var known) && known.ValueKind == JsonValueKind.Object ? known : null;
        if (found == null)
        {
            foreach (var property in root.EnumerateObject())
            {
                if (property.Value.ValueKind == JsonValueKind.Object &&
                    (property.Value.TryGetProperty("total_limit_dollars", out _) || property.Value.TryGetProperty("daily_limit_dollars", out _)))
                {
                    found = property.Value;
                    break;
                }
            }
        }
        if (found is not { } w)
        {
            return null;
        }
        var remaining = MoneyOf(w, "USD", "remaining_dollars");
        var total = MoneyOf(w, "USD", "limit_dollars");
        if (remaining == null && total != null && MoneyOf(w, "USD", "used_dollars") is { } used)
        {
            remaining = total.Value with { Amount = Math.Max(0, total.Value.Amount - used.Amount) };
        }
        if (remaining is not { } r)
        {
            return null;
        }
        return new DuetCredit(r, total, DateOf(w, "resets_at"), MoneyOf(w, "USD", "daily_remaining_dollars"), DateOf(w, "daily_resets_at"));
    }

    private static DateTimeOffset? DateOf(JsonElement element, string name) =>
        element.TryGetProperty(name, out var r) && r.ValueKind == JsonValueKind.String &&
        DateTimeOffset.TryParse(r.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var parsed)
            ? parsed
            : null;

    /// <summary>名前に duet を含む項目(入れ子の中も)から、残りと総額を探す。</summary>
    private static DuetCredit? FindDuet(JsonElement element, int depth = 0)
    {
        if (depth > 6)
        {
            return null;
        }
        if (element.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in element.EnumerateObject())
            {
                if (property.Name.Contains("duet", StringComparison.OrdinalIgnoreCase))
                {
                    if (property.Value.ValueKind == JsonValueKind.Object)
                    {
                        string currency = Currency(property.Value) ?? Currency(element) ?? "USD";
                        var remaining = MoneyOf(property.Value, currency,
                            "remaining", "balance", "available", "remaining_amount", "amount_remaining", "remaining_credits",
                            "credits_remaining", "remaining_cents", "balance_cents");
                        var total = MoneyOf(property.Value, currency, "total", "granted", "limit", "amount", "initial_amount", "total_cents", "amount_cents");
                        if (remaining == null && total != null && MoneyOf(property.Value, currency, "used", "used_credits", "amount_used", "spent") is { } used)
                        {
                            remaining = total.Value with { Amount = Math.Max(0, total.Value.Amount - used.Amount) };
                        }
                        if (remaining is { } r)
                        {
                            return new DuetCredit(r, total);
                        }
                    }
                }
                if (FindDuet(property.Value, depth + 1) is { } found)
                {
                    return found;
                }
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in element.EnumerateArray())
            {
                if (FindDuet(item, depth + 1) is { } found)
                {
                    return found;
                }
            }
        }
        return null;
    }

    private static string? Currency(JsonElement element) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty("currency", out var c) && c.ValueKind == JsonValueKind.String
            ? c.GetString()?.ToUpperInvariant()
            : null;

    /// <summary>
    /// names のうち最初に見つかった数値を金額にする。名前が _dollars で終わればドル、_cents・_minor・_minor_units で終われば
    /// 補助単位(セント)。どちらでもなければ、整数なら補助単位、小数があればそのままの単位と見る
    /// (prepaid/credits の amount は整数で、セント単位なのを 2026-12-23 に実際の表示で確かめた)。円のように補助単位のない通貨は、そのまま。
    /// </summary>
    private static Money? MoneyOf(JsonElement element, string currency, params string[] names)
    {
        foreach (string name in names)
        {
            if (!element.TryGetProperty(name, out var value))
            {
                continue;
            }
            decimal amount;
            bool minor;
            if (value.ValueKind == JsonValueKind.Number && value.TryGetDecimal(out amount))
            {
                minor = name.EndsWith("_dollars", StringComparison.Ordinal) ? false
                    : name.EndsWith("_cents", StringComparison.Ordinal) || name.EndsWith("_minor", StringComparison.Ordinal) ||
                      name.EndsWith("_minor_units", StringComparison.Ordinal) || amount == decimal.Truncate(amount);
            }
            else if (value.ValueKind == JsonValueKind.Object && value.TryGetProperty("amount", out var inner) && inner.TryGetDecimal(out amount))
            {
                currency = Currency(value) ?? currency;
                minor = amount == decimal.Truncate(amount);
            }
            else
            {
                continue;
            }
            if (minor && !UsageFormat.IsZeroDecimal(currency))
            {
                amount /= 100m;
            }
            return new Money(amount, currency);
        }
        return null;
    }

    /// <summary>JSON の項目名の一覧(入れ子は a.b の形)。値は含めない。形が変わったときの診断用。</summary>
    public static string DescribeKeys(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var names = new List<string>();
            Collect(document.RootElement, "", names, 0);
            return names.Count == 0 ? document.RootElement.ValueKind.ToString() : string.Join(",", names.Take(60));
        }
        catch (JsonException)
        {
            return "(JSONではない)";
        }

        static void Collect(JsonElement element, string prefix, List<string> names, int depth)
        {
            if (element.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in element.EnumerateArray().Take(1))
                {
                    Collect(item, prefix + "[]", names, depth + 1);
                }
                return;
            }
            if (element.ValueKind != JsonValueKind.Object || depth > 3)
            {
                return;
            }
            foreach (var property in element.EnumerateObject())
            {
                string name = prefix.Length == 0 ? property.Name : $"{prefix}.{property.Name}";
                names.Add(name);
                Collect(property.Value, name, names, depth + 1);
            }
        }
    }

    // ===== 本文の文字(JSON が読めなかったとき) =====

    private static readonly Regex WeeklyWords = new(@"今週|週間|1\s*週|this week|7\s*日|すべてのモデル|weekly|7[-\s]?day|all models", RegexOptions.IgnoreCase);
    private static readonly Regex SessionWords = new(@"セッション|5\s*時間|session|5[-\s]?hour", RegexOptions.IgnoreCase);

    private static readonly Regex PercentPattern = new(
        @"(?<used>\d{1,3})(?:\.\d+)?\s*[%％]\s*(?:を\s*)?(?:使用|used|of\b)" +
        @"|(?:使用済み|使用率|使用量|used|usage)\s*[:：]?\s*(?<used>\d{1,3})(?:\.\d+)?\s*[%％]" +
        @"|(?<left>\d{1,3})(?:\.\d+)?\s*[%％]\s*(?:残り|remaining|left)" +
        @"|(?:残り|remaining)\s*[:：]?\s*(?<left>\d{1,3})(?:\.\d+)?\s*[%％]" +
        @"|^[^\S\n]*(?<used>\d{1,3})(?:\.\d+)?\s*[%％][^\S\n]*\r?$",
        RegexOptions.IgnoreCase | RegexOptions.Multiline);

    private static readonly Regex DuetPattern = new(
        @"Duet[^\n]{0,80}?(?<sign>US\$|\$|￥|¥)\s?(?<amount>\d[\d,]*(?:\.\d+)?)", RegexOptions.IgnoreCase);

    /// <summary>本文から読む。見出し(週/セッション)の後ろで最初に出てくる割合を使う(Leaves と同じ)。</summary>
    public static UsageSnapshot FromText(string text)
    {
        UsageWindow? session = null, weekly = null;
        var matches = PercentPattern.Matches(text).ToList();
        int previousEnd = 0;
        foreach (var match in matches)
        {
            string heading = text[previousEnd..match.Index];
            previousEnd = match.Index + match.Length;
            int weeklyAt = LastIndex(WeeklyWords, heading);
            int sessionAt = LastIndex(SessionWords, heading);
            if (weeklyAt < 0 && sessionAt < 0)
            {
                continue;
            }
            if (weeklyAt > sessionAt)
            {
                weekly ??= new UsageWindow(MatchPercent(match), null);
            }
            else
            {
                session ??= new UsageWindow(MatchPercent(match), null);
            }
        }

        DuetCredit? duet = null;
        if (DuetPattern.Match(text) is { Success: true } d &&
            decimal.TryParse(d.Groups["amount"].Value.Replace(",", ""), NumberStyles.Number, CultureInfo.InvariantCulture, out decimal amount))
        {
            duet = new DuetCredit(new Money(amount, d.Groups["sign"].Value is "¥" or "￥" ? "JPY" : "USD"), null);
        }

        var sources = new List<string>();
        if (session != null || weekly != null)
        {
            sources.Add("usage-text");
        }
        if (duet != null)
        {
            sources.Add("duet-text");
        }
        return new UsageSnapshot(session, weekly, Array.Empty<(string, UsageWindow)>(), null, null, duet, sources);
    }

    private static int LastIndex(Regex regex, string text)
    {
        var all = regex.Matches(text);
        return all.Count == 0 ? -1 : all[^1].Index;
    }

    private static double MatchPercent(Match match) => match.Groups["used"].Success
        ? int.Parse(match.Groups["used"].Value, CultureInfo.InvariantCulture)
        : Math.Max(0, 100 - int.Parse(match.Groups["left"].Value, CultureInfo.InvariantCulture));
}
