using System.Globalization;

namespace acc6_touban_kibou.Allocation
{
    /// <summary>結果CSVの1日分。Staff は昼・準夜・夜の順の当番の氏名で、当番がいないシフトは null。</summary>
    public class ShiftResultDay
    {
        public required DateOnly Date { get; init; }
        public required bool IsHoliday { get; init; }
        public required string?[] Staff { get; init; }
    }

    public class ShiftResultData
    {
        public required string FileName { get; init; }
        public required List<ShiftResultDay> Days { get; init; }
    }

    /// <summary>前回・前々回の結果を合わせた、1人分の当番回数。</summary>
    public class StaffHistory
    {
        /// <summary>結果CSVに書かれていた氏名（最初に出てきたもの）。</summary>
        public required string Name { get; init; }

        /// <summary>シフトごとの回数（昼・準夜・夜の順。添字は ShiftType の値）。</summary>
        public int[] Counts { get; } = new int[Shifts.Count];
        public int Holiday { get; set; }
        /// <summary>Holiday のうち土日の回数（表の「休日」。Holiday − Weekend が平日の祝日＝表の「祝日」）。</summary>
        public int Weekend { get; set; }
        public int Total => Counts.Sum();

        /// <summary>Counts・Holiday のうち、当番が無い期を他の人の平均とみなした分（実際には入っていない回数）。</summary>
        public int[] AssumedCounts { get; } = new int[Shifts.Count];
        public int AssumedHoliday { get; set; }
        public int AssumedWeekend { get; set; }

        /// <summary>実際に入った回数（画面にはこちらを出す。配分の均等化には、みなした分を含む Counts・Holiday を使う）。</summary>
        public int Actual(ShiftType shift) => Counts[(int)shift] - AssumedCounts[(int)shift];
        public int ActualTotal => Total - AssumedCounts.Sum();
        public int ActualHoliday => Holiday - AssumedHoliday;
        public int ActualWeekend => Weekend - AssumedWeekend;
        public int this[ShiftType shift] => Counts[(int)shift];

        /// <summary>true: 前回・前々回のどちらか（または両方）に当番が無いため、その期は他の人の平均を仮定した値を含む。</summary>
        public bool Assumed { get; init; }

        /// <summary>
        /// その期に当番が無い人用に、その期の他の人の回数の平均を持っているとみなした値を作る（四捨五入）。
        /// シフトの偏りが出ないよう、合計をその人が入れるシフトに均等に割り振る（割り切れない分は昼から順に1回ずつ）。
        /// </summary>
        public static StaffHistory AverageOf(IReadOnlyCollection<StaffHistory> others, string name, ShiftFlags allowed)
        {
            var h = new StaffHistory { Name = name, Assumed = true };
            if (others.Count == 0) return h;
            int total = (int)Math.Round(others.Average(o => o.Total), MidpointRounding.AwayFromZero);
            h.Holiday = (int)Math.Round(others.Average(o => o.Holiday), MidpointRounding.AwayFromZero);
            h.Weekend = Math.Min(h.Holiday, (int)Math.Round(others.Average(o => o.Weekend), MidpointRounding.AwayFromZero));
            var shifts = Shifts.All.Where(s => allowed.HasFlag(Shifts.Flag(s))).ToList();
            for (int i = 0; i < shifts.Count; i++)
                h.Counts[(int)shifts[i]] = total / shifts.Count + (i < total % shifts.Count ? 1 : 0);
            h.Counts.CopyTo(h.AssumedCounts, 0);
            h.AssumedHoliday = h.Holiday;
            h.AssumedWeekend = h.Weekend;
            return h;
        }

        /// <summary>期ごとの値を合計する。1つでも平均を仮定した期があれば Assumed とする。</summary>
        public static StaffHistory Sum(string name, IReadOnlyCollection<StaffHistory> periods)
        {
            var sum = new StaffHistory { Name = name, Assumed = periods.Any(p => p.Assumed) };
            foreach (var p in periods)
            {
                for (int i = 0; i < Shifts.Count; i++)
                {
                    sum.Counts[i] += p.Counts[i];
                    sum.AssumedCounts[i] += p.AssumedCounts[i];
                }
                sum.Holiday += p.Holiday;
                sum.AssumedHoliday += p.AssumedHoliday;
                sum.Weekend += p.Weekend;
                sum.AssumedWeekend += p.AssumedWeekend;
            }
            return sum;
        }
    }

    /// <summary>
    /// 前回・前々回の、シフト決定後のカレンダー（結果CSV）を読み込む。
    ///   1行目: 見出し（Date,Day,昼,準夜,夜）。大文字・小文字と前後の空白は無視する。
    ///   2行目以降: 1日1行。Date は年/月/日、Day は曜日（祝日なら「月祝」のように「祝」が付く）、
    ///             昼・準夜・夜 はそれぞれのシフトの当番の氏名。当番がいないシフトは空欄。
    /// 土日と、Day に「祝」が付いた日を休日として数える。
    /// このアプリの「CSVで保存」で書き出したCSVがこの形式。
    /// </summary>
    public static class ShiftResultCsvLoader
    {
        // 列ごとに、見出しとして認める名前（大文字・小文字は区別しない）。先頭をエラー表示に使う。
        // 3〜5番目は Shifts.All と同じ順（昼・準夜・夜）
        private static readonly string[][] RequiredColumns =
        {
            new[] { "Date" },
            new[] { "Day" },
            new[] { "昼" },
            new[] { "準夜" },
            new[] { "夜", "深夜" },
        };
        private static readonly string[] Weekdays = { "日", "月", "火", "水", "木", "金", "土" };

        /// <summary>配分アプリの Load と同じ読み方で、ファイルの代わりにアップロードされた中身を受け取る。</summary>
        public static ShiftResultData Parse(byte[] bytes, string fileName, string label)
        {
            var rows = StaffCsvLoader.ParseCsv(StaffCsvLoader.Decode(bytes))
                .Where(r => r.Any(f => f.Trim().Length > 0))
                .ToList();
            if (rows.Count == 0)
            {
                throw new ListLoadException($"{label}が空です。");
            }

            var header = rows[0].Select(h => h.Trim()).ToList();
            var cols = RequiredColumns
                .Select(names => header.FindIndex(h => names.Contains(h, StringComparer.OrdinalIgnoreCase)))
                .ToArray();
            var missing = RequiredColumns.Where((names, i) => cols[i] < 0).Select(names => string.Join("/", names)).ToList();
            if (missing.Count > 0)
            {
                throw new ListLoadException(
                    $"{label}が結果CSVの形式ではありません。1行目の見出しに {string.Join("・", missing)} の列がありません。\n" +
                    $"（見出し: {string.Join(",", header)}）\n" +
                    "配分結果の画面か配分アプリの「CSVで保存」で書き出したCSVを選んでください。");
            }
            int dateCol = cols[0];
            int dayCol = cols[1];
            var shiftCols = cols[2..];

            var days = new List<ShiftResultDay>();
            var seen = new HashSet<DateOnly>();
            var errors = new List<string>();
            for (int i = 1; i < rows.Count; i++)
            {
                var row = rows[i];
                int lineNo = i + 1;
                if (row.Count != header.Count)
                {
                    errors.Add($"{lineNo}行目: 列の数（{row.Count}）が見出しの列の数（{header.Count}）と合いません。");
                    continue;
                }

                var dateText = row[dateCol].Trim();
                if (!DateOnly.TryParseExact(dateText, "yyyy/M/d", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
                {
                    errors.Add($"{lineNo}行目: Date「{dateText}」を解釈できません（例: 2026/10/5）。");
                    continue;
                }
                if (!seen.Add(date))
                {
                    errors.Add($"{lineNo}行目: {dateText} の行が複数あります。");
                    continue;
                }

                var dayText = row[dayCol].Trim();
                var weekday = Weekdays[(int)date.DayOfWeek];
                bool nationalHoliday;
                if (dayText == weekday) nationalHoliday = false;
                else if (dayText == weekday + "祝") nationalHoliday = true;
                else
                {
                    errors.Add($"{lineNo}行目: {dateText} の Day「{dayText}」が曜日（{weekday} または {weekday}祝）と合いません。");
                    continue;
                }

                days.Add(new ShiftResultDay
                {
                    Date = date,
                    IsHoliday = nationalHoliday || date.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday,
                    Staff = shiftCols.Select(c => row[c].Trim()).Select(v => v.Length > 0 ? v : null).ToArray(),
                });
            }

            if (errors.Count > 0)
            {
                throw new ListLoadException($"{label}の読み込み中にエラーがありました:\n" + string.Join("\n", errors));
            }
            if (days.Count == 0)
            {
                throw new ListLoadException($"{label}に日付のデータがありません。");
            }

            return new ShiftResultData { FileName = fileName, Days = days };
        }

        /// <summary>
        /// 氏名の照合キー。全角・半角の空白の違いで別人扱いにならないよう、空白をすべて取り除く。
        /// </summary>
        public static string NameKey(string name) => new string(name.Where(c => !char.IsWhiteSpace(c)).ToArray());

        /// <summary>結果CSVごとに、氏名ごとの当番回数を数える（戻り値は results と同じ順）。</summary>
        public static List<Dictionary<string, StaffHistory>> BuildHistory(IReadOnlyList<ShiftResultData> results)
        {
            var overlap = results.SelectMany(r => r.Days.Select(d => d.Date)).GroupBy(d => d).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
            if (overlap.Count > 0)
            {
                throw new ListLoadException(
                    $"前回と前々回の結果CSVに同じ日付があります（{overlap.Min():yyyy/M/d} など {overlap.Count} 日）。同じファイルを2回選んでいないか確認してください。");
            }
            return results.Select(r => Count(r.Days)).ToList();
        }

        private static Dictionary<string, StaffHistory> Count(IEnumerable<ShiftResultDay> days)
        {
            var history = new Dictionary<string, StaffHistory>();
            StaffHistory Get(string name)
            {
                var key = NameKey(name);
                if (!history.TryGetValue(key, out var h)) history[key] = h = new StaffHistory { Name = name };
                return h;
            }

            foreach (var day in days)
            {
                foreach (var shift in Shifts.All)
                {
                    var name = day.Staff[(int)shift];
                    if (name == null) continue;
                    var h = Get(name);
                    h.Counts[(int)shift]++;
                    if (day.IsHoliday) h.Holiday++;
                    if (day.Date.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday) h.Weekend++;
                }
            }
            return history;
        }
    }
}
