using System.Text.RegularExpressions;

namespace acc6_touban_kibou.Services;

/// <summary>
/// メールアドレスの形式チェックと、管理者の判定。
/// ログインする人・氏名・パスワードは、運転当番 DB の Staff テーブル（StaffDirectory）で確認する。
/// </summary>
public static class UserDirectory
{
    // Staff.Role がこの値の職員は、ログイン後に管理者ページへ進む
    public const string AdminRole = "Admin";

    // 「（空白と @ 以外）@（空白と @ 以外）」の形だけを受け付ける。ドメインは問わない
    private static readonly Regex EmailPattern = new(@"^[^@\s]+@[^@\s]+$");

    public static bool IsValidEmail(string? email) =>
        !string.IsNullOrWhiteSpace(email) && email.Trim().Length <= 255 && EmailPattern.IsMatch(email.Trim());

    public static bool IsAdminRole(StaffAccount account) => account.Role == AdminRole;
}
