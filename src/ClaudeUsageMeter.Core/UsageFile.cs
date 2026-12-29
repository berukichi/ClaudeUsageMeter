using System.Text.Json.Nodes;

namespace ClaudeUsageMeter.Core;

/// <summary>
/// 読み取った値を、同じパソコンのほかの自作アプリが読める形にする。
/// 読めなかった項目は書かない。時刻は ISO 8601。
/// </summary>
public static class UsageFile
{
    public const string Name = "usage.json";

    public static string ToJson(UsageSnapshot usage, DateTimeOffset at)
    {
        var root = new JsonObject { ["updatedAt"] = at.ToString("o") };
        void Window(string name, UsageWindow? window)
        {
            if (window != null)
            {
                root[name] = new JsonObject { ["percent"] = window.Percent, ["resetsAt"] = window.ResetsAt?.ToString("o") };
            }
        }
        void Left(string name, Money? left, Money? total = null, DateTimeOffset? resetsAt = null)
        {
            if (left is { } money)
            {
                root[name] = new JsonObject { ["remaining"] = money.Amount, ["currency"] = money.Currency, ["total"] = total?.Amount, ["resetsAt"] = resetsAt?.ToString("o") };
            }
        }
        Window("session", usage.Session);
        Window("weekly", usage.Weekly);
        Left("duet", usage.Duet?.Remaining, usage.Duet?.Total, usage.Duet?.ResetsAt);
        Left("duetDaily", usage.Duet?.Daily, null, usage.Duet?.DailyResetsAt);
        Left("credit", usage.Credit);
        Left("extra", usage.Extra is { Enabled: true } extra ? extra.Remaining : null, usage.Extra?.Limit);
        return root.ToJsonString();
    }
}
