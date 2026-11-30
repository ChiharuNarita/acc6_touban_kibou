using Microsoft.AspNetCore.Identity;

namespace acc6_touban_kibou.Services;

/// <summary>
/// Staff.Password に保存するパスワードのハッシュ化と照合。
/// ASP.NET Core Identity の PasswordHasher（PBKDF2・ソルト付き）の形式で、平文は保存しない。
/// </summary>
public static class PasswordHashing
{
    private static readonly PasswordHasher<object> Hasher = new();
    private static readonly object NoUser = new();

    public static string Hash(string password) => Hasher.HashPassword(NoUser, password);

    public static bool Verify(string? hash, string? password)
    {
        if (string.IsNullOrEmpty(hash) || string.IsNullOrEmpty(password)) return false;
        try
        {
            return Hasher.VerifyHashedPassword(NoUser, hash, password) != PasswordVerificationResult.Failed;
        }
        catch (FormatException)
        {
            // ハッシュ化されていない値などが入っているときは、照合できないので失敗にする
            return false;
        }
    }
}
