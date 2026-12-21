namespace acc6_touban_kibou.Models;

/// <summary>
/// 職員の「詳細設定」（Staff の WeeklyMax・MonthlyMax・ShiftPeriodMax・WeekdayNg）。管理者はデータベース管理で全員分を、
/// 職員は自分のシフト希望の画面で自分の分だけを編集する。どちらも同じ列に保存する。値は DB の書き方で、設定がなければ null。
/// </summary>
public record StaffDetail(int? WeeklyMax, int? MonthlyMax, string? ShiftPeriodMax, string? WeekdayNg)
{
    /// <summary>入力欄の値（_StaffDetailFields）を読む。空欄は上限なし。誤りがあれば Error に文を入れる。</summary>
    public static (StaffDetail Detail, string? Error) Read(string? weeklyMax, string? monthlyMax,
        string? shiftMaxA, string? shiftMaxB, string? shiftMaxC, string? weekdayNg)
    {
        static bool TryLimit(string? text, int max, out int? value)
        {
            value = null;
            if (string.IsNullOrWhiteSpace(text)) return true;
            if (!int.TryParse(text, out var n) || n < 1 || n > max) return false;
            value = n;
            return true;
        }

        string? error = null;
        if (!TryLimit(weeklyMax, 7, out var weekly)) error = "週の回数は 1～7 で入力してください。";
        if (!TryLimit(monthlyMax, 31, out var monthly)) error ??= "月の回数は 1～31 で入力してください。";
        if (!TryLimit(shiftMaxA, 31, out var maxA) | !TryLimit(shiftMaxB, 31, out var maxB) | !TryLimit(shiftMaxC, 31, out var maxC))
            error ??= "シフト別の回数は 1～31 で入力してください。";
        if (!Models.WeekdayNg.TryParse(weekdayNg, out var weekday)) error ??= "曜日別の登録を読み取れませんでした。もう一度入力してください。";
        return (new StaffDetail(weekly, monthly, new ShiftLimits { ["A"] = maxA, ["B"] = maxB, ["C"] = maxC }.Format(), weekday.Format()), error);
    }

    // 画面の書き方（例「週2まで」「月8まで」「期全体で昼1・深夜2まで」「土曜は深夜NG」）
    public List<string> Texts()
    {
        var items = new List<string>();
        if (WeeklyMax is int weekly) items.Add($"週{weekly}まで");
        if (MonthlyMax is int monthly) items.Add($"月{monthly}まで");
        if (ShiftLimits.Parse(ShiftPeriodMax).Text() is string shiftMax) items.Add(shiftMax);
        items.AddRange(Models.WeekdayNg.Parse(WeekdayNg).Texts());
        return items;
    }
}

/// <summary>詳細設定の入力欄（_StaffDetailFields）。HasShiftMax はシフト別の上限の列が DB にあるか、IsAdmin はデータベース管理の画面か。</summary>
public record StaffDetailFieldsModel(bool HasShiftMax, bool IsAdmin);
