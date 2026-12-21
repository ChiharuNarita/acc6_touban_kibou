namespace acc6_touban_kibou.Allocation
{
    /// <summary>
    /// 割り当て不可日の1件分（希望CSVの Unavailable の各日付）。
    /// 年が省略されている場合は月日のみで一致判定する（期間内の年を問わず適用）。
    /// </summary>
    public class UnavailableEntry
    {
        public int? Year { get; init; }
        public required int Month { get; init; }
        public required int Day { get; init; }

        /// <summary>その日に入れないシフト。シフトの指定が無い日付は昼・準夜・夜すべて。</summary>
        public required ShiftFlags Blocked { get; init; }

        public bool Matches(DateOnly date)
        {
            if (date.Month != Month || date.Day != Day) return false;
            if (Year.HasValue && date.Year != Year.Value) return false;
            return true;
        }

        public bool BlocksShift(DateOnly date, ShiftType shift) =>
            Matches(date) && Blocked.HasFlag(Shifts.Flag(shift));
    }
}
