using acc6_touban_kibou.Services;

namespace acc6_touban_kibou.Models;

/// <summary>
/// 名簿管理で登録した、入れない日の条件。個人条件の「土日なし」（土曜・日曜は入らない）・「祝日なし」（祝日は入らない。振替休日・国民の休日を含む）と、
/// 曜日別の NG（Staff.WeekdayNg）。
/// 2026-12-22 までの「休日なし」（土日祝は入らない）は、「土日なし」と「祝日なし」の両方として読む。
/// </summary>
public class StaffCondition
{
    public const string Senior = "シニア";
    public const string NoWeekendText = "土日なし";
    public const string NoNationalText = "祝日なし";
    // 分ける前の書き方（土日なし＋祝日なし と同じ）
    private const string LegacyNoHoliday = "休日なし";

    public bool NoWeekend { get; }
    public bool NoNational { get; }
    public WeekdayNg Weekday { get; }
    // 曜日別の NG を最後に変えた日時（今は使っていない。2026-12-22 から、提出した人には条件を足さない）
    public DateTime? WeekdayChangedAt { get; }

    public StaffCondition(string? personalCondition, string? weekdayNg, DateTime? weekdayChangedAt)
    {
        NoWeekend = HasNoWeekend(personalCondition);
        NoNational = HasNoNational(personalCondition);
        Weekday = WeekdayNg.Parse(weekdayNg);
        WeekdayChangedAt = weekdayChangedAt;
    }

    public static bool HasNoWeekend(string? personalCondition) =>
        personalCondition?.Contains(NoWeekendText) == true || personalCondition?.Contains(LegacyNoHoliday) == true;

    public static bool HasNoNational(string? personalCondition) =>
        personalCondition?.Contains(NoNationalText) == true || personalCondition?.Contains(LegacyNoHoliday) == true;

    public static bool IsWeekend(DateOnly date) => date.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;

    public static bool IsNational(DateOnly date) => JapaneseHolidays.GetName(date) != null;

    /// <summary>「土日なし」「祝日なし」で入れない日か（シフトによらない）。</summary>
    public static bool IsDayOff(DateOnly date, bool noWeekend, bool noNational) =>
        (noWeekend && IsWeekend(date)) || (noNational && IsNational(date));

    public bool IsDayOff(DateOnly date) => IsDayOff(date, NoWeekend, NoNational);

    public bool IsNg(DateOnly date, string code) => IsDayOff(date) || Weekday.IsNg(date, code);

    /// <summary>
    /// 条件の日を、start～end の入れない日（unavailable）に足す。シフト希望のカレンダーを開いたときと同じ決まりで、
    /// まだ提出していない人（submittedAt が null）にだけ条件を足す。提出した人には足さない
    /// （管理者が条件を変えたのが提出の前でも後でも、本人が提出した内容を優先する）。
    /// </summary>
    public void AddTo(Dictionary<string, List<DateOnly>> unavailable, IReadOnlyList<string> shifts, DateTime? submittedAt, DateOnly start, DateOnly end)
    {
        if (submittedAt != null) return;
        Weekday.AddTo(unavailable, shifts, start, end);
        if (!NoWeekend && !NoNational) return;
        foreach (var code in shifts)
        {
            if (!unavailable.TryGetValue(code, out var days)) unavailable[code] = days = new List<DateOnly>();
            for (var d = start; d <= end; d = d.AddDays(1))
                if (IsDayOff(d) && !days.Contains(d)) days.Add(d);
        }
    }

    // 画面の書き方（例「土日なし」「祝日なし」「土曜は深夜NG」）
    public List<string> Texts() => new[] { (NoWeekend, NoWeekendText), (NoNational, NoNationalText) }
        .Where(t => t.Item1).Select(t => t.Item2).Concat(Weekday.Texts()).ToList();
}
