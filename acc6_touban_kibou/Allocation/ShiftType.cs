namespace acc6_touban_kibou.Allocation
{
    /// <summary>1日の3つのシフト（昼・準夜・夜）。値は配列の添字としても使う。</summary>
    public enum ShiftType
    {
        Day = 0,
        Evening = 1,
        Night = 2,
    }

    /// <summary>
    /// シフトの組み合わせ。担当者が入れるシフト（希望CSVの Pattern）と、
    /// 特定の日に入れないシフト（Unavailable の各日付）の両方に使う。
    /// </summary>
    [Flags]
    public enum ShiftFlags
    {
        None = 0,
        Day = 1,
        Evening = 2,
        Night = 4,
        All = Day | Evening | Night,
    }

    public static class Shifts
    {
        public const int Count = 3;

        /// <summary>1日のシフトを時間の順（昼→準夜→夜）に並べたもの。</summary>
        public static readonly ShiftType[] All = { ShiftType.Day, ShiftType.Evening, ShiftType.Night };

        public static string Label(ShiftType shift) => shift switch
        {
            ShiftType.Day => "昼",
            ShiftType.Evening => "準夜",
            ShiftType.Night => "深夜",
            _ => shift.ToString(),
        };

        public static ShiftFlags Flag(ShiftType shift) => (ShiftFlags)(1 << (int)shift);

        public static int CountOf(ShiftFlags flags) => All.Count(s => flags.HasFlag(Flag(s)));

        /// <summary>
        /// その日のそのシフトを配分するか。深夜はその日の朝（0 時～）の勤務で、運転期間は初日の昼から最終日の深夜（前日の夜から続く勤務）までなので、
        /// 初日の深夜と、最終日の昼・準夜は配分しない（2026-12-22 に変更）。
        /// </summary>
        public static bool IsServed(DateOnly date, ShiftType shift, DateOnly start, DateOnly end) =>
            !(date == start && shift == ShiftType.Night) && !(date == end && shift != ShiftType.Night);

        /// <summary>表と結果 CSV の列の並び（深夜はその日の朝の勤務なので、時間の順に深夜・昼・準夜）。カレンダーも同じ順（ShiftCodes.DisplayOrder）。</summary>
        public static readonly ShiftType[] TableOrder = { ShiftType.Night, ShiftType.Day, ShiftType.Evening };

        /// <summary>例: 昼・準夜・夜 / 昼のみ</summary>
        public static string Describe(ShiftFlags flags)
        {
            var labels = All.Where(s => flags.HasFlag(Flag(s))).Select(Label).ToList();
            return labels.Count == 1 ? labels[0] + "のみ" : string.Join("・", labels);
        }

        /// <summary>
        /// シフト別の月あたりの上限「A1,C2」（毎月、昼は1回まで、深夜は2回まで）を、昼・準夜・夜の順の配列にする。空なら null。
        /// 書き方が違うもの、同じシフトが2回あるもの、1より小さい回数は false。
        /// </summary>
        public static bool TryParseLimits(string text, out int?[]? limits)
        {
            limits = null;
            var result = new int?[Count];
            foreach (var token in text.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries).Select(t => t.Trim()).Where(t => t.Length > 0))
            {
                int i = "ABC".IndexOf(char.ToUpperInvariant(token[0]));
                if (i < 0 || result[i] != null || !int.TryParse(token[1..], out var n) || n < 1) return false;
                result[i] = n;
            }
            if (result.Any(n => n != null)) limits = result;
            return true;
        }

        /// <summary>
        /// Pattern の文字列を、入れるシフトの組み合わせに変える。
        /// 希望調査ページの記号 A＝昼、B＝準夜、C＝深夜（このアプリの「夜」）を「A,B,C」「A,C」「B」のように並べる。
        /// 「昼,準夜,夜」のように名前で書いてもよい（「深夜」は「夜」と同じ）。
        /// </summary>
        public static bool TryParsePattern(string text, out ShiftFlags flags)
        {
            flags = ShiftFlags.None;
            foreach (var token in text.Split(new[] { ',', '、', '・', ' ', '　', '/' }, StringSplitOptions.RemoveEmptyEntries))
            {
                switch (token.Trim().ToUpperInvariant())
                {
                    case "A" or "昼": flags |= ShiftFlags.Day; break;
                    case "B" or "準夜": flags |= ShiftFlags.Evening; break;
                    case "C" or "夜" or "深夜": flags |= ShiftFlags.Night; break;
                    default: flags = ShiftFlags.None; return false;
                }
            }
            return flags != ShiftFlags.None;
        }
    }
}
