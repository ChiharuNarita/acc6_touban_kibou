namespace acc6_touban_kibou.Allocation
{
    public class StaffMember
    {
        public required string Name { get; init; }

        /// <summary>入れるシフト（希望CSVの Pattern）。例: 昼のみ / 昼・準夜・夜。</summary>
        public required ShiftFlags Shifts { get; init; }

        public List<UnavailableEntry> Unavailable { get; init; } = new();

        /// <summary>週（日曜〜土曜）に入れてよい回数の上限。上限なしは null。</summary>
        public int? WeeklyMax { get; init; }

        /// <summary>月（暦の月）に入れてよい回数の上限。上限なしは null。</summary>
        public int? MonthlyMax { get; init; }

        /// <summary>シフト別の、1つの期を通して入れてよい回数の上限（昼・準夜・夜の順。上限のないシフトは null）。1つも上限がなければ null。</summary>
        public int?[]? ShiftPeriodMax { get; init; }

        /// <summary>回数の上限の画面の書き方。例: 週2まで・月8まで・期全体で昼1・深夜2まで（上限なしは空）</summary>
        public string LimitText()
        {
            var parts = new List<string>();
            if (WeeklyMax is int w) parts.Add($"週{w}まで");
            if (MonthlyMax is int m) parts.Add($"月{m}まで");
            if (ShiftPeriodMax is { } max)
                parts.Add("期全体で" + string.Join("・", Allocation.Shifts.All.Where(s => max[(int)s] != null).Select(s => Allocation.Shifts.Label(s) + max[(int)s])) + "まで");
            return string.Join("・", parts);
        }

        /// <summary>日曜始まりの週の通し番号（同じ週の日付は同じ値）。DayNumber 0 は月曜なので1日ずらす。</summary>
        public static int WeekOf(DateOnly date) => (date.DayNumber + 1) / 7;

        /// <summary>暦の月の通し番号（同じ年月の日付は同じ値）。</summary>
        public static int MonthOf(DateOnly date) => date.Year * 12 + date.Month;

        /// <summary>そのシフトに入れる人か（日付に関係なく、Pattern だけで判断）。</summary>
        public bool Allows(ShiftType shift) => Shifts.HasFlag(Allocation.Shifts.Flag(shift));

        public bool CanWork(DateOnly date, ShiftType shift)
        {
            if (!Allows(shift)) return false;
            foreach (var e in Unavailable)
            {
                if (e.BlocksShift(date, shift)) return false;
            }
            return true;
        }
    }
}
