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

        /// <summary>例: 昼・準夜・夜 / 昼のみ</summary>
        public static string Describe(ShiftFlags flags)
        {
            var labels = All.Where(s => flags.HasFlag(Flag(s))).Select(Label).ToList();
            return labels.Count == 1 ? labels[0] + "のみ" : string.Join("・", labels);
        }

        /// <summary>
        /// シフト別の期全体の上限「A1,C2」（期全体で昼は1回まで、夜は2回まで）を、昼・準夜・夜の順の配列にする。空なら null。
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
