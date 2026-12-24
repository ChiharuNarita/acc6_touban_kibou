using System.Text;

namespace acc6_touban_kibou.Allocation;

/// <summary>配分結果の 1 日分。Staff は昼・準夜・深夜の順の氏名、Holiday は祝日の名前（祝日でなければ null）。</summary>
public record AllocationDay(DateOnly Date, string? Holiday, string[] Staff);

/// <summary>
/// 担当者 1 人の回数。Counts は今回の昼・準夜・深夜の回数、PastCounts・PastHoliday は前回・前々回に実際に入った回数の合計。
/// Assumed は、前回・前々回に当番のない期があり、配分ではその期をほかの人の平均とみなして計算したとき true（みなした回数は PastCounts に含めない）。
/// AssumedText は、そのみなした回数（例「前回 7回・前々回 7回」）。記録する前に保存した結果では null で、PastCounts にみなした回数が入っている。
/// Blocked は、期間中に 1 日も入れないシフト（昼・準夜・深夜の順）で、担当シフトにないものと、全部の日が NG のもの。HolidayBlocked は休日（土日祝）に 1 日も入れないとき true。
/// Holiday・PastHoliday は土日祝を合わせた回数。表では「休日」（土日）と「祝日」（土日以外の祝日。振替休日・国民の休日を含む）に分けて出す。
/// Weekend・PastWeekend は Holiday・PastHoliday のうち土日の回数、WeekendBlocked・NationalBlocked は土日・祝日に 1 日も入れないとき true。
/// 分けて記録する前に保存した結果では null（今回の回数はシフト表から数え直し、入れないかどうかは HolidayBlocked で代用する）。
/// </summary>
public record AllocationStaff(string Name, string Shifts, string Limit, int[] Counts, int Holiday, int[] PastCounts, int PastHoliday, bool Assumed,
    bool[]? Blocked = null, bool HolidayBlocked = false, string? AssumedText = null,
    int? Weekend = null, int? PastWeekend = null, bool? WeekendBlocked = null, bool? NationalBlocked = null)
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
    /// <summary>注意：昼シフトに入れるのに 0 回の人がいるとき。昼が担当外・全部の日が NG の人は含めない。なければ null（保存せず、表示のたびに求める）。</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string? Warning
    {
        get
        {
            var names = Staff.Where(s => s.Counts[(int)ShiftType.Day] == 0 && !s.IsBlocked((int)ShiftType.Day)).Select(s => s.Name).ToList();
            return names.Count == 0 ? null : "昼シフトが0回の人がいます: " + string.Join("、", names);
        }
    }
    public required List<string> Notes { get; init; }
    public required List<AllocationDay> Days { get; init; }
    public required List<AllocationStaff> Staff { get; init; }
    /// <summary>氏名 → 表示名（配分したときの Staff.DisplayName。表示名のない人と、記録する前に保存した結果では入っていない）。</summary>
    public Dictionary<string, string>? DisplayNames { get; init; }

    /// <summary>シフト表・CSV に出す名前。表示名があれば表示名、なければ氏名。</summary>
    public string Display(string name) => DisplayNames != null && DisplayNames.TryGetValue(name, out var display) ? display : name;

    private static readonly string[] Weekdays = { "日", "月", "火", "水", "木", "金", "土" };

    public static bool IsWeekend(DateOnly date) => date.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;

    /// <summary>今回の土日の回数（Weekend がない古い結果では、シフト表から数える）。</summary>
    public int WeekendCount(AllocationStaff s) =>
        s.Weekend ?? Days.Where(d => IsWeekend(d.Date)).Sum(d => d.Staff.Count(n => n == s.Name));

    /// <summary>今回の祝日（土日以外）の回数。</summary>
    public int NationalCount(AllocationStaff s) => s.Holiday - WeekendCount(s);

    /// <summary>
    /// 配分アプリの「CSVで保存」と同じ形式。次の期の「前回の結果 CSV」としてそのまま使える（配分アプリでも読めるよう、見出しは「夜」のまま）。担当者は表示名で書く。
    /// </summary>
    public string ToCsv()
    {
        static string Field(string v) => v.Contains(',') || v.Contains('"') ? "\"" + v.Replace("\"", "\"\"") + "\"" : v;

        // 列は深夜・昼・準夜の順（Shifts.TableOrder）。読み込みは見出しの名前で列を探すので、並びが違う古い CSV も読める
        var sb = new StringBuilder("Date,Day," + string.Join(",", Allocation.Shifts.TableOrder.Select(s => s == ShiftType.Night ? "夜" : Allocation.Shifts.Label(s))) + "\r\n");
        foreach (var d in Days)
        {
            var day = Weekdays[(int)d.Date.DayOfWeek] + (d.Holiday != null ? "祝" : "");
            sb.Append($"{d.Date.Year}/{d.Date.Month}/{d.Date.Day},{day},{string.Join(",", Allocation.Shifts.TableOrder.Select(s => d.Staff[(int)s]).Select(n => Field(string.IsNullOrEmpty(n) ? n : Display(n))))}\r\n");
        }
        return sb.ToString();
    }
}
