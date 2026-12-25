using ClaudeUsageMeter.Core;
using Xunit;

public class UsageParserTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 23, 12, 0, 0, TimeSpan.Zero);

    // Leaves で読めている形(five_hour / seven_day)に、extra_usage を足したもの。値は作りもの。
    private const string UsageJson = """
        {"five_hour":{"utilization":23.0,"resets_at":"2026-12-23T14:30:00+00:00"},
         "seven_day":{"utilization":41.4,"resets_at":"2026-12-27T03:00:00+00:00"},
         "seven_day_opus":null,
         "seven_day_sonnet":{"utilization":12.0,"resets_at":null},
         "extra_usage":{"is_enabled":true,"monthly_limit":5000,"used_credits":1234,"utilization":24.68}}
        """;

    [Fact]
    public void ReadsSessionWeeklyAndExtra()
    {
        var s = UsageParser.FromResponses(new[] { ("/api/organizations/x/usage", UsageJson) });
        Assert.Equal("23%", UsageFormat.Value(UsageItem.Session, s));
        Assert.Equal("41%", UsageFormat.Value(UsageItem.Weekly, s));
        Assert.Equal("2:30", UsageFormat.Detail(UsageItem.Session, s, Now));
        Assert.Equal("3d 15h", UsageFormat.Detail(UsageItem.Weekly, s, Now));
        Assert.Single(s.ModelWeekly);
        Assert.Equal("$37.66", UsageFormat.Value(UsageItem.Extra, s));
        Assert.Equal("$12.34 / $50.00", UsageFormat.Detail(UsageItem.Extra, s, Now));
        Assert.Equal("--", UsageFormat.Value(UsageItem.Duet, s));
    }

    [Fact]
    public void ExtraUsageOff()
    {
        var s = UsageParser.FromResponses(new[] { ("/usage", """{"five_hour":{"utilization":1},"extra_usage":{"is_enabled":false}}""") });
        Assert.Equal("OFF", UsageFormat.Value(UsageItem.Extra, s));
    }

    [Fact]
    public void FindsDuetCreditAnywhere()
    {
        var s = UsageParser.FromResponses(new[]
        {
            ("/api/organizations/x/usage", UsageJson),
            ("/api/organizations/x/something", """{"promotions":[{"duet_credit":{"remaining":31250,"total":50000,"currency":"usd"}}]}"""),
        });
        Assert.Equal("$312.50", UsageFormat.Value(UsageItem.Duet, s));
        Assert.Equal("/ $500.00", UsageFormat.Detail(UsageItem.Duet, s, Now));
        Assert.Equal(0.625, UsageFormat.Fraction(UsageItem.Duet, s)!.Value, 3);
    }

    [Fact]
    public void ReadsPrepaidCredit()
    {
        var s = UsageParser.FromResponses(new[] { ("/api/organizations/x/prepaid/credits", """{"amount":2050,"currency":"USD"}""") });
        Assert.Equal("$20.50", UsageFormat.Value(UsageItem.Credit, s));
    }

    [Fact]
    public void FallsBackToText()
    {
        var s = UsageParser.FromText("現在のセッション\n11%\n今週\n15%\nClaude Duet クレジット 残り $312.50");
        Assert.Equal("11%", UsageFormat.Value(UsageItem.Session, s));
        Assert.Equal("15%", UsageFormat.Value(UsageItem.Weekly, s));
        Assert.Equal("$312.50", UsageFormat.Value(UsageItem.Duet, s));
    }

    [Fact]
    public void KeysHaveNoValues()
    {
        string keys = UsageParser.DescribeKeys(UsageJson);
        Assert.Contains("extra_usage.used_credits", keys);
        Assert.DoesNotContain("1234", keys);
    }

    [Fact]
    public void JsonWinsOverText()
    {
        var json = UsageParser.FromResponses(new[] { ("/usage", UsageJson) });
        var merged = json.Merge(UsageParser.FromText("セッション 99%"));
        Assert.Equal("23%", UsageFormat.Value(UsageItem.Session, merged));
    }

    // 2026-12-23 に実際のデータで確かめた項目名(maple_sundial)の形。値は作りもの。
    private const string UsageWithDuet = """
        {"five_hour":{"utilization":17.0,"resets_at":"2026-12-23T14:30:00+00:00","limit_dollars":null},
         "seven_day":{"utilization":97.0,"resets_at":"2026-12-27T03:00:00+00:00"},
         "maple_sundial":{"utilization":37.5,"resets_at":"2026-12-28T00:00:00+00:00","limit_dollars":500,"used_dollars":187.5,
           "remaining_dollars":312.5,"state":"active","daily_limit_dollars":75,"daily_remaining_dollars":40.25,
           "daily_resets_at":"2026-12-23T20:00:00+00:00","total_limit_dollars":null},
         "promo_credits":null}
        """;

    [Fact]
    public void ReadsDuetFromMapleSundial()
    {
        var s = UsageParser.FromResponses(new[] { ("/api/organizations/{id}/usage", UsageWithDuet) });
        Assert.Equal("$312.50", UsageFormat.Value(UsageItem.Duet, s));
        Assert.Equal("/ $500.00  4d 12h  24h $40.25 (8:00)", UsageFormat.Detail(UsageItem.Duet, s, Now));
        Assert.Equal(0.625, UsageFormat.Fraction(UsageItem.Duet, s)!.Value, 3);
    }

    [Fact]
    public void ReadsDuetFromSameShapeUnderAnotherName()
    {
        string renamed = UsageWithDuet.Replace("maple_sundial", "new_codename");
        var s = UsageParser.FromResponses(new[] { ("/usage", renamed) });
        Assert.Equal("$312.50", UsageFormat.Value(UsageItem.Duet, s));
    }

    [Fact]
    public void PrepaidAmountIsInCents()
    {
        var s = UsageParser.FromResponses(new[]
        {
            ("/api/organizations/{id}/prepaid/bundles", """{"bundles":[],"currency":"USD"}"""),
            ("/api/organizations/{id}/prepaid/credits", """{"amount":3863,"currency":"USD","balance":{"money":{}}}"""),
        });
        Assert.Equal("$38.63", UsageFormat.Value(UsageItem.Credit, s));
    }

    [Fact]
    public void CoversComparesOnlyWhichItemsWereRead()
    {
        var usage = UsageParser.FromResponses(new[] { ("/usage", UsageJson) });
        var credit = UsageParser.FromResponses(new[] { ("/prepaid/credits", """{"amount":2050}""") });
        var both = usage.Merge(credit);
        Assert.False(usage.Covers(both)); // クレジットがまだ届いていない
        Assert.False(credit.Covers(both));
        Assert.True(both.Covers(both));
        Assert.True(both.Covers(usage)); // 項目が増えるのはかまわない
        Assert.False(UsageSnapshot.Empty.Covers(usage));
        var later = UsageParser.FromResponses(new[] { ("/usage", UsageJson.Replace("23", "57")), ("/prepaid/credits", """{"amount":1}""") });
        Assert.True(later.Covers(both)); // 値は比べない
    }
}
