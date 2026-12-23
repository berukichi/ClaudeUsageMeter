using ClaudeUsageMeter.Services;

namespace ClaudeUsageMeter.Taskbar;

/// <summary>タスクバーの長い方向の範囲(物理px、画面座標)。</summary>
public readonly record struct Span(int Start, int End)
{
    public int Length => End - Start;
}

/// <summary>
/// タスクバーの中の並び。長い方向だけを1次元で表す(横置きなら左→右、縦置きなら上→下)。
/// </summary>
/// <param name="Bar">タスクバー全体。</param>
/// <param name="Icons">スタートボタンから、いちばん端のアプリのボタンまで。</param>
/// <param name="Others">同じ作者のほかのアプリ(QuickSlot・TrayAudioMixer)の表示。ここには重ねない。</param>
/// <param name="LeadingEnd">アイコンより手前にあるもの(ウィジェットなど)の終わり。なければ Bar.Start。</param>
/// <param name="TrailingStart">アイコンより後ろにあるもの(通知領域など)の始まり。なければ Bar.End。</param>
public sealed record TaskbarLine(Span Bar, Span Icons, IReadOnlyList<Span> Others, int LeadingEnd, int TrailingStart);

/// <summary>ランチャーを置く範囲。Cells は並べるマスの数で、Overflow なら最後の1マスを「その他」に使う。</summary>
public readonly record struct Placement(Span Span, int Cells, bool Overflow);

public static class TaskbarPlacement
{
    private enum Anchor { Start, End, Center }

    /// <summary>置く場所を決める。1マスも置けなければ null。</summary>
    /// <param name="gap">標準のアイコンや通知領域、ほかのアプリの表示との間にあけるすき間。</param>
    /// <param name="spacing">マスとマスの間。</param>
    /// <param name="extra">マスのほかに並べるものの長さ。</param>
    public static Placement? Compute(TaskbarLine line, TaskbarSide side, int items, int cell, int gap, int padding, int spacing = 0, int extra = 0)
    {
        if (items <= 0 || cell <= 0)
        {
            return null;
        }
        var before = new Span(line.LeadingEnd, line.Icons.Start);
        var after = new Span(line.Icons.End, line.TrailingStart);

        // 置きたい範囲と、その中のどちらに寄せるか(先に挙げたほうから順に試す)。
        var tries = new List<(Span Zone, Anchor Anchor)>();
        if (IsStartAligned(line))
        {
            // 左揃え: アイコンの手前には置けないので、すべてアイコンの後ろ。
            tries.Add((after, side switch
            {
                TaskbarSide.FarRight => Anchor.End,
                TaskbarSide.Center => Anchor.Center,
                _ => Anchor.Start,
            }));
        }
        else
        {
            switch (side)
            {
                case TaskbarSide.FarLeft:
                    tries.Add((before, Anchor.Start));
                    tries.Add((after, Anchor.Start));
                    break;
                case TaskbarSide.Left:
                    tries.Add((before, Anchor.End));
                    tries.Add((after, Anchor.Start));
                    break;
                case TaskbarSide.FarRight:
                    tries.Add((after, Anchor.End));
                    tries.Add((before, Anchor.End));
                    break;
                case TaskbarSide.Center:
                    tries.Add((after, Anchor.Center));
                    tries.Add((before, Anchor.Center));
                    break;
                default:
                    tries.Add((after, Anchor.Start));
                    tries.Add((before, Anchor.End));
                    break;
            }
        }

        int center = line.Bar.Start + line.Bar.Length / 2;
        foreach (var (zone, anchor) in tries)
        {
            var pieces = Free(zone, line.Others, gap);
            pieces = anchor switch
            {
                Anchor.Start => pieces.OrderBy(p => p.Start).ToList(),
                Anchor.End => pieces.OrderByDescending(p => p.End).ToList(),
                _ => pieces.OrderBy(p => Distance(p, center)).ToList(),
            };
            foreach (var piece in pieces)
            {
                int fit = (piece.Length - padding * 2 - extra + spacing) / (cell + spacing);
                if (fit <= 0)
                {
                    continue;
                }
                int cells = Math.Min(items, fit);
                int length = cells * (cell + spacing) - spacing + padding * 2 + extra;
                int first = piece.Start, last = piece.End - length;
                int start = anchor switch
                {
                    Anchor.Start => first,
                    Anchor.End => last,
                    // タスクバーの真ん中。アイコンなどに重なるときは、重ならないところまでずらす。
                    _ => Math.Clamp(center - length / 2, first, last),
                };
                return new Placement(new Span(start, start + length), cells, items > fit);
            }
        }
        return null;
    }

    /// <summary>zone から、ほかのアプリの表示(とその前後のすき間)を除いた空き。zone の両端にもすき間をあける。</summary>
    public static List<Span> Free(Span zone, IReadOnlyList<Span> others, int gap)
    {
        var result = new List<Span>();
        int cursor = zone.Start + gap;
        foreach (var o in others.Where(o => o.End > zone.Start && o.Start < zone.End).OrderBy(o => o.Start))
        {
            int end = o.Start - gap;
            if (end > cursor)
            {
                result.Add(new Span(cursor, end));
            }
            cursor = Math.Max(cursor, o.End + gap);
        }
        int last = zone.End - gap;
        if (last > cursor)
        {
            result.Add(new Span(cursor, last));
        }
        return result;
    }

    private static int Distance(Span span, int point) =>
        point < span.Start ? span.Start - point : point > span.End ? point - span.End : 0;

    /// <summary>
    /// 標準のアイコンが左揃え(縦置きなら上揃え)か。中央揃えなら、アイコンの手前と後ろにほぼ同じ空きができる。
    /// アイコンが増えて中央揃えでも端まで届いているときは、手前に置く場所がないので左揃えと同じに扱う。
    /// </summary>
    public static bool IsStartAligned(TaskbarLine line)
    {
        int before = line.Icons.Start - line.LeadingEnd;
        return before < line.Bar.Length / 20;
    }
}
