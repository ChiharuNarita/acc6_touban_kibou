using System.Text;

namespace acc6_touban_kibou.Allocation;

/// <summary>配分結果の 1 日分。Staff は昼・準夜・深夜の順の氏名、Holiday は祝日の名前（祝日でなければ null）。</summary>
public record AllocationDay(DateOnly Date, string? Holiday, string[] Staff);

/// <summary>
/// 担当者 1 人の回数。Counts は今回の昼・準夜・深夜の回数、PastCounts・PastHoliday は前回・前々回の合計。
/// Assumed は、当番のない期をほかの人の平均とみなした値が PastCounts に入っているとき true。
/// Blocked は、期間中に 1 日も入れないシフト（昼・準夜・深夜の順）で、担当シフトにないものと、全部の日が NG のもの。HolidayBlocked は休日に 1 日も入れないとき true。
/// </summary>
public record AllocationStaff(string Name, string Shifts, string Limit, int[] Counts, int Holiday, int[] PastCounts, int PastHoliday, bool Assumed,
    bool[]? Blocked = null, bool HolidayBlocked = false)
{
    // Blocked を記録する前に保存した結果では、入れるシフトの書き方（例「昼・深夜」「昼のみ」）から判断する
    public bool IsBlocked(int shift) => Blocked != null ? Blocked[shift]
        : !Shifts.Replace("のみ", "").Split('・').Contains(Allocation.Shifts.Label((ShiftType)shift));

    public int Total => Counts.Sum();
    public int PastTotal => PastCounts.Sum();
}

/// <summary>「配分する」で作ったシフト表。1 つの運転期につき最後の 1 つだけを AllocationStore が保存する。</summary>
public class AllocationResult
{
    public required int Year { get; init; }
    public required int No { get; init; }
    public required DateOnly Start { get; init; }
    public required DateOnly End { get; init; }
    public required int GapDays { get; init; }
    public required DateTime CreatedAt { get; init; }
    public string? CreatedBy { get; init; }
    /// <summary>前回・前々回の結果 CSV を使ったとき true（回数を「今回 (累計)」で表示する）。</summary>
    public required bool HasHistory { get; init; }
    /// <summary>注意（昼シフトが 0 回の人がいるなど）。なければ null。</summary>
    public string? Warning { get; init; }
    public required List<string> Notes { get; init; }
    public required List<AllocationDay> Days { get; init; }
    public required List<AllocationStaff> Staff { get; init; }

    private static readonly string[] Weekdays = { "日", "月", "火", "水", "木", "金", "土" };

    /// <summary>
    /// 配分アプリの「CSVで保存」と同じ形式。次の期の「前回の結果 CSV」としてそのまま使える（配分アプリでも読めるよう、見出しは「夜」のまま）。
    /// </summary>
    public string ToCsv()
    {
        static string Field(string v) => v.Contains(',') || v.Contains('"') ? "\"" + v.Replace("\"", "\"\"") + "\"" : v;

        var sb = new StringBuilder("Date,Day,昼,準夜,夜\r\n");
        foreach (var d in Days)
        {
            var day = Weekdays[(int)d.Date.DayOfWeek] + (d.Holiday != null ? "祝" : "");
            sb.Append($"{d.Date.Year}/{d.Date.Month}/{d.Date.Day},{day},{string.Join(",", d.Staff.Select(Field))}\r\n");
        }
        return sb.ToString();
    }
}
