namespace acc6_touban_kibou.Models;

/// <summary>
/// カレンダー1か月分。Weeks は日曜始まりの週ごとの7マスで、その月以外のマスは null。
/// </summary>
public class CalendarMonth
{
    public required int Year { get; init; }
    public required int Month { get; init; }
    public required List<DateOnly?[]> Weeks { get; init; }

    // start の月から end の月まで、1か月ずつ作る（月をまたぐ場合は上下に並べて表示する）。
    // 同じ週の期間外の日はマスだけ表示し、ボタンは出さない（ビュー側で判定）
    public static List<CalendarMonth> Build(DateOnly start, DateOnly end)
    {
        var months = new List<CalendarMonth>();
        for (var first = new DateOnly(start.Year, start.Month, 1); first <= end; first = first.AddMonths(1))
        {
            var weeks = new List<DateOnly?[]>();
            var week = new DateOnly?[7];
            var daysInMonth = DateTime.DaysInMonth(first.Year, first.Month);
            for (var day = 1; day <= daysInMonth; day++)
            {
                var date = new DateOnly(first.Year, first.Month, day);
                var col = (int)date.DayOfWeek;
                week[col] = date;
                if (col == 6 || day == daysInMonth)
                {
                    // 受付期間の日を1日も含まない週は表示しない
                    if (week.Any(d => d >= start && d <= end)) weeks.Add(week);
                    week = new DateOnly?[7];
                }
            }
            months.Add(new CalendarMonth { Year = first.Year, Month = first.Month, Weeks = weeks });
        }
        return months;
    }
}
