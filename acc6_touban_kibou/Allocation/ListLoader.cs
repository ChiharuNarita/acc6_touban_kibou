using System.Globalization;
using System.Text;

namespace acc6_touban_kibou.Allocation
{
    public class ListLoadException : Exception
    {
        public ListLoadException(string message) : base(message) { }
    }

    /// <summary>入れない日の書き方（例: 2026/5/7、2026/5/7A、2026/5/7AC）の読み取り。配分アプリの ListLoader のうち、日付の部分だけを使う。</summary>
    public static class ListLoader
    {
        internal static bool TryParseDateToken(string token, out UnavailableEntry? entry, out string error)
        {
            entry = null;
            error = string.Empty;

            var t = new string(token.Where(c => !char.IsWhiteSpace(c)).ToArray());
            if (t.Length == 0)
            {
                error = "空の値です。";
                return false;
            }

            // 末尾のシフト指定を取り除きながら集める（「準夜」「深夜」は「夜」より先に調べる）。
            // 記号は A＝昼、B＝準夜、C＝夜（深夜）。例: 2027/1/26C → 夜だけ不可、2027/1/26AC → 昼と夜が不可
            var blocked = ShiftFlags.None;
            while (t.Length > 0)
            {
                char last = char.ToUpperInvariant(t[^1]);
                if (t.EndsWith("準夜")) { blocked |= ShiftFlags.Evening; t = t[..^2]; }
                else if (t.EndsWith("深夜")) { blocked |= ShiftFlags.Night; t = t[..^2]; }
                else if (last is 'A' or '昼') { blocked |= ShiftFlags.Day; t = t[..^1]; }
                else if (last == 'B') { blocked |= ShiftFlags.Evening; t = t[..^1]; }
                else if (last is 'C' or '夜') { blocked |= ShiftFlags.Night; t = t[..^1]; }
                else break;
            }
            if (blocked == ShiftFlags.None) blocked = ShiftFlags.All;

            var parts = t.Split('/', '-');
            if (parts.Length == 2)
            {
                if (!int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var month) ||
                    !int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var day) ||
                    month < 1 || month > 12 || day < 1 || day > 31)
                {
                    error = "「月/日」形式で指定してください（例: 3/9, 3/9準夜）。";
                    return false;
                }
                entry = new UnavailableEntry { Year = null, Month = month, Day = day, Blocked = blocked };
                return true;
            }
            else if (parts.Length == 3)
            {
                if (!int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var year) ||
                    !int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var month) ||
                    !int.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out var day) ||
                    month < 1 || month > 12 || day < 1 || day > 31)
                {
                    error = "「年/月/日」形式で指定してください（例: 2026/3/9, 2026/3/9準夜）。";
                    return false;
                }
                entry = new UnavailableEntry { Year = year, Month = month, Day = day, Blocked = blocked };
                return true;
            }

            error = "「月/日」または「年/月/日」形式で指定してください。";
            return false;
        }
    }
}
