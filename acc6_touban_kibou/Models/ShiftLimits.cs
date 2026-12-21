namespace acc6_touban_kibou.Models;

/// <summary>
/// シフト別の期全体の上限（Staff.ShiftPeriodMax）。DB・CSV には「A1,C2」（期全体で昼は 1 回まで、深夜は 2 回まで）のように書き、上限のないシフトは書かない。
/// </summary>
public class ShiftLimits
{
    private readonly Dictionary<string, int> _max = new();

    public bool IsEmpty => _max.Count == 0;

    // 上限のないシフトは null
    public int? this[string code]
    {
        get => _max.TryGetValue(code, out var n) ? n : null;
        init { if (value is int n) _max[code] = n; }
    }

    // 形の違うものは読み飛ばす
    public static ShiftLimits Parse(string? text)
    {
        var result = new ShiftLimits();
        foreach (var token in (text ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            if (ShiftCodes.All.Contains(token[..1]) && int.TryParse(token[1..], out var n) && n >= 1) result._max[token[..1]] = n;
        return result;
    }

    // DB・CSV の書き方（例「A1,C2」）。上限がなければ null
    public string? Format() => IsEmpty ? null : string.Join(",", ShiftCodes.All.Where(_max.ContainsKey).Select(c => c + _max[c]));

    // 画面の書き方（例「期全体で昼1・深夜2まで」）。上限がなければ null
    public string? Text() => IsEmpty ? null
        : "期全体で" + string.Join("・", ShiftCodes.All.Where(_max.ContainsKey).Select(c => ShiftCodes.Name(c) + _max[c])) + "まで";
}
