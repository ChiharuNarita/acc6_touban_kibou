using Microsoft.AspNetCore.Mvc;
using MySqlConnector;
using acc6_touban_kibou.Models;
using acc6_touban_kibou.Services;

namespace acc6_touban_kibou.Controllers;

public class AdminController : Controller
{
    private readonly AppStore _store;
    private readonly ShiftRequestStore _requests;
    private readonly StaffDirectory _staff;
    private readonly ILogger<AdminController> _logger;

    public AdminController(AppStore store, ShiftRequestStore requests, StaffDirectory staff, ILogger<AdminController> logger)
    {
        _store = store;
        _requests = requests;
        _staff = staff;
        _logger = logger;
    }

    private string? AdminEmail => HttpContext.Session.GetString(SessionKeys.AdminEmail);

    // ログインは管理者・一般共通のホーム画面（HomeController.Login）で行う。
    // ログインしていないときの戻り先と、以前の「管理者ログイン」のリンク用に、ホームへ転送だけする
    [HttpGet]
    public IActionResult Login()
    {
        if (AdminEmail != null) return RedirectToAction(nameof(Index));
        return RedirectToAction("Index", "Home");
    }

    // year・no を付けると（「過去の記録を見る」で選んだとき）、その期の提出状況を表示する
    public async Task<IActionResult> Index(int? year, int? no)
    {
        var email = AdminEmail;
        if (email == null) return RedirectToAction(nameof(Login));

        // 提出状況は、選んだ期（選んでいなければ今設定されている運転期）の分を DB から読む
        var settings = _store.GetSettings();
        int? viewYear = settings.PeriodYear, viewNo = settings.PeriodNo;
        var isHistory = false;
        if (year is >= 2000 and <= 2099 && no is >= 1 and <= PeriodText.MaxNo
            && !(settings.HasPeriod && year == settings.PeriodYear && no == settings.PeriodNo))
        {
            (viewYear, viewNo, isHistory) = (year, no, true);
        }

        var requests = new List<SubmittedShiftRequest>();
        var historyYears = new List<int>();
        string? requestsError = null;
        try
        {
            if (isHistory || settings.HasPeriod)
                requests = await _requests.GetByPeriodAsync(viewYear!.Value, viewNo!.Value);
            historyYears = await _requests.GetYearsAsync();
        }
        catch (MySqlException ex)
        {
            _logger.LogError(ex, "提出状況を運転当番 DB から読めませんでした（{ErrorCode}）", ex.ErrorCode);
            requestsError = "データベースに接続できないため、提出状況を表示できません。";
        }

        return View(new AdminViewModel
        {
            User = new UserInfo(email, HttpContext.Session.GetString(SessionKeys.AdminName)),
            Settings = settings,
            Requests = requests,
            RequestsError = requestsError,
            YearOptions = YearOptions(settings.PeriodYear),
            ViewYear = viewYear,
            ViewNo = viewNo,
            IsHistory = isHistory,
            HistoryYearOptions = HistoryYearOptions(historyYears, viewYear)
        });
    }

    // 提出状況の CSV（管理者ページに表示している期の分だけ）。Excel で文字化けしないよう BOM 付き UTF-8 にする
    [HttpGet]
    public async Task<IActionResult> ExportCsv(int? year, int? no)
    {
        if (AdminEmail == null) return RedirectToAction(nameof(Login));

        var settings = _store.GetSettings();
        if (year is not (>= 2000 and <= 2099) || no is not (>= 1 and <= PeriodText.MaxNo))
        {
            if (!settings.HasPeriod) return BadRequest("出力する運転期が決まっていません。");
            (year, no) = (settings.PeriodYear, settings.PeriodNo);
        }

        List<SubmittedShiftRequest> requests;
        List<StaffListItem> staff;
        try
        {
            requests = await _requests.GetByPeriodAsync(year!.Value, no!.Value);
            staff = await _staff.GetMembersAsync();
        }
        catch (MySqlException ex)
        {
            _logger.LogError(ex, "CSV 出力のため提出状況を運転当番 DB から読めませんでした（{ErrorCode}）", ex.ErrorCode);
            return StatusCode(StatusCodes.Status503ServiceUnavailable, "データベースに接続できないため、CSV を出力できません。");
        }

        // 入れない日は画面と同じく 1 列にまとめる。シフトは DB と同じ記号で書く（例: 2026/11/1A,2026/11/1C）。
        // 入れるシフトに選んでいないシフトは見ない
        static string Days(SubmittedShiftRequest r)
        {
            var days = ShiftRequestStore.UnavailableTokens(r.UnavailableForShifts(), d => $"{d.Year}/{d.Month}/{d.Day}");
            return days.Count == 0 ? "なし" : string.Join(",", days);
        }
        // カンマ・改行・引用符を含む値に備えて、すべての値を "" で囲む
        static string Csv(IEnumerable<string?> values) =>
            string.Join(",", values.Select(v => "\"" + (v ?? "").Replace("\"", "\"\"") + "\""));

        // 1 行目が列名、2 行目からが 1 人 1 行。列名と Period・Pattern・Unavailable の値は DB と同じ書き方にする
        // （Mail は Staff テーブル、それ以外は ShiftRequest テーブルの列）。
        // 提出した人（新しい順）のあとに、Staff にいてこの期にまだ提出していない人を ID 順に並べる。
        // Pattern は、提出した人は提出された希望（ShiftRequest.Pattern）、まだの人は Staff の担当シフト（Status）。
        // Staff の担当シフトと提出された希望が違っても提出の方を出し、Staff は書き換えない。まだの人の Unavailable 以降は空欄。
        // 配分対象外（Staff.Exclude = 1）の人は、提出していても CSV に出さない
        var excluded = staff.Where(s => s.Exclude).Select(s => s.Name).ToHashSet();
        var sb = new System.Text.StringBuilder();
        sb.Append(Csv(new[] { "Period", "Name", "Mail", "Pattern", "Unavailable", "SubmitTime", "UpdateTime" })).Append("\r\n");
        var period = ShiftRequestStore.PeriodCode(year.Value, no.Value);
        foreach (var r in requests.Where(r => !excluded.Contains(r.Name)))
        {
            sb.Append(Csv(new[]
            {
                period, r.Name, r.Mail, ShiftRequestStore.PatternCode(r.Shifts),
                Days(r),
                r.SubmitTime.ToString("yyyy/MM/dd HH:mm"), r.UpdateTime.ToString("yyyy/MM/dd HH:mm")
            })).Append("\r\n");
        }
        var submitted = requests.Select(r => r.Name).ToHashSet();
        foreach (var s in staff.Where(s => !s.Exclude && !submitted.Contains(s.Name)))
        {
            // Staff の Status「A, B, C」は、ShiftRequest.Pattern と同じ「A,B,C」の書き方にそろえる
            var pattern = ShiftCodes.Format(ShiftCodes.Parse(s.Status));
            sb.Append(Csv(new[] { period, s.Name, s.Mail, pattern, "", "", "" })).Append("\r\n");
        }

        var bytes = new System.Text.UTF8Encoding(true).GetPreamble().Concat(System.Text.Encoding.UTF8.GetBytes(sb.ToString())).ToArray();
        return File(bytes, "text/csv; charset=utf-8", ShiftRequestStore.CsvFileName(year.Value, no.Value));
    }

    // 過去の記録の年の選択肢：提出のある年と、今年までの 5 年分（表示中の年も含める）。新しい年が上
    private static List<int> HistoryYearOptions(List<int> yearsWithRecords, int? viewing)
    {
        var thisYear = DateTime.Today.Year;
        var years = Enumerable.Range(thisYear - 4, 5).Concat(yearsWithRecords);
        if (viewing is int y) years = years.Append(y);
        return years.Distinct().OrderDescending().ToList();
    }

    // 運転期の年の選択肢：今年の 2 年前から 2 年先まで（設定済みの年が範囲外なら含める）
    private static List<int> YearOptions(int? current)
    {
        var thisYear = DateTime.Today.Year;
        var years = Enumerable.Range(thisYear - 2, 5).ToList();
        if (current is int y && !years.Contains(y)) years.Add(y);
        return years.Order().ToList();
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult SaveNotice(string? notice)
    {
        if (AdminEmail == null) return RedirectToAction(nameof(Login));

        var settings = _store.GetSettings();
        settings.Notice = notice?.Trim() ?? "";
        if (!TrySaveSettings(settings)) return RedirectToAction(nameof(Index));
        TempData.SetToast("お知らせを更新しました。");
        return RedirectToAction(nameof(Index));
    }

    // 設定一式を Announcements に 1 行追加する。DB に書けなかったときは赤いトーストを出して false
    private bool TrySaveSettings(SiteSettings settings)
    {
        try
        {
            _store.SaveSettings(settings, AdminEmail);
            return true;
        }
        catch (MySqlException ex)
        {
            _logger.LogError(ex, "お知らせ・受付期間を運転当番 DB に保存できませんでした（{ErrorCode}）", ex.ErrorCode);
            TempData.SetToast("データベースに接続できないため、保存できませんでした。", isError: true);
            return false;
        }
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult SavePeriod(int? periodYear, int? periodNo, string? start, string? end, string? deadline, string? deadlineTime)
    {
        if (AdminEmail == null) return RedirectToAction(nameof(Login));

        var startDate = DateText.ParseIso(start);
        var endDate = DateText.ParseIso(end);
        var deadlineDate = DateText.ParseIso(deadline);
        var deadlineClock = DateText.ParseTime(deadlineTime);
        if (deadlineDate == null && deadlineClock != null)
        {
            TempData.SetToast("提出締切の時刻を入れる場合は、日付も入力してください。", isError: true);
            return RedirectToAction(nameof(Index));
        }
        if (periodYear is not (>= 2000 and <= 2099) || periodNo is not (>= 1 and <= PeriodText.MaxNo))
        {
            TempData.SetToast("運転期の年と期（Ⅰ～Ⅲ）を選んでください。", isError: true);
            return RedirectToAction(nameof(Index));
        }
        if (startDate == null || endDate == null)
        {
            TempData.SetToast("受付期間の開始日と終了日を両方入力してください。", isError: true);
            return RedirectToAction(nameof(Index));
        }
        if (startDate > endDate)
        {
            TempData.SetToast("受付期間の終了日は開始日以降にしてください。", isError: true);
            return RedirectToAction(nameof(Index));
        }

        var settings = _store.GetSettings();
        settings.PeriodYear = periodYear;
        settings.PeriodNo = periodNo;
        settings.PeriodStart = startDate;
        settings.PeriodEnd = endDate;
        // 時刻を入れなければ、締切日の 0:00（今までと同じ）
        settings.Deadline = deadlineDate?.ToDateTime(deadlineClock ?? TimeOnly.MinValue);
        if (!TrySaveSettings(settings)) return RedirectToAction(nameof(Index));
        TempData.SetToast("期間を保存しました。");
        return RedirectToAction(nameof(Index));
    }

    // 募集を開始する：保存済みの運転期・受付期間で、職員のフォームにカレンダーを出す
    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult OpenRecruitment()
    {
        if (AdminEmail == null) return RedirectToAction(nameof(Login));

        var settings = _store.GetSettings();
        if (!settings.HasPeriod)
        {
            TempData.SetToast("運転期と受付期間を保存してから、募集を開始してください。", isError: true);
            return RedirectToAction(nameof(Index));
        }
        settings.IsOpen = true;
        if (!TrySaveSettings(settings)) return RedirectToAction(nameof(Index));
        TempData.SetToast($"{settings.PeriodLabel}のシフト希望の募集を開始しました。");
        return RedirectToAction(nameof(Index));
    }

    // 募集を停止する：職員のフォームにカレンダーを出さない（提出済みのデータは消さない）
    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult StopRecruitment()
    {
        if (AdminEmail == null) return RedirectToAction(nameof(Login));

        var settings = _store.GetSettings();
        settings.IsOpen = false;
        if (!TrySaveSettings(settings)) return RedirectToAction(nameof(Index));
        TempData.SetToast("シフト希望の募集を停止しました。");
        return RedirectToAction(nameof(Index));
    }

    // 管理者自身のシフト希望を提出する：管理者のメールアドレスで Staff を引き、一般のログインと同じ状態にしてフォームを開く
    // （管理者のログインは残すので、送信後は管理者ページに戻る）
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ShiftForm()
    {
        var email = AdminEmail;
        if (email == null) return RedirectToAction(nameof(Login));

        StaffMember? staff;
        try
        {
            staff = await _staff.FindByEmailAsync(email);
        }
        catch (MySqlException ex)
        {
            _logger.LogError(ex, "運転当番 DB に接続できませんでした（{ErrorCode}）", ex.ErrorCode);
            TempData.SetToast("データベースに接続できないため、シフト希望のフォームを開けません。", isError: true);
            return RedirectToAction(nameof(Index));
        }
        if (staff == null)
        {
            TempData.SetToast("このメールアドレスは職員（Staff）に登録されていないため、シフト希望を提出できません。", isError: true);
            return RedirectToAction(nameof(Index));
        }

        HttpContext.Session.SetString(SessionKeys.Email, staff.Mail);
        HttpContext.Session.SetString(SessionKeys.Name, staff.Name);
        HttpContext.Session.Remove(SessionKeys.Draft);
        return RedirectToAction("Index", "Form");
    }

    // データベース管理：Staff テーブルの中身（Password 以外）を表で見る。編集（配分対象外の切り替えを含む）・新規登録・削除・パスワードリセットはここから
    public async Task<IActionResult> Staff()
    {
        var email = AdminEmail;
        if (email == null) return RedirectToAction(nameof(Login));

        StaffTable? table = null;
        string? error = null;
        try
        {
            table = await _staff.GetTableAsync();
        }
        catch (MySqlException ex)
        {
            _logger.LogError(ex, "Staff テーブルを運転当番 DB から読めませんでした（{ErrorCode}）", ex.ErrorCode);
            error = UntenToubanDb.ErrorMessage(ex);
        }

        return View(new StaffViewModel
        {
            User = new UserInfo(email, HttpContext.Session.GetString(SessionKeys.AdminName)),
            Table = table,
            Error = error
        });
    }

    // データベース管理の編集：モーダルの確認画面で「確定」を押したときに、Staff の 1 行を書き換える（配分対象外の切り替えもここ）
    [HttpPost]
    [ValidateAntiForgeryToken]
    // パスワードはここでは変えない（本人がログイン画面の「パスワード変更」で変える）
    public async Task<IActionResult> UpdateStaff(uint id, string? name, string? mail, bool statusA, bool statusB, bool statusC, string? role, bool exclude)
    {
        var adminEmail = AdminEmail;
        if (adminEmail == null) return RedirectToAction(nameof(Login));

        var (newName, newMail, newStatus, newRole, error) = ReadStaffInput(name, mail, statusA, statusB, statusC, role);
        if (error != null)
        {
            TempData.SetToast(error, isError: true);
            return RedirectToAction(nameof(Staff));
        }

        try
        {
            if (await _staff.MailUsedByOtherAsync(id, newMail))
            {
                TempData.SetToast("このメールアドレスは、ほかの職員がすでに使っています。", isError: true);
                return RedirectToAction(nameof(Staff));
            }

            // 自分の行で管理者を外すと、次から管理者ページに入れなくなるので止める
            var isSelf = await _staff.GetIdByEmailAsync(adminEmail) == id;
            if (isSelf && newRole != UserDirectory.AdminRole)
            {
                TempData.SetToast("ログイン中の管理者自身の権限は、管理者から変更できません。", isError: true);
                return RedirectToAction(nameof(Staff));
            }

            if (!await _staff.UpdateAsync(id, newName, newMail, newStatus, newRole, exclude))
            {
                TempData.SetToast($"ID {id} の職員が見つかりませんでした。", isError: true);
                return RedirectToAction(nameof(Staff));
            }

            // 自分の行を書き換えたときは、ヘッダーの氏名・メールアドレスも新しい値にする
            if (isSelf)
            {
                HttpContext.Session.SetString(SessionKeys.AdminEmail, newMail);
                HttpContext.Session.SetString(SessionKeys.AdminName, newName);
            }
        }
        catch (MySqlException ex)
        {
            _logger.LogError(ex, "Staff テーブルを更新できませんでした（{ErrorCode}）", ex.ErrorCode);
            TempData.SetToast(UntenToubanDb.ErrorMessage(ex), isError: true);
            return RedirectToAction(nameof(Staff));
        }

        _logger.LogInformation("Staff ID {Id} を {Admin} が更新しました", id, adminEmail);
        TempData.SetToast($"ID {id}（{newName}）の情報を更新しました。");
        return RedirectToAction(nameof(Staff));
    }

    // データベース管理の新規登録：モーダルの確認画面で「確定」を押したときに、Staff に 1 行追加する（ID は通し番号の続き）
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateStaff(string? name, string? mail, bool statusA, bool statusB, bool statusC, string? role, bool exclude,
        string? initialPassword, string? initialPasswordConfirm)
    {
        var adminEmail = AdminEmail;
        if (adminEmail == null) return RedirectToAction(nameof(Login));

        var (newName, newMail, newStatus, newRole, error) = ReadStaffInput(name, mail, statusA, statusB, statusC, role);
        // 管理者・一般を問わず全員パスワードでログインするので、新規登録では必ず初期パスワードを決める
        error ??= InitialPasswordError(initialPassword, initialPasswordConfirm);
        if (error != null)
        {
            TempData.SetToast(error, isError: true);
            return RedirectToAction(nameof(Staff));
        }

        ulong newId;
        try
        {
            if (await _staff.MailUsedByOtherAsync(0, newMail))
            {
                TempData.SetToast("このメールアドレスは、ほかの職員がすでに使っています。", isError: true);
                return RedirectToAction(nameof(Staff));
            }
            newId = await _staff.InsertAsync(newName, newMail, newStatus, newRole, exclude, PasswordHashing.Hash(initialPassword!));
        }
        catch (MySqlException ex)
        {
            _logger.LogError(ex, "Staff テーブルに登録できませんでした（{ErrorCode}）", ex.ErrorCode);
            TempData.SetToast(UntenToubanDb.ErrorMessage(ex), isError: true);
            return RedirectToAction(nameof(Staff));
        }

        _logger.LogInformation("Staff ID {Id} を {Admin} が新規登録しました", newId, adminEmail);
        TempData.SetToast($"ID {newId}（{newName}）を登録しました。");
        return RedirectToAction(nameof(Staff));
    }

    // データベース管理の削除：編集モーダルの「このユーザーを削除」→ 確認画面で「削除」を押したときに、Staff から 1 行削除する
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteStaff(uint id)
    {
        var adminEmail = AdminEmail;
        if (adminEmail == null) return RedirectToAction(nameof(Login));

        string? deletedName;
        try
        {
            // ログイン中の管理者自身を消すと、管理者ページに入れなくなるので止める
            if (await _staff.GetIdByEmailAsync(adminEmail) == id)
            {
                TempData.SetToast("ログイン中の管理者自身は削除できません。", isError: true);
                return RedirectToAction(nameof(Staff));
            }
            deletedName = await _staff.DeleteAsync(id);
        }
        catch (MySqlException ex)
        {
            _logger.LogError(ex, "Staff テーブルから削除できませんでした（{ErrorCode}）", ex.ErrorCode);
            TempData.SetToast(UntenToubanDb.ErrorMessage(ex), isError: true);
            return RedirectToAction(nameof(Staff));
        }

        if (deletedName == null)
        {
            TempData.SetToast($"ID {id} の職員が見つかりませんでした。", isError: true);
            return RedirectToAction(nameof(Staff));
        }
        _logger.LogInformation("Staff ID {Id}（{Name}）を {Admin} が削除しました", id, deletedName, adminEmail);
        TempData.SetRedToast($"ID {id}（{deletedName}）を削除しました。");
        return RedirectToAction(nameof(Staff));
    }

    // データベース管理のパスワードリセット：モーダルの確認画面で「確定」を押したときに、その職員のパスワードを初期パスワードにする。
    // 管理者としてログインしていれば、ほかの認証はしない
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ResetPassword(uint id, string? newPassword, string? newPasswordConfirm)
    {
        var adminEmail = AdminEmail;
        if (adminEmail == null) return RedirectToAction(nameof(Login));

        if (InitialPasswordError(newPassword, newPasswordConfirm) is string error)
        {
            TempData.SetToast(error, isError: true);
            return RedirectToAction(nameof(Staff));
        }

        string? name;
        try
        {
            name = await _staff.ResetPasswordAsync(id, PasswordHashing.Hash(newPassword!));
        }
        catch (MySqlException ex)
        {
            _logger.LogError(ex, "パスワードをリセットできませんでした（{ErrorCode}）", ex.ErrorCode);
            TempData.SetToast(UntenToubanDb.ErrorMessage(ex), isError: true);
            return RedirectToAction(nameof(Staff));
        }

        if (name == null)
        {
            TempData.SetToast($"ID {id} の職員が見つかりませんでした。", isError: true);
            return RedirectToAction(nameof(Staff));
        }
        _logger.LogInformation("Staff ID {Id}（{Name}）のパスワードを {Admin} がリセットしました", id, name, adminEmail);
        TempData.SetToast($"ID {id}（{name}）のパスワードを初期パスワードにリセットしました。");
        return RedirectToAction(nameof(Staff));
    }

    // 編集・新規登録の入力をそろえて確かめる。
    // Name は全角スペースや連続した空白を半角スペース 1 つに、Status はチェックした記号を「, 」区切り（例 "A"・"A, B"・"A, B, C"。
    // 1 つもなしは不可）、Role は「一般」→ NULL・「管理者」→ "Admin"
    private static (string Name, string Mail, string? Status, string? Role, string? Error) ReadStaffInput(
        string? name, string? mail, bool statusA, bool statusB, bool statusC, string? role)
    {
        var newName = StaffDirectory.NormalizeName(name);
        var newMail = mail?.Trim() ?? "";
        var codes = new[] { (statusA, "A"), (statusB, "B"), (statusC, "C") }.Where(t => t.Item1).Select(t => t.Item2).ToList();
        var newStatus = codes.Count == 0 ? null : string.Join(", ", codes);
        var newRole = string.IsNullOrEmpty(role) ? null : role;

        string? error = null;
        if (newName.Length == 0 || newName.Length > 255) error = "氏名を入力してください（255 文字まで）。";
        else if (!UserDirectory.IsValidEmail(newMail)) error = "メールアドレスを正しく入力してください。";
        else if (newStatus == null) error = "担当シフトを選んでください。";
        else if (newRole != null && newRole != UserDirectory.AdminRole) error = "権限は「一般」か「管理者」を選んでください。";
        return (newName, newMail, newStatus, newRole, error);
    }

    private static string? InitialPasswordError(string? password, string? confirm)
    {
        if (string.IsNullOrEmpty(password)) return "初期パスワードを入力してください。";
        if (password.Length > 128) return "初期パスワードは 128 文字までにしてください。";
        if (password != confirm) return "初期パスワードと確認用のパスワードが一致しません。";
        return null;
    }

    public IActionResult Logout()
    {
        HttpContext.Session.Remove(SessionKeys.AdminEmail);
        HttpContext.Session.Remove(SessionKeys.AdminName);
        TempData.SetLogoutToast();
        return RedirectToAction("Index", "Home");
    }
}
