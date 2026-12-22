using System.Text;

namespace acc6_touban_kibou.Allocation
{
    /// <summary>希望CSVの1行分。表示用に Name・Pattern・Unavailable の元の文字列も持つ。</summary>
    public class StaffCsvRow
    {
        public required string Name { get; init; }
        public required string Pattern { get; init; }
        public required string Unavailable { get; init; }
        public required StaffMember Member { get; init; }
    }

    public class StaffCsvData
    {
        /// <summary>Period 列の値（例: 2026年度 第Ⅲ期）。列が無いか空なら null。</summary>
        public string? Period { get; init; }
        /// <summary>WeeklyMax・MonthlyMax の列がある CSV か（無ければ回数の上限なしとして扱う）。</summary>
        public required bool HasLimitColumns { get; init; }
        public required List<StaffCsvRow> Rows { get; init; }
        public List<StaffMember> Staff => Rows.Select(r => r.Member).ToList();
    }

    /// <summary>
    /// 加速器6系の希望調査ページ（acc6_touban_kibou）の「CSVで出力」で作った希望CSV（シフト希望_2026Ⅲ_yyyyMMddHHmm.csv）を読み込む。
    ///   1行目: 見出し（Period,Name,Mail,Pattern,Unavailable,SubmitTime,UpdateTime）。前後の空白は無視する。
    ///   2行目以降: 1人1行。
    ///     Pattern     … 入れるシフト。A＝昼、B＝準夜、C＝夜（深夜）を "A,B,C" / "A,C" / "B" のように並べる。
    ///     Unavailable … "2026/4/20A,2026/5/1AC,2026/5/7" のように年/月/日＋入れないシフトの記号をカンマ区切り。
    ///                   記号の付かない日付は昼・準夜・夜すべて不可。空欄か「なし」なら入れない日なし。
    ///     どちらも記号の代わりに 昼・準夜・夜 と名前で書いてもよい。
    ///     WeeklyMax・MonthlyMax … 週（日曜〜土曜）・月（暦の月）に入れてよい回数の上限。空欄は上限なし。
    ///     ShiftMonthlyMax … シフト別の月（暦の月）あたりの上限。"A1,C2" は毎月、昼が1回まで、深夜が2回まで。空欄は上限なし。
    ///                   列が無い古い CSV も読める（上限なしとして扱う）。
    /// 必須の列（Name・Pattern・Unavailable）が無い、列数が見出しと合わないなど、形式が違う場合はエラーにする。
    /// </summary>
    public static class StaffCsvLoader
    {
        private static readonly string[] RequiredColumns = { "Name", "Pattern", "Unavailable" };

        /// <summary>配分アプリの Load と同じ読み方で、ファイルの代わりに希望CSVの中身（管理者ページの「CSVで出力」と同じもの）を受け取る。</summary>
        public static StaffCsvData Parse(string text)
        {
            var rows = ParseCsv(text)
                .Where(r => r.Any(f => f.Trim().Length > 0))
                .ToList();
            if (rows.Count == 0)
            {
                throw new ListLoadException("CSVファイルが空です。");
            }

            var header = rows[0].Select(h => h.Trim()).ToList();
            var missing = RequiredColumns.Where(c => !header.Contains(c)).ToList();
            if (missing.Count > 0)
            {
                throw new ListLoadException(
                    $"希望CSVの形式ではありません。1行目の見出しに {string.Join("・", missing)} の列がありません。\n" +
                    $"（見出し: {string.Join(",", header)}）\n" +
                    "希望調査ページの「CSVで出力」で作ったCSVを選んでください。");
            }
            int periodCol = header.IndexOf("Period");
            int nameCol = header.IndexOf("Name");
            int patternCol = header.IndexOf("Pattern");
            int unavailableCol = header.IndexOf("Unavailable");
            int weeklyCol = header.IndexOf("WeeklyMax");
            int monthlyCol = header.IndexOf("MonthlyMax");
            int shiftMaxCol = header.IndexOf("ShiftMonthlyMax");

            var result = new List<StaffCsvRow>();
            var errors = new List<string>();
            var names = new HashSet<string>();
            string? period = null;

            for (int i = 1; i < rows.Count; i++)
            {
                var row = rows[i];
                int lineNo = i + 1;
                if (row.Count != header.Count)
                {
                    errors.Add($"{lineNo}行目: 列の数（{row.Count}）が見出しの列の数（{header.Count}）と合いません。");
                    continue;
                }

                var name = row[nameCol].Trim();
                var pattern = row[patternCol].Trim();
                var unavailable = row[unavailableCol].Trim();

                if (name.Length == 0)
                {
                    errors.Add($"{lineNo}行目: Name が空です。");
                    continue;
                }
                if (!names.Add(name))
                {
                    errors.Add($"{lineNo}行目「{name}」: 同じ Name の行が複数あります。");
                    continue;
                }

                if (!Shifts.TryParsePattern(pattern, out var shifts))
                {
                    errors.Add($"{lineNo}行目「{name}」: Pattern「{pattern}」は使えません（A＝昼、B＝準夜、C＝夜 を \"A,B,C\"、\"A,C\" のように並べてください）。");
                    continue;
                }

                // 回数の上限。空欄は上限なし、1以上の整数以外はエラー（読み飛ばすと上限を守らない表ができてしまうため）
                int? ReadLimit(int col, string column)
                {
                    var text = col < 0 ? "" : row[col].Trim();
                    if (text.Length == 0) return null;
                    if (int.TryParse(text, out var n) && n >= 1) return n;
                    errors.Add($"{lineNo}行目「{name}」: {column}「{text}」は使えません（1以上の整数か空欄）。");
                    return null;
                }

                var shiftMaxText = shiftMaxCol < 0 ? "" : row[shiftMaxCol].Trim();
                if (!Shifts.TryParseLimits(shiftMaxText, out var shiftMax))
                    errors.Add($"{lineNo}行目「{name}」: ShiftMonthlyMax「{shiftMaxText}」は使えません（例: A1,C2。毎月、昼は1回、深夜は2回まで）。");

                var member = new StaffMember
                {
                    Name = name,
                    Shifts = shifts,
                    WeeklyMax = ReadLimit(weeklyCol, "WeeklyMax"),
                    MonthlyMax = ReadLimit(monthlyCol, "MonthlyMax"),
                    ShiftMonthlyMax = shiftMax,
                };
                foreach (var raw in unavailable.Split(','))
                {
                    var token = raw.Trim();
                    if (token.Length == 0 || token == "なし") continue;
                    if (!ListLoader.TryParseDateToken(token, out var entry, out _) || entry!.Year == null)
                    {
                        errors.Add($"{lineNo}行目「{name}」: Unavailable の「{token}」を解釈できません（例: 2026/5/7、2026/5/7A、2026/5/7AC）。");
                        continue;
                    }
                    member.Unavailable.Add(entry);
                }

                if (periodCol >= 0 && period == null && row[periodCol].Trim().Length > 0)
                    period = row[periodCol].Trim();

                result.Add(new StaffCsvRow { Name = name, Pattern = pattern, Unavailable = unavailable, Member = member });
            }

            if (errors.Count > 0)
            {
                throw new ListLoadException("シフト希望のデータに、配分に使えない値があります（行番号は「CSVで出力」の行）:\n" + string.Join("\n", errors));
            }
            if (result.Count == 0)
            {
                throw new ListLoadException("希望CSVに担当者のデータがありません。");
            }

            return new StaffCsvData { Period = period, HasLimitColumns = weeklyCol >= 0 && monthlyCol >= 0, Rows = result };
        }

        /// <summary>
        /// UTF-8（BOM有無とも）で読み、UTF-8として不正なら Excel で保存し直した場合を想定して Shift_JIS で読む。
        /// </summary>
        internal static string Decode(byte[] bytes)
        {
            try
            {
                return new UTF8Encoding(false, true).GetString(bytes).TrimStart('﻿');
            }
            catch (DecoderFallbackException)
            {
                Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
                return Encoding.GetEncoding("shift_jis").GetString(bytes);
            }
        }

        /// <summary>"" で囲まれた値（カンマ・改行・"" を含む）に対応した CSV の分解。</summary>
        internal static List<List<string>> ParseCsv(string text)
        {
            var rows = new List<List<string>>();
            var row = new List<string>();
            var field = new StringBuilder();
            bool inQuotes = false;

            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (inQuotes)
                {
                    if (c == '"')
                    {
                        if (i + 1 < text.Length && text[i + 1] == '"') { field.Append('"'); i++; }
                        else inQuotes = false;
                    }
                    else field.Append(c);
                }
                else if (c == '"') inQuotes = true;
                else if (c == ',') { row.Add(field.ToString()); field.Clear(); }
                else if (c == '\r' || c == '\n')
                {
                    if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n') i++;
                    row.Add(field.ToString());
                    field.Clear();
                    rows.Add(row);
                    row = new List<string>();
                }
                else field.Append(c);
            }
            if (field.Length > 0 || row.Count > 0)
            {
                row.Add(field.ToString());
                rows.Add(row);
            }
            return rows;
        }
    }
}
