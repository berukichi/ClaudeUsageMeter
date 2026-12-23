using ClaudeUsageMeter.Core;
using ClaudeUsageMeter.Services;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ClaudeUsageMeter.Taskbar;

/// <summary>ホバーで出す、すべての項目の一覧(見出し・値・リセットまでの時間や上限)。説明の文は出さない。</summary>
internal static class UsageTip
{
    public static UIElement Build(UsageReader reader)
    {
        var s = reader.Latest;
        var now = DateTimeOffset.Now;
        var grid = new Grid { ColumnSpacing = 14, RowSpacing = 3 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        void Row(string label, string value, string detail)
        {
            int row = grid.RowDefinitions.Count;
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Add(new TextBlock { Text = label, FontSize = 11, Opacity = 0.7, VerticalAlignment = VerticalAlignment.Center }, row, 0);
            Add(new TextBlock { Text = value, FontSize = 13, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Right }, row, 1);
            Add(new TextBlock { Text = detail, FontSize = 11, Opacity = 0.7, VerticalAlignment = VerticalAlignment.Center }, row, 2);
        }
        void Add(FrameworkElement element, int row, int column)
        {
            Grid.SetRow(element, row);
            Grid.SetColumn(element, column);
            grid.Children.Add(element);
        }

        foreach (var item in Enum.GetValues<UsageItem>())
        {
            Row(UsageFormat.Label(item), UsageFormat.Value(item, s), UsageFormat.Detail(item, s, now));
            if (item == UsageItem.Weekly)
            {
                // モデルごとの週の枠(Sonnet など)。プランにあるものだけ。
                foreach (var (name, window) in s.ModelWeekly)
                {
                    Row("  " + name.Replace('_', ' ').ToUpperInvariant(), UsageFormat.Percent(window), UsageFormat.Reset(window.ResetsAt, now));
                }
            }
        }

        string status = reader.State switch
        {
            ReadState.NeedsLogin => Loc.T("要ログイン", "Sign-in needed"),
            ReadState.Failed => Loc.T("読み取り失敗", "Read failed"),
            ReadState.Reading => Loc.T("更新中", "Updating"),
            _ => "",
        };
        string updated = reader.UpdatedAt is { } at ? at.ToLocalTime().ToString("HH:mm") : "--:--";
        var footer = new TextBlock
        {
            Text = status.Length > 0 ? $"{updated}  {status}" : updated,
            FontSize = 11,
            Opacity = 0.6,
            Margin = new Thickness(0, 6, 0, 0),
        };
        return new StackPanel { Children = { new TextBlock { Text = AppInfo.Name, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 6) }, grid, footer } };
    }
}
