using MySqlConnector;

namespace acc6_touban_kibou.Services;

/// <summary>
/// 運転当番 DB（pfexp-sql の MariaDB、Acc6UntenTouban）への接続。接続先は appsettings.json の ConnectionStrings:UntenTouban。
/// </summary>
public class UntenToubanDb
{
    private readonly string _connectionString;

    public UntenToubanDb(IConfiguration config)
    {
        _connectionString = config.GetConnectionString("UntenTouban")
            ?? throw new InvalidOperationException("appsettings.json の ConnectionStrings:UntenTouban が設定されていません。");
    }

    public async Task<MySqlConnection> OpenAsync()
    {
        var conn = new MySqlConnection(_connectionString);
        await conn.OpenAsync();
        return conn;
    }

    // 画面を作る途中で同期的に読み書きするとき用（管理者ページの設定 AppStore）
    public MySqlConnection Open()
    {
        var conn = new MySqlConnection(_connectionString);
        conn.Open();
        return conn;
    }

    // 接続できなかった理由ごとに、原因の見当がつく文面にする（ログイン画面に出す）
    public static string ErrorMessage(MySqlException ex) => ex.ErrorCode switch
    {
        MySqlErrorCode.UnableToConnectToHost =>
            "データベースに接続できませんでした（接続先のサーバーに届きません。SSH トンネルが起動しているか確認してください）。",
        MySqlErrorCode.AccessDenied =>
            "データベースに接続できませんでした（ログインが拒否されました。appsettings.json の接続設定を確認してください）。",
        _ => $"データベースに接続できませんでした（エラー {(int)ex.ErrorCode}）。しばらくしてからもう一度お試しください。"
    };
}
