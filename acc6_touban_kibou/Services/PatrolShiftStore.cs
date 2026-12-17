using MySqlConnector;

namespace acc6_touban_kibou.Services;

/// <summary>パトロールシフトの 1 件分（1 日・1 人）。</summary>
public record PatrolShift(uint Id, DateOnly Date, string Name);

/// <summary>
/// 運転当番 DB の PatrolShift テーブル（1 日・1 人につき 1 行）で、パトロールシフトの担当者を追加・取得・削除する。
/// </summary>
public class PatrolShiftStore
{
    private readonly UntenToubanDb _db;

    public PatrolShiftStore(UntenToubanDb db)
    {
        _db = db;
    }

    // 期間内の担当者を、日付順・追加した順に返す
    public async Task<List<PatrolShift>> GetRangeAsync(DateOnly start, DateOnly end)
    {
        await using var conn = await _db.OpenAsync();
        await using var cmd = new MySqlCommand(
            "SELECT ID, `Date`, Name FROM PatrolShift WHERE `Date` BETWEEN @start AND @end ORDER BY `Date`, ID", conn);
        cmd.Parameters.AddWithValue("@start", start);
        cmd.Parameters.AddWithValue("@end", end);

        var list = new List<PatrolShift>();
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
            list.Add(new PatrolShift(reader.GetUInt32(0), reader.GetDateOnly(1), reader.GetString(2)));
        return list;
    }

    /// <summary>1 件追加して ID を返す。同じ日に同じ人がすでにいれば null。</summary>
    public async Task<uint?> AddAsync(DateOnly date, string name, string createdBy)
    {
        await using var conn = await _db.OpenAsync();
        await using var cmd = new MySqlCommand(
            "INSERT INTO PatrolShift (`Date`, Name, CreatedBy) VALUES (@date, @name, @by)", conn);
        cmd.Parameters.AddWithValue("@date", date);
        cmd.Parameters.AddWithValue("@name", name);
        cmd.Parameters.AddWithValue("@by", createdBy);
        try
        {
            await cmd.ExecuteNonQueryAsync();
        }
        catch (MySqlException ex) when (ex.ErrorCode == MySqlErrorCode.DuplicateKeyEntry)
        {
            return null;
        }
        return (uint)cmd.LastInsertedId;
    }

    // すでに削除されていても、結果は同じなのでエラーにしない
    public async Task DeleteAsync(uint id)
    {
        await using var conn = await _db.OpenAsync();
        await using var cmd = new MySqlCommand("DELETE FROM PatrolShift WHERE ID = @id", conn);
        cmd.Parameters.AddWithValue("@id", id);
        await cmd.ExecuteNonQueryAsync();
    }
}