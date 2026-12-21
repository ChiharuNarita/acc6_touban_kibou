using MySqlConnector;

namespace acc6_touban_kibou.Services;

public record StaffMember(string Name, string Mail);

// 職員の一覧（Status は担当シフト「A」または「A, B」、Exclude は配分対象外 = シフト配分に含めない、
// WeeklyMax・MonthlyMax は週・月の回数の上限で、上限なしは null。Condition は「休日なし」と曜日別の NG、
// ShiftMax はシフト別の期全体の上限、StatusChanges は担当シフトを変えた日時）
public record StaffListItem(string Name, string Mail, string? Status, bool Exclude, int? WeeklyMax, int? MonthlyMax, Models.StaffCondition Condition, Models.ShiftLimits ShiftMax,
    Models.StatusChanges StatusChanges);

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
    /// Staff の全員の氏名・メールアドレス・担当シフト（Status）・配分対象外（Exclude）・回数の上限（WeeklyMax / MonthlyMax / ShiftPeriodMax）・
    /// 入れない日の条件（PersonalCondition の「休日なし」と WeekdayNg）を ID 順に返す
    /// （提出状況の CSV と配分で、まだ提出していない人を担当シフト付きで並べ、配分対象外の人を除き、上限と条件を反映するのに使う）。
    /// </summary>
    public async Task<List<StaffListItem>> GetMembersAsync()
    {
        await using var conn = await _db.OpenAsync();

        var shiftMax = await HasShiftPeriodMaxAsync(conn) ? "ShiftPeriodMax" : "NULL";
        var statusTimes = await HasColumnAsync("StatusTimes", conn) ? "StatusTimes" : "NULL";
        await using var cmd = new MySqlCommand($"SELECT Name, Mail, Status, Exclude, WeeklyMax, MonthlyMax, PersonalCondition, WeekdayNg, WeekdayNgTime, {shiftMax}, {statusTimes} FROM Staff ORDER BY ID", conn);
        var list = new List<StaffListItem>();
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
            list.Add(new StaffListItem(reader.GetString(0), reader.GetString(1).Trim(),
                reader.IsDBNull(2) ? null : reader.GetString(2), Convert.ToInt32(reader.GetValue(3)) != 0,
                reader.IsDBNull(4) ? null : Convert.ToInt32(reader.GetValue(4)),
                reader.IsDBNull(5) ? null : Convert.ToInt32(reader.GetValue(5)),
                new Models.StaffCondition(reader.IsDBNull(6) ? null : reader.GetString(6), reader.IsDBNull(7) ? null : reader.GetString(7),
                    reader.IsDBNull(8) ? null : reader.GetDateTime(8)),
                Models.ShiftLimits.Parse(reader.IsDBNull(9) ? null : reader.GetString(9)),
                new Models.StatusChanges(reader.IsDBNull(2) ? null : reader.GetString(2), reader.IsDBNull(10) ? null : reader.GetString(10))));
        return list;
    }

    // あとから追加した列（ShiftPeriodMax・DetailUserTime・StatusTimes）があるか。Database の SQL を実行するまではない。あると分かったら、あとは調べない。
    // ない間は、値なしとして読み、書き込みではその列に触れない
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, bool> _knownColumns = new();
    private async Task<bool> HasColumnAsync(string column, MySqlConnection conn, MySqlTransaction? tx = null)
    {
        if (_knownColumns.ContainsKey(column)) return true;
        await using var cmd = new MySqlCommand(
            "SELECT COUNT(*) FROM information_schema.COLUMNS WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'Staff' AND COLUMN_NAME = @column", conn, tx);
        cmd.Parameters.AddWithValue("@column", column);
        if (Convert.ToInt64(await cmd.ExecuteScalarAsync()) == 0) return false;
        _knownColumns[column] = true;
        return true;
    }
    private Task<bool> HasShiftPeriodMaxAsync(MySqlConnection conn, MySqlTransaction? tx = null) => HasColumnAsync("ShiftPeriodMax", conn, tx);

    // 詳細設定の書き込みで、DetailUserTime（本人が変えた日時）をどうするか。詳細設定のどれかが変わるときだけ changed の値にし、変わらなければそのまま。
    // SET は左から順に効くので、変更前の値と比べられるよう、必ず SET の最初に置く
    private async Task<string> DetailUserTimeSetAsync(MySqlConnection conn, bool hasShiftMax, string changed) =>
        !await HasColumnAsync("DetailUserTime", conn) ? "" :
            "DetailUserTime = IF(WeeklyMax <=> @weekly AND MonthlyMax <=> @monthly AND WeekdayNg <=> @weekdayNg" +
            (hasShiftMax ? " AND ShiftPeriodMax <=> @shiftMax" : "") + $", DetailUserTime, {changed}), ";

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
    /// Mail が一致する職員の、担当シフトを変えた日時と、入れない日の条件（いなければ null）。提出済みの人の画面に、提出より後の担当シフトの変更を反映するのに使う。
    /// </summary>
    public async Task<(Models.StatusChanges Changes, Models.StaffCondition Condition)?> GetStatusChangesByEmailAsync(string email)
    {
        await using var conn = await _db.OpenAsync();

        if (!await HasColumnAsync("StatusTimes", conn)) return null;
        await using var cmd = new MySqlCommand("SELECT Status, StatusTimes, PersonalCondition, WeekdayNg, WeekdayNgTime FROM Staff WHERE Mail = @mail LIMIT 1", conn);
        cmd.Parameters.AddWithValue("@mail", email.Trim());
        await using var reader = await cmd.ExecuteReaderAsync();
        if (!await reader.ReadAsync()) return null;
        string? Text(int i) => reader.IsDBNull(i) ? null : reader.GetString(i);
        return (new Models.StatusChanges(Text(0), Text(1)), new Models.StaffCondition(Text(2), Text(3), reader.IsDBNull(4) ? null : reader.GetDateTime(4)));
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
    /// Mail が一致する職員の詳細設定（いなければ null）と、シフト別の上限の列が DB にあるか。職員が自分のシフト希望の画面で見て編集するのに使う。
    /// </summary>
    public async Task<(Models.StaffDetail? Detail, bool HasShiftMax)> GetDetailByEmailAsync(string email)
    {
        await using var conn = await _db.OpenAsync();

        var hasShiftMax = await HasShiftPeriodMaxAsync(conn);
        await using var cmd = new MySqlCommand(
            $"SELECT WeeklyMax, MonthlyMax, {(hasShiftMax ? "ShiftPeriodMax" : "NULL")}, WeekdayNg FROM Staff WHERE Mail = @mail LIMIT 1", conn);
        cmd.Parameters.AddWithValue("@mail", email.Trim());
        await using var reader = await cmd.ExecuteReaderAsync();
        if (!await reader.ReadAsync()) return (null, hasShiftMax);
        return (new Models.StaffDetail(
            reader.IsDBNull(0) ? null : Convert.ToInt32(reader.GetValue(0)), reader.IsDBNull(1) ? null : Convert.ToInt32(reader.GetValue(1)),
            reader.IsDBNull(2) ? null : reader.GetString(2), reader.IsDBNull(3) ? null : reader.GetString(3)), hasShiftMax);
    }

    /// <summary>
    /// 職員が自分で保存した詳細設定を、Mail が一致する行に書く（ほかの列には触れない）。該当する行がなければ false。
    /// WeekdayNgTime は、データベース管理の編集（UpdateAsync）と同じく、曜日別の条件が変わったときだけ今の日時にする。
    /// 詳細設定のどれかが変わったら、DetailUserTime（本人が変えた日時）を今の日時にする。
    /// </summary>
    public async Task<bool> UpdateDetailByEmailAsync(string email, Models.StaffDetail detail)
    {
        await using var conn = await _db.OpenAsync();

        await using var exists = new MySqlCommand("SELECT COUNT(*) FROM Staff WHERE Mail = @mail", conn);
        exists.Parameters.AddWithValue("@mail", email.Trim());
        if (Convert.ToInt64(await exists.ExecuteScalarAsync()) == 0) return false;

        var shiftSet = await HasShiftPeriodMaxAsync(conn) ? "ShiftPeriodMax = @shiftMax, " : "";
        var userTimeSet = await DetailUserTimeSetAsync(conn, shiftSet.Length > 0, "NOW()");
        await using var cmd = new MySqlCommand(
            "UPDATE Staff SET " + userTimeSet + shiftSet + "WeeklyMax = @weekly, MonthlyMax = @monthly, " +
            "WeekdayNgTime = IF(WeekdayNg <=> @weekdayNg, WeekdayNgTime, NOW()), WeekdayNg = @weekdayNg WHERE Mail = @mail LIMIT 1", conn);
        if (shiftSet.Length > 0) cmd.Parameters.AddWithValue("@shiftMax", (object?)detail.ShiftPeriodMax ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@weekly", (object?)detail.WeeklyMax ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@monthly", (object?)detail.MonthlyMax ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@weekdayNg", (object?)detail.WeekdayNg ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@mail", email.Trim());
        await cmd.ExecuteNonQueryAsync();
        return true;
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
        int? weeklyMax, int? monthlyMax, string? shiftPeriodMax, string? weekdayNg, bool exclude, string? excludeReason, string passwordHash)
    {
        await using var conn = await _db.OpenAsync();
        // 同時に登録されても同じ ID にならないよう、最大 ID の読み出しから追加までを 1 つのトランザクションにする
        await using var tx = await conn.BeginTransactionAsync();

        await using var max = new MySqlCommand("SELECT COALESCE(MAX(ID), 0) FROM Staff FOR UPDATE", conn, tx);
        var newId = Convert.ToUInt64(await max.ExecuteScalarAsync()) + 1;

        var (shiftColumn, shiftValue) = await HasShiftPeriodMaxAsync(conn, tx) ? (", ShiftPeriodMax", ", @shiftMax") : ("", "");
        await using var cmd = new MySqlCommand(
            $"INSERT INTO Staff (ID, Name, Mail, Status, Role, PersonalCondition, WeeklyMax, MonthlyMax{shiftColumn}, WeekdayNg, WeekdayNgTime, Exclude, ExcludeReason, Password) " +
            $"VALUES (@id, @name, @mail, @status, @role, @condition, @weekly, @monthly{shiftValue}, @weekdayNg, IF(@weekdayNg IS NULL, NULL, NOW()), @exclude, @reason, @pw)", conn, tx);
        if (shiftColumn.Length > 0) cmd.Parameters.AddWithValue("@shiftMax", (object?)shiftPeriodMax ?? DBNull.Value);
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
    /// データベース管理の編集：ID の行の Name・Mail・Status・Role・PersonalCondition（個人条件）・WeeklyMax / MonthlyMax / ShiftPeriodMax（回数の上限）・WeekdayNg（曜日別）・Exclude（配分対象外）・ExcludeReason（免除理由）を書き換える
    /// （ID と Password は変えない）。該当する行がなければ false。
    /// </summary>
    public async Task<bool> UpdateAsync(uint id, string name, string mail, string? status, string? role, string? condition,
        int? weeklyMax, int? monthlyMax, string? shiftPeriodMax, string? weekdayNg, bool exclude, string? excludeReason)
    {
        await using var conn = await _db.OpenAsync();

        await using var exists = new MySqlCommand("SELECT COUNT(*) FROM Staff WHERE ID = @id", conn);
        exists.Parameters.AddWithValue("@id", id);
        if (Convert.ToInt64(await exists.ExecuteScalarAsync()) == 0) return false;

        // 担当シフトが変わったら、変わったシフトの日時を記録する（提出の日時と比べるので、日時は DB の時計で決める）
        var hasStatusTimes = await HasColumnAsync("StatusTimes", conn);
        string? statusTimes = null;
        if (hasStatusTimes)
        {
            await using var old = new MySqlCommand("SELECT Status, StatusTimes, NOW() FROM Staff WHERE ID = @id", conn);
            old.Parameters.AddWithValue("@id", id);
            await using var reader = await old.ExecuteReaderAsync();
            if (!await reader.ReadAsync()) return false;
            statusTimes = new Models.StatusChanges(reader.IsDBNull(0) ? null : reader.GetString(0), reader.IsDBNull(1) ? null : reader.GetString(1))
                .After(status, reader.GetDateTime(2));
        }

        // WeekdayNgTime は曜日別の条件が変わったときだけ今の日時にする（SET は左から順に効くので、WeekdayNg より先に書いて変更前の値と比べる）
        // 管理者が詳細設定を変えたら、本人が変えた日時は消す（詳細設定以外の編集では残す）
        var shiftSet = await HasShiftPeriodMaxAsync(conn) ? "ShiftPeriodMax = @shiftMax, " : "";
        var userTimeSet = await DetailUserTimeSetAsync(conn, shiftSet.Length > 0, "NULL");
        await using var cmd = new MySqlCommand(
            "UPDATE Staff SET " + userTimeSet + "Name = @name, Mail = @mail, Status = @status, Role = @role, PersonalCondition = @condition, " + shiftSet + (hasStatusTimes ? "StatusTimes = @statusTimes, " : "") +
            "WeeklyMax = @weekly, MonthlyMax = @monthly, WeekdayNgTime = IF(WeekdayNg <=> @weekdayNg, WeekdayNgTime, NOW()), WeekdayNg = @weekdayNg, Exclude = @exclude, ExcludeReason = @reason " +
            "WHERE ID = @id", conn);
        if (shiftSet.Length > 0) cmd.Parameters.AddWithValue("@shiftMax", (object?)shiftPeriodMax ?? DBNull.Value);
        if (hasStatusTimes) cmd.Parameters.AddWithValue("@statusTimes", (object?)statusTimes ?? DBNull.Value);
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
