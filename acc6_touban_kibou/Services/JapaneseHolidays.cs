using System.Collections.Concurrent;

namespace acc6_touban_kibou.Services;

/// <summary>
/// 日本の祝日（国民の祝日・振替休日・国民の休日）。現行の祝日法（2020 年以降）に基づいて計算する。
/// 春分・秋分の日は 2099 年まで有効な近似式。年末年始（12/29～1/3）は祝日ではないので含まない。
/// </summary>
public static class JapaneseHolidays
{
    private static readonly ConcurrentDictionary<int, Dictionary<DateOnly, string>> Cache = new();

    public static string? GetName(DateOnly date) =>
        Cache.GetOrAdd(date.Year, Build).TryGetValue(date, out var name) ? name : null;

    private static Dictionary<DateOnly, string> Build(int year)
    {
        var holidays = new Dictionary<DateOnly, string>
        {
            [new DateOnly(year, 1, 1)] = "元日",
            [NthMonday(year, 1, 2)] = "成人の日",
            [new DateOnly(year, 2, 11)] = "建国記念の日",
            [new DateOnly(year, 2, 23)] = "天皇誕生日",
            [new DateOnly(year, 3, EquinoxDay(year, 20.8431))] = "春分の日",
            [new DateOnly(year, 4, 29)] = "昭和の日",
            [new DateOnly(year, 5, 3)] = "憲法記念日",
            [new DateOnly(year, 5, 4)] = "みどりの日",
            [new DateOnly(year, 5, 5)] = "こどもの日",
            [NthMonday(year, 7, 3)] = "海の日",
            [new DateOnly(year, 8, 11)] = "山の日",
            [NthMonday(year, 9, 3)] = "敬老の日",
            [new DateOnly(year, 9, EquinoxDay(year, 23.2488))] = "秋分の日",
            [NthMonday(year, 10, 2)] = "スポーツの日",
            [new DateOnly(year, 11, 3)] = "文化の日",
            [new DateOnly(year, 11, 23)] = "勤労感謝の日"
        };

        // 国民の休日：前日と翌日が祝日に挟まれた平日（例：敬老の日と秋分の日の間）
        foreach (var date in holidays.Keys.ToList())
        {
            var between = date.AddDays(1);
            if (holidays.ContainsKey(date.AddDays(2)) && !holidays.ContainsKey(between) && between.DayOfWeek != DayOfWeek.Sunday)
                holidays[between] = "国民の休日";
        }

        // 振替休日：祝日が日曜なら、その後の最初の祝日でない日
        foreach (var date in holidays.Keys.Where(d => d.DayOfWeek == DayOfWeek.Sunday).ToList())
        {
            var substitute = date.AddDays(1);
            while (holidays.ContainsKey(substitute)) substitute = substitute.AddDays(1);
            holidays[substitute] = "振替休日";
        }

        return holidays;
    }

    private static DateOnly NthMonday(int year, int month, int n)
    {
        var first = new DateOnly(year, month, 1);
        var offset = ((int)DayOfWeek.Monday - (int)first.DayOfWeek + 7) % 7;
        return first.AddDays(offset + 7 * (n - 1));
    }

    private static int EquinoxDay(int year, double baseDay) =>
        (int)Math.Floor(baseDay + 0.242194 * (year - 1980) - Math.Floor((year - 1980) / 4.0));
}
