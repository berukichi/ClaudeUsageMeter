using System.Text.Json;
using ClaudeUsageMeter.Core;
using Xunit;

namespace ClaudeUsageMeter.Tests;

public class UsageFileTests
{
    [Fact]
    public void 読めた項目だけを書く()
    {
        var at = new DateTimeOffset(2026, 12, 28, 0, 10, 0, TimeSpan.FromHours(9));
        var usage = UsageSnapshot.Empty with
        {
            Session = new UsageWindow(81.5, at.AddHours(2)),
            Duet = new DuetCredit(new Money(420.5m, "USD"), new Money(500, "USD"), at.AddDays(3), new Money(60, "USD"), at.AddHours(5)),
            Credit = new Money(4.62m, "USD"),
            Extra = new ExtraUsage(false, null, null),
        };
        using var document = JsonDocument.Parse(UsageFile.ToJson(usage, at));
        var root = document.RootElement;
        Assert.Equal(at, root.GetProperty("updatedAt").GetDateTimeOffset());
        Assert.Equal(81.5, root.GetProperty("session").GetProperty("percent").GetDouble());
        Assert.Equal(at.AddHours(2), root.GetProperty("session").GetProperty("resetsAt").GetDateTimeOffset());
        Assert.Equal(500, root.GetProperty("duet").GetProperty("total").GetDecimal());
        Assert.Equal(60, root.GetProperty("duetDaily").GetProperty("remaining").GetDecimal());
        Assert.Equal(4.62m, root.GetProperty("credit").GetProperty("remaining").GetDecimal());
        Assert.False(root.TryGetProperty("weekly", out _));
        Assert.False(root.TryGetProperty("extra", out _));
    }
}
