using System.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using MySqlConnector;
using acc6_touban_kibou.Models;
using acc6_touban_kibou.Services;

namespace acc6_touban_kibou.Controllers;

public class HomeController : Controller
{
    private readonly ILogger<HomeController> _logger;
    private readonly AppStore _store;
    private readonly StaffDirectory _staff;

    public HomeController(ILogger<HomeController> logger, AppStore store, StaffDirectory staff)
    {
        _logger = logger;
        _store = store;
        _staff = staff;
    }

    public IActionResult Index()
    {
        return View(new HomeViewModel
        {
            Notice = _store.GetSettings().Notice,
            Error = TempData["Error"] as string,
            Email = TempData["Email"] as string
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    // 管理者と一般職員で同じログイン。Staff の Mail が一致し、パスワードが Staff.Password のハッシュと一致すればログインできる。
    // Role が Admin の人は管理者ページへ、それ以外の人はシフト希望（カレンダー）へ進む
    public async Task<IActionResult> Login(string? email, string? password)
    {
        if (!UserDirectory.IsValidEmail(email))
            return LoginError("メールアドレスを正しく入力してください。", email);
        if (string.IsNullOrEmpty(password))
            return LoginError("パスワードを入力してください。", email);

        StaffAccount? account;
        try
        {
            account = await _staff.FindAccountByEmailAsync(email!);
        }
        catch (MySqlException ex)
        {
            _logger.LogError(ex, "運転当番 DB に接続できませんでした（{ErrorCode}）", ex.ErrorCode);
            return LoginError(UntenToubanDb.ErrorMessage(ex), email);
        }
        // 登録されていないメールアドレスも、パスワード違いと同じ文面にする（登録の有無を知られないため）
        if (account == null || !PasswordHashing.Verify(account.PasswordHash, password))
            return LoginError("メールアドレスまたはパスワードが違います。", email);

        // 同じブラウザで前に別の人がログインしていた場合に備えて、いったん全部消してから入れ直す
        HttpContext.Session.Clear();
        if (UserDirectory.IsAdminRole(account))
        {
            HttpContext.Session.SetString(SessionKeys.AdminEmail, account.Mail);
            HttpContext.Session.SetString(SessionKeys.AdminName, account.Name);
            return RedirectToAction("Index", "Admin");
        }
        HttpContext.Session.SetString(SessionKeys.Email, account.Mail);
        HttpContext.Session.SetString(SessionKeys.Name, account.Name);
        return RedirectToAction("Index", "Form");
    }

    // パスワード変更（ヘッダーなどから開くモーダルの確認画面で「確定」を押したとき）。
    // 管理者・一般を問わず、現在のパスワードが合っているときだけ、新しいパスワードに書き換える。
    // 終わったら（失敗したときも）モーダルを開いた画面に戻る
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ChangePassword(string? email, string? currentPassword, string? newPassword, string? newPasswordConfirm,
        string? returnUrl)
    {
        // 戻り先はこのサイトの中の URL だけにする
        IActionResult Back() => Url.IsLocalUrl(returnUrl) ? LocalRedirect(returnUrl!) : RedirectToAction(nameof(Index));

        string? error = null;
        if (!UserDirectory.IsValidEmail(email)) error = "メールアドレスを正しく入力してください。";
        else if (string.IsNullOrEmpty(currentPassword)) error = "現在のパスワードを入力してください。";
        else if (string.IsNullOrEmpty(newPassword)) error = "新しいパスワードを入力してください。";
        else if (newPassword.Length > 128) error = "新しいパスワードは 128 文字までにしてください。";
        else if (newPassword != newPasswordConfirm) error = "新しいパスワードと確認用のパスワードが一致しません。";
        if (error != null)
        {
            TempData.SetToast(error, isError: true);
            return Back();
        }

        try
        {
            var account = await _staff.FindAccountByEmailAsync(email!);
            if (account == null || !PasswordHashing.Verify(account.PasswordHash, currentPassword))
            {
                TempData.SetToast("メールアドレスまたは現在のパスワードが違います。", isError: true);
                return Back();
            }
            await _staff.UpdatePasswordAsync(account.Mail, PasswordHashing.Hash(newPassword!));
        }
        catch (MySqlException ex)
        {
            _logger.LogError(ex, "パスワードを変更できませんでした（{ErrorCode}）", ex.ErrorCode);
            TempData.SetToast(UntenToubanDb.ErrorMessage(ex), isError: true);
            return Back();
        }

        _logger.LogInformation("{Email} のパスワードが変更されました", email!.Trim());
        TempData.SetToast("パスワードを変更しました。次回から新しいパスワードでログインしてください。");
        return Back();
    }

    private IActionResult LoginError(string message, string? email)
    {
        TempData["Error"] = message;
        TempData["Email"] = email;
        return RedirectToAction(nameof(Index));
    }

    public IActionResult Logout()
    {
        HttpContext.Session.Clear();
        TempData.SetLogoutToast();
        return RedirectToAction(nameof(Index));
    }

    public IActionResult Privacy()
    {
        return View();
    }

    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error()
    {
        return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
    }
}
