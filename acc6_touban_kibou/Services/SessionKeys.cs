namespace acc6_touban_kibou.Services;

public static class SessionKeys
{
    public const string Email = "Email";
    // ログイン時に Staff テーブルから取った氏名（ShiftRequest.Name に保存する）
    public const string Name = "Name";
    public const string AdminEmail = "AdminEmail";
    // 管理者ログイン時に Staff テーブルから取った氏名（ヘッダーに表示する）
    public const string AdminName = "AdminName";
    // 確認ページから「戻る」でフォームに戻ったときに入力内容を復元するための下書き
    public const string Draft = "Draft";
}
