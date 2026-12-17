namespace acc6_touban_kibou.Models;

/// <summary>
/// 毎週決まって入れない曜日とシフト（Staff.WeekdayNg）。DB には「土C,日ABC」のように、曜日 1 文字と入れないシフトの記号で書く。
/// </summary>
public class WeekdayNg
{
    // 並びは月曜から
    private static readonly (char Name, DayOfWeek Day)[] Days =
    {
        ('月', DayOfWeek.Monday), ('火', DayOfWeek.Tuesday), ('水', DayOfWeek.Wednesday), ('木', DayOfWeek.Thursday),
        ('金', DayOfWeek.Friday), ('土', DayOfWeek.Saturday), ('日', DayOfWeek.Sunday)
    };

    private readonly Dictionary<DayOfWeek, List<string>> _ng = new();

    public bool IsEmpty => _ng.Count == 0;

    public bool IsNg(DateOnly date, string code) => _ng.TryGetValue(date.DayOfWeek, out var codes) && codes.Contains(code);

    /// <summary>DB・入力欄の文字を読む。形の違うものや、同じ曜日が 2 回あるときは false（読めた分だけ入る）。</summary>
    public static bool TryParse(string? text, out WeekdayNg result)
    {
        result = new WeekdayNg();
        var ok = true;
        foreach (var token in (text ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var day = Days.FirstOrDefault(d => d.Name == token[0]);
            var codes = token[1..].Select(c => c.ToString()).ToList();
            if (day.Name == default || codes.Count == 0 || codes.Except(ShiftCodes.All).Any()
                || !result._ng.TryAdd(day.Day, ShiftCodes.Normalize(codes))) ok = false;
        }
        return ok;
    }

    public static WeekdayNg Parse(string? text)
    {
        TryParse(text, out var result);
        return result;
    }

    // DB の書き方（例「土C,日ABC」）。登録がなければ null
    public string? Format() => IsEmpty ? null
        : string.Join(",", Days.Where(d => _ng.ContainsKey(d.Day)).Select(d => d.Name + string.Concat(_ng[d.Day])));

    // 画面の書き方（例「土曜は夜NG」「日曜は終日NG」）
    public List<string> Texts() => Days.Where(d => _ng.ContainsKey(d.Day))
        .Select(d => $"{d.Name}曜は{(_ng[d.Day].Count == ShiftCodes.All.Count ? "終日" : ShiftCodes.Text(_ng[d.Day]))}NG").ToList();
}