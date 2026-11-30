using MySqlConnector;
using acc6_touban_kibou.Models;

namespace acc6_touban_kibou.Services;

/// <summary>管理者ページの提出状況に表示する 1 件分。</summary>
// Shifts は入れるシフトの記号（A・B・C）、Unavailable は記号ごとの入れない日
public record SubmittedShiftRequest(
    string Name, string? Mail, List<string> Shifts,
    Dictionary<string, List<DateOnly>> Unavailable,
    DateTime SubmitTime, DateTime UpdateTime)
{
    // 入れるシフトに選んだ分だけの入れない日（選んでいないシフトの日は見ない）
    public Dictionary<string, List<DateOnly>> UnavailableForShifts() =>
        Unavailable.Where(kv => Shifts.Contains(kv.Key)).ToDictionary(kv => kv.Key, kv => kv.Value);
}

/// <summary>
/// 運転当番 DB の ShiftRequest テーブル（1 人・1 期につき 1 行）にシフト希望を保存・取得する。
/// 同じ人が同じ期に再提出したときだけ同じ行を更新し、別の期の行には触れない。
/// 列の値の形（Period・Pattern・Unavailable）はここでそろえてから DB に送る。
/// </summary>
public class ShiftRequestStore
{
    // 入れない日がない（いつでも入れる）ときに Unavailable 列に入れる値
    public const string AllOK = "AllOK";

    private readonly UntenToubanDb _db;

    public ShiftRequestStore(UntenToubanDb db)
    {
        _db = db;
    }

    // 運転期を Period 列の形「YYYY_N」（例 2026_1）にする
    public static string PeriodCode(int periodYear, int periodNo) => $"{periodYear}_{periodNo}";

    // 提出状況の CSV のファイル名：期と出力した日時（日本時間、分まで）。例: シフト希望_2026Ⅲ_202610271629.csv
    // 画面の「CSVで出力」は、押した時刻を csv-export.js が付ける（CsvFileBase の後ろに _yyyyMMddHHmm.csv）
    public static string CsvFileBase(int periodYear, int periodNo) => $"シフト希望_{periodYear}{PeriodText.RomanNo(periodNo)}";

    public static string CsvFileName(int periodYear, int periodNo) =>
        $"{CsvFileBase(periodYear, periodNo)}_{TimeZoneInfo.ConvertTimeBySystemTimeZoneId(DateTime.UtcNow, "Asia/Tokyo"):yyyyMMddHHmm}.csv";

    // Pattern 列は入れるシフトの記号をカンマ区切りで送る（例: "A"・"A,B"・"A,C"・"A,B,C"）
    public static string PatternCode(IEnumerable<string> shifts) => ShiftCodes.Format(shifts);

    // 「A,B,C」の形のほか、以前の書き方の「AB」も読む
    private static List<string> ParsePattern(string code) => ShiftCodes.Parse(code);

    public async Task SaveAsync(string name, int periodYear, int periodNo, IEnumerable<string> shifts,
        IReadOnlyDictionary<string, List<DateOnly>> unavailable)
    {
        await using var conn = await _db.OpenAsync();
        await using var cmd = new MySqlCommand(
            """
            INSERT INTO ShiftRequest (Name, Period, Pattern, Unavailable)
            VALUES (@name, @period, @pattern, @unavailable)
            ON DUPLICATE KEY UPDATE
              Pattern = VALUES(Pattern),
              Unavailable = VALUES(Unavailable),
              UpdateTime = current_timestamp()
            """, conn);
        cmd.Parameters.AddWithValue("@name", name);
        cmd.Parameters.AddWithValue("@period", PeriodCode(periodYear, periodNo));
        cmd.Parameters.AddWithValue("@pattern", PatternCode(shifts));
        cmd.Parameters.AddWithValue("@unavailable", FormatUnavailable(unavailable));
        await cmd.ExecuteNonQueryAsync();
    }

    /// <summary>
    /// その人がその期に提出済みのシフト希望（なければ null）。フォームを開いたときに前回の内容を入れておくのに使う。
    /// 別の期の提出は見ない（期が変わったら引き継がない）。
    /// </summary>
    public async Task<SubmittedShiftRequest?> FindAsync(string name, int periodYear, int periodNo)
    {
        await using var conn = await _db.OpenAsync();
        await using var cmd = new MySqlCommand(
            "SELECT Pattern, Unavailable, SubmitTime, UpdateTime FROM ShiftRequest WHERE Name = @name AND Period = @period", conn);
        cmd.Parameters.AddWithValue("@name", name);
        cmd.Parameters.AddWithValue("@period", PeriodCode(periodYear, periodNo));

        await using var reader = await cmd.ExecuteReaderAsync();
        if (!await reader.ReadAsync()) return null;
        return new SubmittedShiftRequest(name, null, ParsePattern(reader.GetString(0)), ParseUnavailable(reader.GetString(1)),
            reader.GetDateTime(2), reader.GetDateTime(3));
    }

    // 提出のある運転期の年（過去の記録を選ぶときの年の選択肢に使う）
    public async Task<List<int>> GetYearsAsync()
    {
        await using var conn = await _db.OpenAsync();
        await using var cmd = new MySqlCommand("SELECT DISTINCT LEFT(Period, 4) FROM ShiftRequest", conn);
        var years = new List<int>();
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
            if (int.TryParse(reader.GetString(0), out var y)) years.Add(y);
        return years;
    }

    public async Task<List<SubmittedShiftRequest>> GetByPeriodAsync(int periodYear, int periodNo)
    {
        await using var conn = await _db.OpenAsync();
        // メールアドレスは表示用に Staff から氏名で引く
        await using var cmd = new MySqlCommand(
            """
            SELECT r.Name, (SELECT s.Mail FROM Staff s WHERE s.Name = r.Name LIMIT 1),
                   r.Pattern, r.Unavailable, r.SubmitTime, r.UpdateTime
            FROM ShiftRequest r
            WHERE r.Period = @period
            ORDER BY r.UpdateTime DESC
            """, conn);
        cmd.Parameters.AddWithValue("@period", PeriodCode(periodYear, periodNo));

        var list = new List<SubmittedShiftRequest>();
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            list.Add(new SubmittedShiftRequest(
                reader.GetString(0), reader.IsDBNull(1) ? null : reader.GetString(1), ParsePattern(reader.GetString(2)),
                ParseUnavailable(reader.GetString(3)), reader.GetDateTime(4), reader.GetDateTime(5)));
        }
        return list;
    }

    /// <summary>
    /// シフトごとの入れない日を 1 つの並びにまとめる。日付順で、同じ日は A → B → C の順。
    /// 例: A が 11/1・11/2、C が 11/1 → 11/1A, 11/1C, 11/2A（日付の書き方は dateText、シフトの書き方は shiftText で決める。
    /// shiftText を省くと記号のまま）
    /// </summary>
    public static List<string> UnavailableTokens(IReadOnlyDictionary<string, List<DateOnly>> unavailable,
        Func<DateOnly, string> dateText, Func<string, string>? shiftText = null)
    {
        shiftText ??= code => code;
        return ShiftCodes.All
            .SelectMany((code, order) => (unavailable.TryGetValue(code, out var days) ? days : new List<DateOnly>())
                .Distinct().Select(d => (Date: d, Order: order, Code: code)))
            .OrderBy(t => t.Date).ThenBy(t => t.Order)
            .Select(t => dateText(t.Date) + shiftText(t.Code))
            .ToList();
    }

    /// <summary>
    /// 入れない日を Unavailable 列の書き方にする。「YYYY/M/D」に A・B・C のどれかを付けたもののカンマ区切りで、
    /// 1 日に複数のシフトに入れないときは「…A,…B」のように並べる。1 日もなければ AllOK。
    /// </summary>
    public static string FormatUnavailable(IReadOnlyDictionary<string, List<DateOnly>> unavailable)
    {
        var tokens = UnavailableTokens(unavailable, d => $"{d.Year}/{d.Month}/{d.Day}");
        return tokens.Count == 0 ? AllOK : string.Join(",", tokens);
    }

    public static Dictionary<string, List<DateOnly>> ParseUnavailable(string text)
    {
        var result = ShiftCodes.All.ToDictionary(c => c, _ => new List<DateOnly>());
        if (text == AllOK) return result;

        foreach (var raw in text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            // 末尾なし（A・B 両方不可）は以前の書き方。いまはシフトごとに分けて書くが、古い行もそのまま読めるようにしておく
            var token = raw;
            var shift = char.ToUpperInvariant(token[^1]).ToString();
            var hasShift = ShiftCodes.All.Contains(shift);
            if (hasShift) token = token[..^1];

            var parts = token.Split('/');
            if (parts.Length != 3 || !int.TryParse(parts[0], out var y) || !int.TryParse(parts[1], out var m) || !int.TryParse(parts[2], out var d))
                continue;
            var date = new DateOnly(y, m, d);
            if (hasShift)
            {
                result[shift].Add(date);
            }
            else
            {
                result["A"].Add(date);
                result["B"].Add(date);
            }
        }
        return result;
    }
}
