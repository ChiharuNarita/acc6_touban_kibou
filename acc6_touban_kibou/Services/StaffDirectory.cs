using MySqlConnector;

namespace acc6_touban_kibou.Services;

public record StaffMember(string Name, string Mail);

// 職員の一覧（Status は担当シフト「A」または「A, B」、Exclude は配分対象外 = シフト配分に含めない、
// WeeklyMax・MonthlyMax は週・月の回数の上限で、上限なしは null）
public record StaffListItem(string Name, string Mail, string? Status, bool Exclude, int? WeeklyMax, int? MonthlyMax);

// ログインの照合に使う：Role（管理者は "Admin"）と、ハッシュ化したパスワード
public record StaffAccount(string Name, string Mail, string? Role, string? PasswordHash);

// 管理者ページの「データベース管理」で見せる Staff テーブルの中身（Password 列は除く）。
// Exclude 列は表の列には入れず、行ごとの「シフトに含めない」チェック（Excluded、Rows と同じ並び）として持つ
public record StaffTable(List<string> Columns, List<string?[]> Rows, List<bool> Excluded);

/// <summary>
/// 運転当番 DB の Staff テーブルから、ログインする職員を探す。Status 列は今は使わない。
/// </summary>
public class StaffDirectory
{
    private readonly UntenToubanDb _db;

    public StaffDirectory(UntenToubanDb db)
    {
        _db = db;
    }
    
    /// <summary>
    /// Mail が入力されたメールアドレス全体と一致する職員を返す（ドメインは問わない。大文字・小文字は区別しない）。
    /// </summary>
    public async Task<StaffMember?> FindByEmailAsync(string email)
    {
        await using var conn = await _db.OpenAsync();

        await using var cmd = new MySqlCommand("SELECT Name, Mail FROM Staff WHERE Mail = @mail LIMIT 1", conn);
        cmd.Parameters.AddWithValue("@mail", email.Trim());

        await using var reader = await cmd.ExecuteReaderAsync();
        if (!await reader.ReadAsync()) return null;
        return new StaffMember(reader.GetString(0), reader.GetString(1).Trim());
    }

    /// <summary>
    /// ログイン用。Mail が一致する職員の Role と Password（ハッシュ）も返す。
    /// </summary>
    public async Task<StaffAccount?> FindAccountByEmailAsync(string email)
    {
        await using var conn = await _db.OpenAsync();

        await using var cmd = new MySqlCommand("SELECT Name, Mail, Role, Password FROM Staff WHERE Mail = @mail LIMIT 1", conn);
        cmd.Parameters.AddWithValue("@mail", email.Trim());

        await using var reader = await cmd.ExecuteReaderAsync();
        if (!await reader.ReadAsync()) return null;
        return new StaffAccount(
            reader.GetString(0),
            reader.GetString(1).Trim(),
            reader.IsDBNull(2) ? null : reader.GetString(2).Trim(),
            reader.IsDBNull(3) ? null : reader.GetString(3));
    }

    /// <summary>
    /// Staff テーブルの全行を、テーブルにある列の順に返す。Password 列は読み出さない（表示しない）。
    /// Exclude 列（シフトに含めない）は表の列とは別に、行ごとの true / false で返す。
    /// </summary>
    public async Task<StaffTable> GetTableAsync()
    {
        await using var conn = await _db.OpenAsync();

        // 列の名前は DB から取り、Password・Exclude 以外の列だけを表の列にする
        var columns = new List<string>();
        await using (var colCmd = new MySqlCommand(
            "SELECT COLUMN_NAME FROM information_schema.COLUMNS " +
            "WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'Staff' AND COLUMN_NAME NOT IN ('Password', 'Exclude') ORDER BY ORDINAL_POSITION", conn))
        await using (var colReader = await colCmd.ExecuteReaderAsync())
        {
            while (await colReader.ReadAsync()) columns.Add(colReader.GetString(0));
        }

        var rows = new List<string?[]>();
        var excluded = new List<bool>();
        var hasId = columns.Contains("ID");
        var select = $"SELECT {string.Join(", ", columns.Select(c => $"`{c.Replace("`", "``")}`"))}, Exclude FROM Staff" + (hasId ? " ORDER BY ID" : "");
        await using var cmd = new MySqlCommand(select, conn);
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            var row = new string?[columns.Count];
            for (var i = 0; i < columns.Count; i++)
                row[i] = reader.IsDBNull(i) ? null : Convert.ToString(reader.GetValue(i));
            rows.Add(row);
            excluded.Add(Convert.ToInt32(reader.GetValue(columns.Count)) != 0);
        }
        return new StaffTable(columns, rows, excluded);
    }

    /// <summary>
    /// Staff の全員の氏名・メールアドレス・担当シフト（Status）・配分対象外（Exclude）・回数の上限（WeeklyMax / MonthlyMax）を ID 順に返す
    /// （提出状況の CSV で、まだ提出していない人を担当シフト付きで並べ、配分対象外の人を除き、回数の上限を書くのに使う）。
    /// </summary>
    public async Task<List<StaffListItem>> GetMembersAsync()
    {
        await using var conn = await _db.OpenAsync();

        await using var cmd = new MySqlCommand("SELECT Name, Mail, Status, Exclude, WeeklyMax, MonthlyMax FROM Staff ORDER BY ID", conn);
        var list = new List<StaffListItem>();
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
            list.Add(new StaffListItem(reader.GetString(0), reader.GetString(1).Trim(),
                reader.IsDBNull(2) ? null : reader.GetString(2), Convert.ToInt32(reader.GetValue(3)) != 0,
                reader.IsDBNull(4) ? null : Convert.ToInt32(reader.GetValue(4)),
                reader.IsDBNull(5) ? null : Convert.ToInt32(reader.GetValue(5))));
        return list;
    }

    /// <summary>
    /// Mail が一致する職員の担当シフト（Status。「A」または「A, B」。いない・未設定なら null）。
    /// シフト希望の画面で「入れるシフト」の最初の選択を決めるのに使う。
    /// </summary>
    public async Task<string?> GetStatusByEmailAsync(string email)
    {
        await using var conn = await _db.OpenAsync();

        await using var cmd = new MySqlCommand("SELECT Status FROM Staff WHERE Mail = @mail LIMIT 1", conn);
        cmd.Parameters.AddWithValue("@mail", email.Trim());
        return await cmd.ExecuteScalarAsync() as string;
    }

    /// <summary>
    /// Mail が一致する職員の個人条件（PersonalCondition。例「シニア, 休日なし」。いない・未設定なら null）。
    /// シフト希望の画面で「休日なし」の最初のチェックを決めるのに使う。
    /// </summary>
    public async Task<string?> GetConditionByEmailAsync(string email)
    {
        await using var conn = await _db.OpenAsync();

        await using var cmd = new MySqlCommand("SELECT PersonalCondition FROM Staff WHERE Mail = @mail LIMIT 1", conn);
        cmd.Parameters.AddWithValue("@mail", email.Trim());
        return await cmd.ExecuteScalarAsync() as string;
    }

    /// <summary>
    /// Mail が一致する職員の、毎週決まって入れない曜日とシフト（WeekdayNg。例「土C」。いない・未登録なら null）と、それを最後に変えた日時。
    /// シフト希望の画面で、その日を最初からグレーにするのに使う。
    /// </summary>
    public async Task<(string? Text, DateTime? ChangedAt)> GetWeekdayNgByEmailAsync(string email)
    {
        await using var conn = await _db.OpenAsync();

        await using var cmd = new MySqlCommand("SELECT WeekdayNg, WeekdayNgTime FROM Staff WHERE Mail = @mail LIMIT 1", conn);
        cmd.Parameters.AddWithValue("@mail", email.Trim());
        await using var reader = await cmd.ExecuteReaderAsync();
        if (!await reader.ReadAsync()) return (null, null);
        return (reader.IsDBNull(0) ? null : reader.GetString(0), reader.IsDBNull(1) ? null : reader.GetDateTime(1));
    }

    /// <summary>
    /// Mail が一致する職員が配分対象外（Exclude = 1）か。シフト希望の画面で本人に知らせるのに使う。
    /// </summary>
    public async Task<bool> IsExcludedByEmailAsync(string email)
    {
        await using var conn = await _db.OpenAsync();

        await using var cmd = new MySqlCommand("SELECT COUNT(*) FROM Staff WHERE Mail = @mail AND Exclude <> 0", conn);
        cmd.Parameters.AddWithValue("@mail", email.Trim());
        return Convert.ToInt64(await cmd.ExecuteScalarAsync()) > 0;
    }

    /// <summary>
    /// Mail が一致する職員の ID（いなければ null）。
    /// </summary>
    public async Task<uint?> GetIdByEmailAsync(string email)
    {
        await using var conn = await _db.OpenAsync();

        await using var cmd = new MySqlCommand("SELECT ID FROM Staff WHERE Mail = @mail LIMIT 1", conn);
        cmd.Parameters.AddWithValue("@mail", email.Trim());
        var result = await cmd.ExecuteScalarAsync();
        return result == null || result is DBNull ? null : Convert.ToUInt32(result);
    }

    /// <summary>
    /// ID 以外のメールアドレスで、同じ Mail の職員がいるか（ログインはメールアドレスで行うので重複させない）。
    /// </summary>
    public async Task<bool> MailUsedByOtherAsync(uint id, string mail)
    {
        await using var conn = await _db.OpenAsync();

        await using var cmd = new MySqlCommand("SELECT COUNT(*) FROM Staff WHERE Mail = @mail AND ID <> @id", conn);
        cmd.Parameters.AddWithValue("@mail", mail);
        cmd.Parameters.AddWithValue("@id", id);
        return Convert.ToInt64(await cmd.ExecuteScalarAsync()) > 0;
    }

    /// <summary>
    /// データベース管理の新規登録：1 行追加する。追加した ID を返す。
    /// ID は今いる一番大きい ID の次（AUTO_INCREMENT のカウンタは使わない）。
    /// 末尾のユーザーを削除してから登録すると同じ番号が付き、途中の空き番号は埋めない。
    /// passwordHash は新規登録で決めた初期パスワードのハッシュ（管理者・一般とも必須）。
    /// exclude が true なら配分対象外（Exclude = 1）で登録する。
    /// </summary>
    public async Task<ulong> InsertAsync(string name, string mail, string? status, string? role, string? condition,
        int? weeklyMax, int? monthlyMax, string? weekdayNg, bool exclude, string? excludeReason, string passwordHash)
    {
        await using var conn = await _db.OpenAsync();
        // 同時に登録されても同じ ID にならないよう、最大 ID の読み出しから追加までを 1 つのトランザクションにする
        await using var tx = await conn.BeginTransactionAsync();

        await using var max = new MySqlCommand("SELECT COALESCE(MAX(ID), 0) FROM Staff FOR UPDATE", conn, tx);
        var newId = Convert.ToUInt64(await max.ExecuteScalarAsync()) + 1;

        await using var cmd = new MySqlCommand(
            "INSERT INTO Staff (ID, Name, Mail, Status, Role, PersonalCondition, WeeklyMax, MonthlyMax, WeekdayNg, WeekdayNgTime, Exclude, ExcludeReason, Password) " +
            "VALUES (@id, @name, @mail, @status, @role, @condition, @weekly, @monthly, @weekdayNg, IF(@weekdayNg IS NULL, NULL, NOW()), @exclude, @reason, @pw)", conn, tx);
        cmd.Parameters.AddWithValue("@id", newId);
        cmd.Parameters.AddWithValue("@name", name);
        cmd.Parameters.AddWithValue("@mail", mail);
        cmd.Parameters.AddWithValue("@status", (object?)status ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@role", (object?)role ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@condition", (object?)condition ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@exclude", exclude ? 1 : 0);
        cmd.Parameters.AddWithValue("@weekly", (object?)weeklyMax ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@monthly", (object?)monthlyMax ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@weekdayNg", (object?)weekdayNg ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@reason", (object?)excludeReason ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@pw", passwordHash);
        await cmd.ExecuteNonQueryAsync();
        await tx.CommitAsync();
        return newId;
    }

    /// <summary>
    /// データベース管理の削除：ID の行を Staff から削除する。削除した行の氏名を返す（行がなければ null）。
    /// </summary>
    public async Task<string?> DeleteAsync(uint id)
    {
        await using var conn = await _db.OpenAsync();

        await using var find = new MySqlCommand("SELECT Name FROM Staff WHERE ID = @id", conn);
        find.Parameters.AddWithValue("@id", id);
        var name = await find.ExecuteScalarAsync() as string;
        if (name == null) return null;

        await using var cmd = new MySqlCommand("DELETE FROM Staff WHERE ID = @id", conn);
        cmd.Parameters.AddWithValue("@id", id);
        await cmd.ExecuteNonQueryAsync();
        return name;
    }

    /// <summary>
    /// データベース管理の編集：ID の行の Name・Mail・Status・Role・PersonalCondition（個人条件）・WeeklyMax / MonthlyMax（回数の上限）・WeekdayNg（曜日別）・Exclude（配分対象外）・ExcludeReason（免除理由）を書き換える
    /// （ID と Password は変えない）。該当する行がなければ false。
    /// </summary>
    public async Task<bool> UpdateAsync(uint id, string name, string mail, string? status, string? role, string? condition,
        int? weeklyMax, int? monthlyMax, string? weekdayNg, bool exclude, string? excludeReason)
    {
        await using var conn = await _db.OpenAsync();

        await using var exists = new MySqlCommand("SELECT COUNT(*) FROM Staff WHERE ID = @id", conn);
        exists.Parameters.AddWithValue("@id", id);
        if (Convert.ToInt64(await exists.ExecuteScalarAsync()) == 0) return false;

        // WeekdayNgTime は曜日別の条件が変わったときだけ今の日時にする（SET は左から順に効くので、WeekdayNg より先に書いて変更前の値と比べる）
        await using var cmd = new MySqlCommand(
            "UPDATE Staff SET Name = @name, Mail = @mail, Status = @status, Role = @role, PersonalCondition = @condition, " +
            "WeeklyMax = @weekly, MonthlyMax = @monthly, WeekdayNgTime = IF(WeekdayNg <=> @weekdayNg, WeekdayNgTime, NOW()), WeekdayNg = @weekdayNg, Exclude = @exclude, ExcludeReason = @reason " +
            "WHERE ID = @id", conn);
        cmd.Parameters.AddWithValue("@name", name);
        cmd.Parameters.AddWithValue("@mail", mail);
        cmd.Parameters.AddWithValue("@status", (object?)status ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@role", (object?)role ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@condition", (object?)condition ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@exclude", exclude ? 1 : 0);
        cmd.Parameters.AddWithValue("@weekly", (object?)weeklyMax ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@monthly", (object?)monthlyMax ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@weekdayNg", (object?)weekdayNg ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@reason", (object?)excludeReason ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@id", id);
        await cmd.ExecuteNonQueryAsync();
        return true;
    }

    /// <summary>
    /// データベース管理のパスワードリセット：ID の行の Password（ハッシュ）を、管理者が決めた初期パスワードに書き換える。
    /// 該当する行がなければ null、あればその行の氏名を返す。
    /// </summary>
    public async Task<string?> ResetPasswordAsync(uint id, string passwordHash)
    {
        await using var conn = await _db.OpenAsync();

        await using var find = new MySqlCommand("SELECT Name FROM Staff WHERE ID = @id", conn);
        find.Parameters.AddWithValue("@id", id);
        if (await find.ExecuteScalarAsync() is not string name) return null;

        await using var cmd = new MySqlCommand("UPDATE Staff SET Password = @pw WHERE ID = @id", conn);
        cmd.Parameters.AddWithValue("@pw", passwordHash);
        cmd.Parameters.AddWithValue("@id", id);
        await cmd.ExecuteNonQueryAsync();
        return name;
    }

    /// <summary>
    /// ログイン画面のパスワード変更：Mail が一致する行の Password（ハッシュ）を書き換える（管理者・一般を問わない）。
    /// 該当する行がなければ false。
    /// </summary>
    public async Task<bool> UpdatePasswordAsync(string mail, string passwordHash)
    {
        await using var conn = await _db.OpenAsync();

        await using var cmd = new MySqlCommand("UPDATE Staff SET Password = @pw WHERE Mail = @mail", conn);
        cmd.Parameters.AddWithValue("@pw", passwordHash);
        cmd.Parameters.AddWithValue("@mail", mail.Trim());
        return await cmd.ExecuteNonQueryAsync() > 0;
    }

    /// <summary>
    /// 氏名の空白をそろえる：前後の空白を除き、全角スペースや連続した空白は半角スペース 1 つにする。
    /// 空白のない氏名に、苗字と名前の区切りを自動で入れることはしない（区切る位置が分からないため）。
    /// </summary>
    public static string NormalizeName(string? name) =>
        System.Text.RegularExpressions.Regex.Replace((name ?? "").Replace('　', ' ').Trim(), " {2,}", " ");
}
