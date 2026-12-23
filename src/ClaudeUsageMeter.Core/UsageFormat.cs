using System.Globalization;

namespace ClaudeUsageMeter.Core;

/// <summary>表示用の文字。画面に出すのはラベルと数値だけ(説明はヘルプへ)。</summary>
public static class UsageFormat
{
    /// <summary>タスクバーとホバーに出す見出し。</summary>
    public static string Label(UsageItem item) => item switch
    {
        UsageItem.Session => "SESSION",
        UsageItem.Weekly => "WEEKLY",
        UsageItem.Duet => "DUET",
        UsageItem.Credit => "CREDIT",
        UsageItem.Extra => "EXTRA",
        _ => item.ToString().ToUpperInvariant(),
    };

    /// <summary>見出しの横に出す数値。読めていなければ "--"。</summary>
    public static string Value(UsageItem item, UsageSnapshot s) => item switch
    {
        UsageItem.Session => Percent(s.Session),
        UsageItem.Weekly => Percent(s.Weekly),
        UsageItem.Duet => s.Duet is { } d ? Money(d.Remaining) : "--",
        UsageItem.Credit => s.Credit is { } c ? Money(c) : "--",
        UsageItem.Extra => s.Extra switch
        {
            { Enabled: false } => "OFF",
            { Remaining: { } r } => Money(r),
            _ => "--",
        },
        _ => "--",
    };

    /// <summary>バーの長さ(0〜1)。割合のない項目は null。</summary>
    public static double? Fraction(UsageItem item, UsageSnapshot s) => item switch
    {
        UsageItem.Session => s.Session is { } w ? Math.Clamp(w.Percent / 100, 0, 1) : null,
        UsageItem.Weekly => s.Weekly is { } w ? Math.Clamp(w.Percent / 100, 0, 1) : null,
        // 残りの割合(多いほど長い)。
        UsageItem.Duet => s.Duet is { Total: { Amount: > 0 } t } d ? (double)Math.Clamp(d.Remaining.Amount / t.Amount, 0, 1) : null,
        UsageItem.Extra => s.Extra is { Enabled: true, Limit: { Amount: > 0 } l, Remaining: { } r } ? (double)Math.Clamp(r.Amount / l.Amount, 0, 1) : null,
        _ => null,
    };

    /// <summary>使いすぎの度合い(色分け用)。0: ふつう、1: 75% 超、2: 90% 超。残りを表す項目は残りが少ないほど高い。</summary>
    public static int Level(UsageItem item, UsageSnapshot s)
    {
        double? used = item switch
        {
            UsageItem.Session => s.Session?.Percent,
            UsageItem.Weekly => s.Weekly?.Percent,
            _ => Fraction(item, s) is { } f ? (1 - f) * 100 : null,
        };
        return used switch
        {
            > 90 => 2,
            > 75 => 1,
            _ => 0,
        };
    }

    /// <summary>ホバーで値の右に出す補足(リセットまでの時間、上限など)。なければ空。</summary>
    public static string Detail(UsageItem item, UsageSnapshot s, DateTimeOffset now) => item switch
    {
        UsageItem.Session => Reset(s.Session?.ResetsAt, now),
        UsageItem.Weekly => Reset(s.Weekly?.ResetsAt, now),
        UsageItem.Duet => DuetDetail(s.Duet, now),
        UsageItem.Extra => s.Extra is { Enabled: true, Limit: { } l, Used: { } u } ? $"{Money(u)} / {Money(l)}" : "",
        _ => "",
    };

    /// <summary>Duet の補足: 枠の額、リセットまでの時間、今日の残り(1 日の上限があるとき)。</summary>
    private static string DuetDetail(DuetCredit? d, DateTimeOffset now)
    {
        if (d == null)
        {
            return "";
        }
        var parts = new List<string>();
        if (d.Total is { } t)
        {
            parts.Add($"/ {Money(t)}");
        }
        if (Reset(d.ResetsAt, now) is { Length: > 0 } reset)
        {
            parts.Add(reset);
        }
        if (d.Daily is { } daily)
        {
            string dailyReset = Reset(d.DailyResetsAt, now);
            parts.Add(dailyReset.Length > 0 ? $"24h {Money(daily)} ({dailyReset})" : $"24h {Money(daily)}");
        }
        return string.Join("  ", parts);
    }

    public static string Percent(UsageWindow? w) => w == null ? "--" : $"{Math.Round(w.Percent).ToString(CultureInfo.InvariantCulture)}%";

    public static string Money(Money m)
    {
        if (IsZeroDecimal(m.Currency))
        {
            return (m.Currency == "JPY" ? "¥" : m.Currency + " ") + m.Amount.ToString("#,0", CultureInfo.InvariantCulture);
        }
        string sign = m.Currency switch
        {
            "USD" => "$",
            "EUR" => "€",
            "GBP" => "£",
            _ => m.Currency + " ",
        };
        return sign + m.Amount.ToString("#,0.00", CultureInfo.InvariantCulture);
    }

    /// <summary>リセットまでの時間("2:14" や "3d 4h")。わからなければ空。</summary>
    public static string Reset(DateTimeOffset? at, DateTimeOffset now)
    {
        if (at is not { } t)
        {
            return "";
        }
        var left = t - now;
        if (left <= TimeSpan.Zero)
        {
            return "0:00";
        }
        return left.TotalHours >= 24
            ? $"{(int)left.TotalDays}d {left.Hours}h"
            : $"{(int)left.TotalHours}:{left.Minutes:D2}";
    }

    /// <summary>補助単位のない通貨(金額をそのまま整数で持つもの)。</summary>
    public static bool IsZeroDecimal(string currency) => currency is "JPY" or "KRW" or "VND" or "CLP" or "ISK";

    /// <summary>数値の幅をそろえるための見本(いちばん長くなりそうな文字)。</summary>
    public static string WidestValue(UsageItem item) => item switch
    {
        UsageItem.Session or UsageItem.Weekly => "100%",
        _ => "$000.00",
    };
}
