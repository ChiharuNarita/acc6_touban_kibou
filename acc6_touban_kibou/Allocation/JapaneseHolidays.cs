using System.Globalization;
using System.Text;

namespace acc6_touban_kibou.Allocation
{
    /// <summary>
    /// 期間内の祝日情報。土日と祝日（振替休日・国民の休日を含む）を「休日」として扱う。
    /// </summary>
    public class HolidayCalendar
    {
        public required Dictionary<DateOnly, string> Holidays { get; init; }

        /// <summary>祝日データの取得元（GUI表示用）。</summary>
        public required string SourceDescription { get; init; }

        public bool IsHoliday(DateOnly date) =>
            date.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday || Holidays.ContainsKey(date);

        public string? GetHolidayName(DateOnly date) => Holidays.TryGetValue(date, out var name) ? name : null;
    }

    /// <summary>
    /// 日本の祝日を取得する。
    /// 内閣府が公開している祝日CSV（syukujitsu.csv）をネットから取得し、成功したら実行ファイルと同じフォルダにキャッシュする。
    /// 取得できない場合は前回のキャッシュを使い、それも無い（またはCSVに含まれない年の）場合は祝日法の規則から計算する。
    /// </summary>
    public static class JapaneseHolidays
    {
        private const string CabinetOfficeCsvUrl = "https://www8.cao.go.jp/chosei/shukujitsu/syukujitsu.csv";

        private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(10) };

        private static string CacheFilePath => Path.Combine(AppContext.BaseDirectory, "syukujitsu.csv");

        public static async Task<HolidayCalendar> LoadAsync(DateOnly start, DateOnly end)
        {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

            Dictionary<DateOnly, string>? official = null;
            string officialSource = "";
            try
            {
                var bytes = await Http.GetByteArrayAsync(CabinetOfficeCsvUrl);
                official = ParseCsv(bytes);
                officialSource = "内閣府の祝日データ（ネットから取得）";
                try { File.WriteAllBytes(CacheFilePath, bytes); } catch { /* キャッシュ保存の失敗は無視 */ }
            }
            catch
            {
                try
                {
                    if (File.Exists(CacheFilePath))
                    {
                        official = ParseCsv(File.ReadAllBytes(CacheFilePath));
                        officialSource = "内閣府の祝日データ（ネット取得失敗のため前回取得分を使用）";
                    }
                }
                catch
                {
                    official = null;
                }
            }

            var coveredYears = official?.Keys.Select(d => d.Year).ToHashSet() ?? new HashSet<int>();
            var holidays = new Dictionary<DateOnly, string>();
            var calculatedYears = new List<int>();
            for (int year = start.Year; year <= end.Year; year++)
            {
                IEnumerable<KeyValuePair<DateOnly, string>> source;
                if (coveredYears.Contains(year))
                {
                    source = official!.Where(kv => kv.Key.Year == year);
                }
                else
                {
                    source = Calculate(year);
                    calculatedYears.Add(year);
                }
                foreach (var (date, name) in source)
                {
                    if (date >= start && date <= end) holidays[date] = name;
                }
            }

            string description;
            if (calculatedYears.Count == 0)
                description = officialSource;
            else if (official == null)
                description = "祝日法の規則から計算（ネットから祝日データを取得できませんでした）";
            else
                description = $"{officialSource}／{string.Join(",", calculatedYears)}年はデータが無いため規則から計算";

            return new HolidayCalendar { Holidays = holidays, SourceDescription = description };
        }

        /// <summary>
        /// 内閣府CSV（Shift_JIS、各行「YYYY/M/D,名称」、1行目は見出し）を読み込む。
        /// </summary>
        private static Dictionary<DateOnly, string> ParseCsv(byte[] bytes)
        {
            var text = Encoding.GetEncoding("shift_jis").GetString(bytes);
            var result = new Dictionary<DateOnly, string>();
            foreach (var line in text.Split('\n'))
            {
                var fields = line.Trim().Split(',');
                if (fields.Length < 2) continue;
                if (DateOnly.TryParseExact(fields[0].Trim(), "yyyy/M/d", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
                {
                    result[date] = fields[1].Trim();
                }
            }
            if (result.Count == 0) throw new FormatException("祝日CSVに有効なデータがありません。");
            return result;
        }

        /// <summary>
        /// 現行の祝日法の規則で、指定年の祝日（振替休日・国民の休日を含む）を計算する。
        /// 特別措置法による一時的な移動（2020/2021年の五輪対応など）は反映されない。
        /// </summary>
        public static Dictionary<DateOnly, string> Calculate(int year)
        {
            var h = new Dictionary<DateOnly, string>();
            void Add(int month, int day, string name) => h[new DateOnly(year, month, day)] = name;

            Add(1, 1, "元日");
            h[NthMonday(year, 1, 2)] = "成人の日";
            Add(2, 11, "建国記念の日");
            if (year >= 2020) Add(2, 23, "天皇誕生日");
            Add(3, EquinoxDay(year, 20.8431), "春分の日");
            Add(4, 29, "昭和の日");
            Add(5, 3, "憲法記念日");
            Add(5, 4, "みどりの日");
            Add(5, 5, "こどもの日");
            h[NthMonday(year, 7, 3)] = "海の日";
            Add(8, 11, "山の日");
            h[NthMonday(year, 9, 3)] = "敬老の日";
            Add(9, EquinoxDay(year, 23.2488), "秋分の日");
            h[NthMonday(year, 10, 2)] = "スポーツの日";
            Add(11, 3, "文化の日");
            Add(11, 23, "勤労感謝の日");

            var nationalHolidays = h.Keys.ToList();

            // 国民の休日: 祝日に挟まれた平日
            foreach (var d in nationalHolidays)
            {
                var next = d.AddDays(1);
                if (!h.ContainsKey(next) && h.ContainsKey(d.AddDays(2)) && next.DayOfWeek != DayOfWeek.Sunday)
                    h[next] = "休日";
            }

            // 振替休日: 祝日が日曜日の場合、その後の最初の祝日でない日
            foreach (var d in nationalHolidays.Where(d => d.DayOfWeek == DayOfWeek.Sunday))
            {
                var s = d.AddDays(1);
                while (h.ContainsKey(s)) s = s.AddDays(1);
                h[s] = "休日";
            }

            return h;
        }

        private static DateOnly NthMonday(int year, int month, int n)
        {
            var first = new DateOnly(year, month, 1);
            int offset = ((int)DayOfWeek.Monday - (int)first.DayOfWeek + 7) % 7;
            return first.AddDays(offset + 7 * (n - 1));
        }

        /// <summary>春分・秋分の日の近似式（1980〜2099年で有効）。</summary>
        private static int EquinoxDay(int year, double baseValue) =>
            (int)Math.Floor(baseValue + 0.242194 * (year - 1980) - Math.Floor((year - 1980) / 4.0));
    }
}
