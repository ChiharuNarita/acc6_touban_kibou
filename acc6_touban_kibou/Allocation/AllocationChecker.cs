using acc6_touban_kibou.Models;
using acc6_touban_kibou.Services;

namespace acc6_touban_kibou.Allocation;

/// <summary>照合に使う、1 人分の今の希望。Row の入れない日には、配分と同じく「土日なし」「祝日なし」と曜日別の NG も入っている。</summary>
public record StaffWish(RequestRow Row, int? WeeklyMax, int? MonthlyMax, StaffCondition? Condition, ShiftLimits? ShiftMax)
{
    /// <summary>配分の対象になる人（配分対象外を除く、提出した人と未提出の人）の希望を、「CSVで出力」と同じ範囲で作る。</summary>
    public static List<StaffWish> Build(
        IReadOnlyList<SubmittedShiftRequest> requests, IReadOnlyList<PatrolShift> patrols, IReadOnlyList<StaffListItem> staff,
        DateOnly start, DateOnly end)
    {
        var members = staff.GroupBy(s => s.Name).ToDictionary(g => g.Key, g => g.First());
        return RequestRow.BuildForAllocation(requests, patrols, staff, (start, end)).Select(r =>
        {
            var member = members.GetValueOrDefault(r.Name);
            return new StaffWish(r, member?.WeeklyMax, member?.MonthlyMax, member?.Condition, member?.ShiftMax);
        }).ToList();
    }
}

/// <summary>配分された 1 回分。Shift は 0＝昼・1＝準夜・2＝深夜。Problems はその回についてのミスマッチ（なければ空）。
/// AgainstCondition は、本人は入れると提出したが、登録された「土日なし」「祝日なし」・曜日別の NG に当てはまる日（ミスマッチには数えず、参考として出す）。</summary>
public record CheckedDuty(DateOnly Date, int Shift, List<string> Problems)
{
    public bool AgainstCondition { get; set; }
}

/// <summary>1 人分の照合結果。Wish は、今の提出状況に見つからない人なら null。Problems は回数の上限など、1 回分に決まらないもの。</summary>
public record CheckedStaff(string Name, StaffWish? Wish, List<CheckedDuty> Duties, List<string> Problems)
{
    public bool IsOk => Problems.Count == 0 && Duties.All(d => d.Problems.Count == 0);
}

public record AllocationCheck(List<CheckedStaff> Staff, List<string> EmptySlots)
{
    public int ProblemCount => EmptySlots.Count + Staff.Sum(s => s.Problems.Count + s.Duties.Sum(d => d.Problems.Count));
}

/// <summary>
/// 配分結果を、各自の希望と突き合わせる。配分の計算（ScheduleSolver）や希望 CSV の読み取りの誤りも見つけられるよう、
/// それらの判定は使わず、提出状況のデータと結果の表だけから確かめる。
/// </summary>
public static class AllocationChecker
{
    public static AllocationCheck Check(AllocationResult result, IReadOnlyList<StaffWish> wishes)
    {
        var duties = new Dictionary<string, List<CheckedDuty>>();
        var empty = new List<string>();
        foreach (var day in result.Days)
        {
            for (var i = 0; i < ShiftCodes.All.Count; i++)
            {
                var name = i < day.Staff.Length ? day.Staff[i] : "";
                if (string.IsNullOrEmpty(name))
                {
                    // 初日の深夜と、最終日の昼・準夜は配分しないので、空いていてよい
                    if (!Shifts.IsServed(day.Date, (ShiftType)i, result.Start, result.End)) continue;
                    empty.Add($"{DateText.FormatMonthDay(day.Date)}の{ShiftName(i)}に担当者がいません");
                    continue;
                }
                if (!duties.TryGetValue(name, out var list)) duties[name] = list = new();
                list.Add(new CheckedDuty(day.Date, i, new()));
            }
        }

        var byName = wishes.GroupBy(w => w.Row.Name).ToDictionary(g => g.Key, g => g.First());
        var inResult = result.Staff.Select(s => s.Name).ToHashSet();
        // 並びは結果の「担当者ごとの回数」と同じで、配分のあとに加わった人は最後
        var names = result.Staff.Select(s => s.Name).Concat(duties.Keys).Concat(wishes.Select(w => w.Row.Name)).Distinct();
        var staff = names.Select(name =>
        {
            var own = duties.GetValueOrDefault(name) ?? new();
            var wish = byName.GetValueOrDefault(name);
            var problems = new List<string>();
            if (wish == null)
                problems.Add("今の提出状況と職員の一覧に見つかりません（配分のあとに、配分対象外にした・氏名を変えた・削除したなど）");
            else if (!inResult.Contains(name))
                problems.Add("この配分に入っていません（配分のあとに職員や提出が増えたなど）");
            CheckDuties(own, wish, result.GapDays, problems);
            return new CheckedStaff(name, wish, own, problems);
        }).ToList();
        return new AllocationCheck(staff, empty);
    }

    private static void CheckDuties(List<CheckedDuty> own, StaffWish? wish, int gapDays, List<string> problems)
    {
        for (var i = 0; i < own.Count; i++)
        {
            var duty = own[i];
            if (wish != null)
            {
                var code = ShiftCodes.All[duty.Shift];
                if (!wish.Row.Shifts.Contains(code)) duty.Problems.Add($"{ShiftName(duty.Shift)}は入れるシフトではありません");
                if (wish.Row.PatrolDays.Contains(duty.Date)) duty.Problems.Add("パトロールシフトの日です");
                else if (wish.Row.Unavailable.TryGetValue(code, out var days) && days.Contains(duty.Date)) duty.Problems.Add("NG日です");
                else if (wish.Condition?.IsNg(duty.Date, code) == true) duty.AgainstCondition = true;
            }
            if (i == 0) continue;
            // own は日付順
            var gap = duty.Date.DayNumber - own[i - 1].Date.DayNumber;
            if (gap == 0) duty.Problems.Add("同じ日に2つのシフトに入っています");
            else if (gap < gapDays) duty.Problems.Add($"前の当番から{gap}日しか空いていません（最小割当間隔 {gapDays}日）");
        }
        if (wish == null) return;

        if (wish.WeeklyMax is int weekly)
            foreach (var g in own.GroupBy(d => d.Date.AddDays(-(int)d.Date.DayOfWeek)).Where(g => g.Count() > weekly))
                problems.Add($"{DateText.FormatMonthDay(g.Key)}からの週に{g.Count()}回入っています（週{weekly}回まで）");
        if (wish.MonthlyMax is int monthly)
            foreach (var g in own.GroupBy(d => (d.Date.Year, d.Date.Month)).Where(g => g.Count() > monthly))
                problems.Add($"{g.Key.Month}月に{g.Count()}回入っています（月{monthly}回まで）");
        foreach (var g in own.GroupBy(d => (d.Date.Year, d.Date.Month, d.Shift)))
            if (wish.ShiftMax?[ShiftCodes.All[g.Key.Shift]] is int max && g.Count() > max)
                problems.Add($"{g.Key.Month}月に{ShiftName(g.Key.Shift)}に{g.Count()}回入っています（{ShiftName(g.Key.Shift)}は月{max}回まで）");
    }

    // 0・1・2 → 昼・準夜・深夜
    public static string ShiftName(int index) => ShiftCodes.Text(new[] { ShiftCodes.All[index] });
}
