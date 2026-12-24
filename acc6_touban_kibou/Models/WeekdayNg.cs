using acc6_touban_kibou.Services;

namespace acc6_touban_kibou.Models;

/// <summary>
/// 毎週決まって入れない曜日とシフト（Staff.WeekdayNg）。DB には「平C,土ABC」のように、曜日などの 1 文字と入れないシフトの記号で書く。
/// 曜日のほかに、平＝平日（土日祝以外）、休＝土日（土曜・日曜。2026-12-22 までは土日祝だった）、祝＝祝日（振替休日・国民の休日を含む。曜日によらない） も使える。1 つの日に複数の条件が当てはまるときは、どれかで NG なら NG。
/// </summary>
public class WeekdayNg
{
    // DB の 1 文字・画面の名前・当てはまる日。この順に並べて保存・表示する（プルダウンも同じ順）
    public static readonly IReadOnlyList<(char Key, string Label, Func<DateOnly, bool> Matches)> Days = new (char, string, Func<DateOnly, bool>)[]
    {
        ('平', "平日", d => !DateText.IsHoliday(d)),
        ('休', "土曜・日曜", d => StaffCondition.IsWeekend(d)),
        ('祝', "祝日", d => StaffCondition.IsNational(d)),
        ('月', "月曜", d => d.DayOfWeek == DayOfWeek.Monday),
        ('火', "火曜", d => d.DayOfWeek == DayOfWeek.Tuesday),
        ('水', "水曜", d => d.DayOfWeek == DayOfWeek.Wednesday),
        ('木', "木曜", d => d.DayOfWeek == DayOfWeek.Thursday),
        ('金', "金曜", d => d.DayOfWeek == DayOfWeek.Friday),
        ('土', "土曜", d => d.DayOfWeek == DayOfWeek.Saturday),
        ('日', "日曜", d => d.DayOfWeek == DayOfWeek.Sunday)
    };

    private readonly Dictionary<char, List<string>> _ng = new();

    public bool IsEmpty => _ng.Count == 0;

    public bool IsNg(DateOnly date, string code) =>
        Days.Any(d => _ng.TryGetValue(d.Key, out var codes) && codes.Contains(code) && d.Matches(date));

    /// <summary>start～end のうち条件に当てはまる日を、shifts の入れない日（unavailable）に足す。すでにある日はそのまま。</summary>
    public void AddTo(Dictionary<string, List<DateOnly>> unavailable, IEnumerable<string> shifts, DateOnly start, DateOnly end)
    {
        foreach (var code in shifts)
        {
            if (!unavailable.TryGetValue(code, out var days)) unavailable[code] = days = new List<DateOnly>();
            for (var d = start; d <= end; d = d.AddDays(1))
                if (IsNg(d, code) && !days.Contains(d)) days.Add(d);
        }
    }

    /// <summary>DB・入力欄の文字を読む。形の違うものや、同じ曜日が 2 回あるときは false（読めた分だけ入る）。</summary>
    public static bool TryParse(string? text, out WeekdayNg result)
    {
        result = new WeekdayNg();
        var ok = true;
        foreach (var token in (text ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var codes = token[1..].Select(c => c.ToString()).ToList();
            if (!Days.Any(d => d.Key == token[0]) || codes.Count == 0 || codes.Except(ShiftCodes.All).Any()
                || !result._ng.TryAdd(token[0], ShiftCodes.Normalize(codes))) ok = false;
        }
        return ok;
    }

    public static WeekdayNg Parse(string? text)
    {
        TryParse(text, out var result);
        return result;
    }

    // DB の書き方（例「平C,土ABC」）。登録がなければ null
    public string? Format() => IsEmpty ? null
        : string.Join(",", Days.Where(d => _ng.ContainsKey(d.Key)).Select(d => d.Key + string.Concat(_ng[d.Key])));

    // 画面の書き方（例「平日は深夜NG」「土曜は終日NG」）
    public List<string> Texts() => Days.Where(d => _ng.ContainsKey(d.Key))
        .Select(d => $"{d.Label}は{(_ng[d.Key].Count == ShiftCodes.All.Count ? "終日" : ShiftCodes.Text(_ng[d.Key]))}NG").ToList();
}
