using acc6_touban_kibou.Services;

namespace acc6_touban_kibou.Models;

/// <summary>
/// 名簿管理で登録した、入れない日の条件。個人条件の「休日なし」（土日祝は入らない）と、曜日別の NG（Staff.WeekdayNg）。
/// </summary>
public class StaffCondition
{
    public bool NoHoliday { get; }
    public WeekdayNg Weekday { get; }
    // 曜日別の NG を最後に変えた日時（今は使っていない。2026-12-22 から、提出した人には条件を足さない）
    public DateTime? WeekdayChangedAt { get; }

    public StaffCondition(string? personalCondition, string? weekdayNg, DateTime? weekdayChangedAt)
    {
        NoHoliday = personalCondition?.Contains("休日なし") == true;
        Weekday = WeekdayNg.Parse(weekdayNg);
        WeekdayChangedAt = weekdayChangedAt;
    }

    public bool IsNg(DateOnly date, string code) => (NoHoliday && DateText.IsHoliday(date)) || Weekday.IsNg(date, code);

    /// <summary>
    /// 条件の日を、start～end の入れない日（unavailable）に足す。シフト希望のカレンダーを開いたときと同じ決まりで、
    /// まだ提出していない人（submittedAt が null）にだけ両方の条件を足す。提出した人には足さない
    /// （管理者が条件を変えたのが提出の前でも後でも、本人が提出した内容を優先する）。
    /// </summary>
    public void AddTo(Dictionary<string, List<DateOnly>> unavailable, IReadOnlyList<string> shifts, DateTime? submittedAt, DateOnly start, DateOnly end)
    {
        if (submittedAt != null) return;
        Weekday.AddTo(unavailable, shifts, start, end);
        if (!NoHoliday) return;
        foreach (var code in shifts)
        {
            if (!unavailable.TryGetValue(code, out var days)) unavailable[code] = days = new List<DateOnly>();
            for (var d = start; d <= end; d = d.AddDays(1))
                if (DateText.IsHoliday(d) && !days.Contains(d)) days.Add(d);
        }
    }

    // 画面の書き方（例「休日なし」「土曜は深夜NG」）
    public List<string> Texts() => (NoHoliday ? new[] { "休日なし" } : Array.Empty<string>()).Concat(Weekday.Texts()).ToList();
}
