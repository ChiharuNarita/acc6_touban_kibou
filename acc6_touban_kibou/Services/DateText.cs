namespace acc6_touban_kibou.Services;

public static class DateText
{
    private static readonly string[] DayNames = { "日", "月", "火", "水", "木", "金", "土" };

    // 例: 2026年11月3日（火）
    public static string Format(DateOnly date) =>
        $"{date.Year}年{date.Month}月{date.Day}日（{DayNames[(int)date.DayOfWeek]}）";

    // 例: 11月3日（火）
    public static string FormatShort(DateOnly date) =>
        $"{date.Month}月{date.Day}日（{DayNames[(int)date.DayOfWeek]}）";

    // 例: 2026/11/3（火）
    public static string FormatSlash(DateOnly date) =>
        $"{date.Year}/{date.Month}/{date.Day}（{DayNames[(int)date.DayOfWeek]}）";

    // 例: 11/3（火）
    public static string FormatMonthDay(DateOnly date) =>
        $"{date.Month}/{date.Day}（{DayNames[(int)date.DayOfWeek]}）";

    // 例: 2026年11月3日（火） 17:00（提出締切）
    public static string FormatDateTime(DateTime dt) => $"{Format(DateOnly.FromDateTime(dt))} {dt:H:mm}";

    // 例: 11/3（火） 17:00
    public static string FormatMonthDayTime(DateTime dt) => $"{FormatMonthDay(DateOnly.FromDateTime(dt))} {dt:H:mm}";

    public static string Iso(DateOnly date) => date.ToString("yyyy-MM-dd");

    // 休日（土曜・日曜・祝日）。シフト希望の画面の「休日なし」でグレーにする日
    public static bool IsHoliday(DateOnly date) =>
        date.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday || JapaneseHolidays.GetName(date) != null;

    // 日本時間の今（サーバーのタイムゾーン設定によらず、提出締切の判定は日本時間で行う）
    public static DateTime JapanNow() =>
        TimeZoneInfo.ConvertTimeBySystemTimeZoneId(DateTime.UtcNow, "Asia/Tokyo");

    public static DateOnly? ParseIso(string? text) =>
        DateOnly.TryParseExact(text, "yyyy-MM-dd", out var date) ? date : null;

    // <input type="time"> の値（HH:mm）
    public static TimeOnly? ParseTime(string? text) =>
        TimeOnly.TryParseExact(text, "HH:mm", out var time) ? time : null;

    // 入れるシフトの画面の書き方（例: 昼・準夜・深夜）
    public static string PatternText(IEnumerable<string>? shifts) => Models.ShiftCodes.Text(shifts);
}
