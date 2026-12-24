using System.Globalization;

namespace acc6_touban_kibou.Models;

/// <summary>
/// 管理者が担当シフト（Staff.Status）を変えた日時（Staff.StatusTimes）。シフトごとに、最後に加えた・外した日時を持つ。
/// 提出より後に変わったシフトだけを、本人の提出に反映するのに使う（本人が自分で外したシフトは戻さない）。
/// DB には「A20261221145500,C20261201090000」のように、シフトの記号と日時を並べて書く。
/// </summary>
public class StatusChanges
{
    private const string TimeFormat = "yyyyMMddHHmmss";
    private readonly Dictionary<string, DateTime> _times = new();
    private readonly List<string> _status;

    public StatusChanges(string? status, string? times)
    {
        _status = ShiftCodes.Parse(status);
        foreach (var token in (times ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            if (ShiftCodes.All.Contains(token[..1]) && DateTime.TryParseExact(token[1..], TimeFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var t))
                _times[token[..1]] = t;
    }

    /// <summary>担当シフトを newStatus に変えたときの StatusTimes。加えた・外したシフトだけを now にする（変更の記録がなければ null）。</summary>
    public string? After(string? newStatus, DateTime now)
    {
        var next = ShiftCodes.Parse(newStatus);
        var times = new Dictionary<string, DateTime>(_times);
        foreach (var code in ShiftCodes.All.Where(c => _status.Contains(c) != next.Contains(c))) times[code] = now;
        return times.Count == 0 ? null
            : string.Join(",", ShiftCodes.All.Where(times.ContainsKey).Select(c => c + times[c].ToString(TimeFormat, CultureInfo.InvariantCulture)));
    }

    /// <summary>
    /// 提出（submittedAt）より後に変わったシフトを、提出の入れるシフト（shifts）と入れない日（unavailable）に反映し、加えた・外したシフトを返す。
    /// 加えたシフトの入れない日は本人から聞いていないので、提出したシフトのすべてで入れない日と、登録された条件（土日なし・祝日なし・曜日別の NG）の日にする。
    /// </summary>
    public (List<string> Added, List<string> Removed) ApplyTo(List<string> shifts, Dictionary<string, List<DateOnly>> unavailable,
        DateTime submittedAt, StaffCondition? condition, DateOnly start, DateOnly end)
    {
        var changed = ShiftCodes.All.Where(c => _times.TryGetValue(c, out var t) && t > submittedAt).ToList();
        var added = changed.Where(c => _status.Contains(c) && !shifts.Contains(c)).ToList();
        var removed = changed.Where(c => !_status.Contains(c) && shifts.Contains(c)).ToList();
        Change(shifts, unavailable, added, removed, condition, start, end);
        return (added, removed);
    }

    /// <summary>
    /// 入れるシフト（shifts）を担当シフト（status）にそろえ、加えた・外したシフトを返す。入れるシフトは本人が変えられないので、
    /// シフト希望の画面と送信では、いつも名簿の担当シフトを使う。加えたシフトの入れない日の決め方は ApplyTo と同じ。
    /// </summary>
    public static (List<string> Added, List<string> Removed) AlignTo(IReadOnlyList<string> status, List<string> shifts,
        Dictionary<string, List<DateOnly>> unavailable, StaffCondition? condition, DateOnly start, DateOnly end)
    {
        var added = status.Where(c => !shifts.Contains(c)).ToList();
        var removed = shifts.Where(c => !status.Contains(c)).ToList();
        Change(shifts, unavailable, added, removed, condition, start, end);
        return (added, removed);
    }

    private static void Change(List<string> shifts, Dictionary<string, List<DateOnly>> unavailable, List<string> added, List<string> removed,
        StaffCondition? condition, DateOnly start, DateOnly end)
    {
        if (added.Count == 0 && removed.Count == 0) return;

        var submitted = shifts.ToList();
        bool OffInAll(DateOnly d) => submitted.Count > 0 && submitted.All(c => unavailable.TryGetValue(c, out var days) && days.Contains(d));
        var newDays = new Dictionary<string, List<DateOnly>>();
        foreach (var code in added)
        {
            var days = new List<DateOnly>();
            for (var d = start; d <= end; d = d.AddDays(1))
                if (OffInAll(d) || condition?.IsNg(d, code) == true) days.Add(d);
            newDays[code] = days;
        }

        var result = ShiftCodes.Normalize(submitted.Except(removed).Concat(added));
        shifts.Clear();
        shifts.AddRange(result);
        foreach (var code in removed) unavailable.Remove(code);
        foreach (var (code, days) in newDays) unavailable[code] = days;
    }
}
