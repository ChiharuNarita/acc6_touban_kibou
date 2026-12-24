using acc6_touban_kibou.Models;

namespace acc6_touban_kibou.Services;

/// <summary>入れない日の 1 つ分の表示。パトロールの日は赤字にする。</summary>
public record UnavailableDayText(string Text, bool IsPatrol);

/// <summary>
/// 管理者ページの提出状況と CSV の 1 人分。提出されたシフト希望に、その人のパトロールシフトの日（丸一日入れない日）を重ねる。
/// ShiftRequest の行は書き換えない（再提出しても、パトロールの追加・削除をしても、いつも今の内容どうしを重ねる）。
/// まだ提出していない人は SubmitTime・UpdateTime が null で、Shifts は Staff の担当シフト。
/// </summary>
public record RequestRow(
    string Name, string? Mail, List<string> Shifts,
    Dictionary<string, List<DateOnly>> Unavailable, IReadOnlySet<DateOnly> PatrolDays,
    DateTime? SubmitTime, DateTime? UpdateTime)
{
    /// <summary>
    /// 提出した人（受け取った順）のあとに、まだ提出していないがパトロールシフトのある人（Staff の ID 順）を並べる。
    /// </summary>
    public static List<RequestRow> Build(
        IReadOnlyList<SubmittedShiftRequest> requests, IReadOnlyList<PatrolShift> patrols, IReadOnlyList<StaffListItem> staff)
    {
        var patrolDays = patrols.GroupBy(p => p.Name).ToDictionary(g => g.Key, g => g.Select(p => p.Date).ToHashSet());
        var none = new HashSet<DateOnly>();

        var rows = requests.Select(r => new RequestRow(r.Name, r.Mail, r.Shifts, r.UnavailableForShifts(),
            patrolDays.GetValueOrDefault(r.Name, none), r.SubmitTime, r.UpdateTime)).ToList();

        var submitted = requests.Select(r => r.Name).ToHashSet();
        var order = staff.Select((s, i) => (s.Name, i)).GroupBy(t => t.Name).ToDictionary(g => g.Key, g => g.First().i);
        rows.AddRange(patrolDays
            .Where(kv => !submitted.Contains(kv.Key))
            .OrderBy(kv => order.GetValueOrDefault(kv.Key, int.MaxValue))
            .Select(kv =>
            {
                // Staff から削除された人は、メールアドレスも担当シフトも分からない
                var member = order.TryGetValue(kv.Key, out var i) ? staff[i] : null;
                return new RequestRow(kv.Key, member?.Mail, ShiftCodes.Parse(member?.Status),
                    new Dictionary<string, List<DateOnly>>(), kv.Value, null, null);
            }));
        return rows;
    }

    /// <summary>
    /// 配分と「CSVで出力」の対象になる人（配分対象外を除く）の行。提出した人（受け取った順）のあとに、まだ提出していない人を全員 Staff の ID 順に並べる。
    /// 提出状況の表（Build）と違い、名簿管理で登録した「土日なし」「祝日なし」と曜日別の NG も入れない日に足す（足す決まりは StaffCondition.AddTo）。
    /// 提出より後に管理者が変えた担当シフトも反映する（StatusChanges.ApplyTo）。
    /// 期間が分からなければ（受付期間の記録がない過去の期）、条件は足さない。
    /// </summary>
    public static List<RequestRow> BuildForAllocation(
        IReadOnlyList<SubmittedShiftRequest> requests, IReadOnlyList<PatrolShift> patrols, IReadOnlyList<StaffListItem> staff,
        (DateOnly Start, DateOnly End)? period)
    {
        var members = staff.GroupBy(s => s.Name).ToDictionary(g => g.Key, g => g.First());
        var submitted = requests.Select(r => r.Name).ToHashSet();
        var patrolDays = patrols.ToLookup(p => p.Name, p => p.Date);

        var rows = Build(requests, patrols, staff)
            .Where(r => r.UpdateTime != null && !(members.TryGetValue(r.Name, out var m) && m.Exclude))
            .Concat(staff.Where(s => !s.Exclude && !submitted.Contains(s.Name)).Select(s => new RequestRow(
                s.Name, s.Mail, ShiftCodes.Parse(s.Status), new Dictionary<string, List<DateOnly>>(), patrolDays[s.Name].ToHashSet(), null, null)));

        return rows.Select(r =>
        {
            if (period is not var (start, end) || !members.TryGetValue(r.Name, out var member)) return r;
            var unavailable = r.Unavailable.ToDictionary(kv => kv.Key, kv => kv.Value.ToList());
            // 提出より後に管理者が加えた・外した担当シフトを反映してから、条件の日を足す
            var shifts = r.Shifts.ToList();
            if (r.UpdateTime is DateTime submittedAt)
                member.StatusChanges.ApplyTo(shifts, unavailable, submittedAt, member.Condition, start, end);
            member.Condition.AddTo(unavailable, shifts, r.UpdateTime, start, end);
            return r with { Shifts = shifts, Unavailable = unavailable };
        }).ToList();
    }

    /// <summary>入れない日とパトロールの日を、その期間の分だけにしたもの（配分結果の照合の一覧で使う）。</summary>
    public RequestRow InRange(DateOnly start, DateOnly end) => this with
    {
        Unavailable = Unavailable.ToDictionary(kv => kv.Key, kv => kv.Value.Where(d => d >= start && d <= end).ToList()),
        PatrolDays = PatrolDays.Where(d => d >= start && d <= end).ToHashSet()
    };

    /// <summary>
    /// 入れない日を、画面と CSV で共通の書き方にする（日付の書き方だけ dateText で変える）。日付順で、同じ日の記号は A → B → C の順に 1 つにまとめる。
    /// A・B・C すべてに入れない日と、パトロールの日（丸一日入れない）は、記号を付けず日付だけにする。
    /// 例: 12/15A, 12/16AC, 12/17
    /// </summary>
    public List<UnavailableDayText> DayTexts(Func<DateOnly, string> dateText)
    {
        // 入れるシフトに選んでいないシフトの日は見ない
        var offDays = Unavailable.Where(kv => Shifts.Contains(kv.Key)).ToDictionary(kv => kv.Key, kv => kv.Value.ToHashSet());
        var result = new List<UnavailableDayText>();
        foreach (var d in offDays.Values.SelectMany(v => v).Concat(PatrolDays).Distinct().Order())
        {
            var isPatrol = PatrolDays.Contains(d);
            var codes = ShiftCodes.All.Where(c => offDays.TryGetValue(c, out var days) && days.Contains(d)).ToList();
            var allDay = isPatrol || codes.Count == ShiftCodes.All.Count;
            result.Add(new UnavailableDayText(dateText(d) + (allDay ? "" : string.Concat(codes)), isPatrol));
        }
        return result;
    }
}
