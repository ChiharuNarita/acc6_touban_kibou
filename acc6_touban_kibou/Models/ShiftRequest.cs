namespace acc6_touban_kibou.Models;

/// <summary>
/// シフトの記号と、画面に出す名前。DB（Staff.Status・ShiftRequest.Pattern / Unavailable）と CSV には記号（A・B・C）で書き、
/// 画面には名前（昼・準夜・深夜）で出す。並び順は All の順（A → B → C）。
/// </summary>
public static class ShiftCodes
{
    public static readonly IReadOnlyList<string> All = new[] { "A", "B", "C" };

    /// <summary>カレンダー・確認画面に並べる順（深夜はその日の朝の勤務なので、時間の順に深夜・昼・準夜）</summary>
    public static readonly IReadOnlyList<string> DisplayOrder = new[] { "C", "A", "B" };

    /// <summary>その日のそのシフトを配分するか。初日の深夜（C）と、最終日の昼（A）・準夜（B）は配分しないので、カレンダーにも出さない（Allocation.Shifts.IsServed と同じ）</summary>
    public static bool IsServed(string code, DateOnly date, DateOnly start, DateOnly end) =>
        !(date == start && code == "C") && !(date == end && code != "C");

    public static string Name(string code) => code switch
    {
        "A" => "昼",
        "B" => "準夜",
        "C" => "深夜",
        _ => code
    };

    // 正しい記号だけを残し、重複を除いて A → B → C の順にそろえる
    public static List<string> Normalize(IEnumerable<string>? codes)
    {
        var set = (codes ?? Enumerable.Empty<string>())
            .Select(c => c.Trim().ToUpperInvariant())
            .ToHashSet();
        return All.Where(set.Contains).ToList();
    }

    // 「A」「A,B」「A, B, C」、以前の書き方の「AB」などを記号の並びにする
    public static List<string> Parse(string? text) =>
        Normalize((text ?? "").Where(char.IsLetter).Select(c => c.ToString()));

    // DB の Pattern 列・CSV の書き方（例: "A,B,C"）
    public static string Format(IEnumerable<string> codes) => string.Join(",", Normalize(codes));

    // 画面の書き方（例: "昼・準夜・深夜"）。1 つもなければ「未選択」
    public static string Text(IEnumerable<string>? codes)
    {
        var list = Normalize(codes);
        return list.Count == 0 ? "未選択" : string.Join("・", list.Select(Name));
    }
}

/// <summary>
/// 1人分のシフト希望。Shifts は入れるシフト（記号）、Unavailable は記号ごとの、カレンダーでボタンを押して（グレーにして）入れないとした日。
/// </summary>
public class ShiftRequest
{
    public string Email { get; set; } = "";
    public string? Name { get; set; }
    public List<string> Shifts { get; set; } = new();
    public Dictionary<string, List<DateOnly>> Unavailable { get; set; } = new();
    public DateTime? SubmittedAt { get; set; }

    public bool Has(string code) => Shifts.Contains(code);

    public bool IsOff(string code, DateOnly date) =>
        Unavailable.TryGetValue(code, out var days) && days.Contains(date);
}
