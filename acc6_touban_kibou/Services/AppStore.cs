using System.Text.Json;
using MySqlConnector;
using acc6_touban_kibou.Models;

namespace acc6_touban_kibou.Services;

/// <summary>
/// 管理者ページの設定（お知らせ・運転期・受付期間・提出締切）を、運転当番 DB の Announcements テーブルに保存する。
/// 保存するたびに、そのときの設定一式を 1 行追加する（上書き・削除はしない）。一番大きい ID の行が今の設定。
/// ID は通し番号で、一番大きい ID の次を付ける（AUTO_INCREMENT のカウンタは使わない）。
/// シフト希望そのものは ShiftRequest テーブルに保存する（ShiftRequestStore）。
/// </summary>
public class AppStore
{
    private readonly UntenToubanDb _db;
    private readonly ILogger<AppStore> _logger;
    // 以前の保存先。Announcements が空のときだけ、ここから最初の 1 行を作る
    private readonly string _legacyPath;
    private readonly object _lock = new();
    // DB に一時的につながらないときは、最後に読めた設定で画面を出す
    private SiteSettings? _lastKnown;

    public AppStore(UntenToubanDb db, IWebHostEnvironment env, ILogger<AppStore> logger)
    {
        _db = db;
        _logger = logger;
        _legacyPath = Path.Combine(env.ContentRootPath, "App_Data", "settings.json");
    }

    public SiteSettings GetSettings()
    {
        lock (_lock)
        {
            try
            {
                using var conn = _db.Open();
                var settings = ReadLatest(conn) ?? ImportLegacy(conn);
                _lastKnown = settings;
                return settings;
            }
            catch (MySqlException ex)
            {
                _logger.LogError(ex, "お知らせ・受付期間を運転当番 DB から読めませんでした（{ErrorCode}）", ex.ErrorCode);
                return _lastKnown ?? new SiteSettings();
            }
        }
    }

    /// <summary>
    /// 設定一式を Announcements に 1 行追加する。DB に書けなかったときは MySqlException を投げる（呼び出し側でトーストに出す）。
    /// </summary>
    public void SaveSettings(SiteSettings settings, string? updatedBy)
    {
        lock (_lock)
        {
            using var conn = _db.Open();
            Insert(conn, settings, updatedBy);
            _lastKnown = settings;
        }
    }

    /// <summary>
    /// その運転期の受付期間（その期で最後に保存したもの。なければ null）。過去の記録にパトロールシフトを重ねるのに使う。
    /// </summary>
    public async Task<(DateOnly Start, DateOnly End)?> GetPeriodRangeAsync(int periodYear, int periodNo)
    {
        await using var conn = await _db.OpenAsync();
        await using var cmd = new MySqlCommand(
            "SELECT PeriodStart, PeriodEnd FROM Announcements " +
            "WHERE Period = @period AND PeriodStart IS NOT NULL AND PeriodEnd IS NOT NULL ORDER BY ID DESC LIMIT 1", conn);
        cmd.Parameters.AddWithValue("@period", ShiftRequestStore.PeriodCode(periodYear, periodNo));
        await using var reader = await cmd.ExecuteReaderAsync();
        if (!await reader.ReadAsync()) return null;
        return (DateOnly.FromDateTime(reader.GetDateTime(0)), DateOnly.FromDateTime(reader.GetDateTime(1)));
    }

    private static SiteSettings? ReadLatest(MySqlConnection conn)
    {
        using var cmd = new MySqlCommand(
            "SELECT Notice, Period, PeriodStart, PeriodEnd, Deadline, IsOpen FROM Announcements ORDER BY ID DESC LIMIT 1", conn);
        using var reader = cmd.ExecuteReader();
        if (!reader.Read()) return null;

        var (year, no) = ParsePeriod(reader.IsDBNull(1) ? null : reader.GetString(1));
        return new SiteSettings
        {
            Notice = reader.GetString(0),
            PeriodYear = year,
            PeriodNo = no,
            PeriodStart = reader.IsDBNull(2) ? null : DateOnly.FromDateTime(reader.GetDateTime(2)),
            PeriodEnd = reader.IsDBNull(3) ? null : DateOnly.FromDateTime(reader.GetDateTime(3)),
            Deadline = reader.IsDBNull(4) ? null : reader.GetDateTime(4),
            IsOpen = reader.GetBoolean(5)
        };
    }

    private static void Insert(MySqlConnection conn, SiteSettings s, string? updatedBy)
    {
        // 同時に保存されても同じ ID にならないよう、最大 ID の読み出しから追加までを 1 つのトランザクションにする
        using var tx = conn.BeginTransaction();
        using var max = new MySqlCommand("SELECT COALESCE(MAX(ID), 0) FROM Announcements FOR UPDATE", conn, tx);
        var newId = Convert.ToUInt64(max.ExecuteScalar()) + 1;

        using var cmd = new MySqlCommand(
            """
            INSERT INTO Announcements (ID, Notice, Period, PeriodStart, PeriodEnd, Deadline, IsOpen, UpdatedBy)
            VALUES (@id, @notice, @period, @start, @end, @deadline, @isOpen, @by)
            """, conn, tx);
        cmd.Parameters.AddWithValue("@id", newId);
        cmd.Parameters.AddWithValue("@notice", s.Notice);
        cmd.Parameters.AddWithValue("@period",
            s.PeriodYear is int y && s.PeriodNo is int n ? ShiftRequestStore.PeriodCode(y, n) : DBNull.Value);
        cmd.Parameters.AddWithValue("@start", (object?)s.PeriodStart?.ToDateTime(TimeOnly.MinValue) ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@end", (object?)s.PeriodEnd?.ToDateTime(TimeOnly.MinValue) ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@deadline", (object?)s.Deadline ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@isOpen", s.IsOpen);
        cmd.Parameters.AddWithValue("@by", (object?)updatedBy ?? DBNull.Value);
        cmd.ExecuteNonQuery();
        tx.Commit();
    }

    // Period 列の「YYYY_N」を年と期番号に分ける（形が違えば未設定扱い）
    private static (int? Year, int? No) ParsePeriod(string? code)
    {
        var parts = code?.Split('_');
        return parts is [var y, var n] && int.TryParse(y, out var year) && int.TryParse(n, out var no)
            ? (year, no)
            : (null, null);
    }

    // Announcements がまだ空なら、以前の App_Data\settings.json の内容を最初の 1 行にする（なければ空の設定）
    private SiteSettings ImportLegacy(MySqlConnection conn)
    {
        if (!File.Exists(_legacyPath)) return new SiteSettings();

        var settings = JsonSerializer.Deserialize<SiteSettings>(File.ReadAllText(_legacyPath)) ?? new SiteSettings();
        Insert(conn, settings, "settings.json");
        _logger.LogInformation("App_Data\\settings.json の設定を Announcements の最初の行にしました");
        return settings;
    }
}
