using Microsoft.AspNetCore.Mvc;
using MySqlConnector;
using acc6_touban_kibou.Allocation;
using acc6_touban_kibou.Models;
using acc6_touban_kibou.Services;
using StaffMember = acc6_touban_kibou.Services.StaffMember;

namespace acc6_touban_kibou.Controllers;

public class AdminController : Controller
{
    private readonly AppStore _store;
    private readonly ShiftRequestStore _requests;
    private readonly StaffDirectory _staff;
    private readonly PatrolShiftStore _patrol;
    private readonly AllocationStore _allocations;
    private readonly AllocationRunner _allocator;
    private readonly ILogger<AdminController> _logger;

    public AdminController(AppStore store, ShiftRequestStore requests, StaffDirectory staff, PatrolShiftStore patrol,
        AllocationStore allocations, AllocationRunner allocator, ILogger<AdminController> logger)
    {
        _store = store;
        _requests = requests;
        _staff = staff;
        _patrol = patrol;
        _allocations = allocations;
        _allocator = allocator;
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

        // パトロールシフトは、提出状況の一番上に出し（今の期だけ）、各人の入れない日にも重ねる（過去の記録も）
        var patrolShifts = new List<PatrolShift>();
        var staff = new List<StaffListItem>();
        string? patrolError = null;
        if (requestsError == null && (isHistory || settings.HasPeriod))
        {
            try
            {
                patrolShifts = await GetPatrolsAsync(settings, viewYear!.Value, viewNo!.Value);
                if (patrolShifts.Count > 0) staff = await _staff.GetMembersAsync();
            }
            catch (MySqlException ex)
            {
                _logger.LogError(ex, "パトロールシフトを運転当番 DB から読めませんでした（{ErrorCode}）", ex.ErrorCode);
                patrolError = PatrolErrorMessage(ex);
            }
        }

        return View(new AdminViewModel
        {
            User = new UserInfo(email, HttpContext.Session.GetString(SessionKeys.AdminName)),
            Settings = settings,
            Requests = requests,
            Rows = RequestRow.Build(requests, patrolShifts, staff),
            RequestsError = requestsError,
            PatrolShifts = patrolShifts,
            PatrolError = patrolError,
            YearOptions = YearOptions(settings.PeriodYear),
            ViewYear = viewYear,
            ViewNo = viewNo,
            IsHistory = isHistory,
            HasAllocation = viewYear is int ay && viewNo is int an && _allocations.Exists(ay, an),
            HistoryYearOptions = HistoryYearOptions(historyYears, viewYear)
        });
    }

    // その期の受付期間のパトロールシフト。今の期は保存されている設定の期間、過去の期は Announcements に残っている期間で探す
    private async Task<List<PatrolShift>> GetPatrolsAsync(SiteSettings settings, int year, int no) =>
        await GetRangeAsync(settings, year, no) is var (start, end) ? await _patrol.GetRangeAsync(start, end) : new List<PatrolShift>();

    // その期の受付期間（過去の期で、期間の記録がなければ null）
    private async Task<(DateOnly Start, DateOnly End)?> GetRangeAsync(SiteSettings settings, int year, int no) =>
        settings.HasPeriod && settings.PeriodYear == year && settings.PeriodNo == no
            ? (settings.PeriodStart!.Value, settings.PeriodEnd!.Value)
            : await _store.GetPeriodRangeAsync(year, no);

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

        string csv;
        try
        {
            csv = await BuildRequestCsvAsync(settings, year!.Value, no!.Value);
        }
        catch (MySqlException ex)
        {
            _logger.LogError(ex, "CSV 出力のため提出状況を運転当番 DB から読めませんでした（{ErrorCode}）", ex.ErrorCode);
            return StatusCode(StatusCodes.Status503ServiceUnavailable, "データベースに接続できないため、CSV を出力できません。");
        }
        return File(BomUtf8(csv), "text/csv; charset=utf-8", ShiftRequestStore.CsvFileName(year.Value, no.Value));
    }

    private static byte[] BomUtf8(string text) =>
        new System.Text.UTF8Encoding(true).GetPreamble().Concat(System.Text.Encoding.UTF8.GetBytes(text)).ToArray();

    // その期の提出・職員・パトロールシフト（CSV と、配分結果の照合で使う）
    private async Task<(List<SubmittedShiftRequest> Requests, List<StaffListItem> Staff, List<PatrolShift> Patrols)> LoadRequestDataAsync(
        SiteSettings settings, int year, int no) =>
        (await _requests.GetByPeriodAsync(year, no), await _staff.GetMembersAsync(), await GetPatrolsAsync(settings, year, no));

    // 提出状況の CSV の中身。「CSVで出力」と「配分する」で同じものを使う（CSV を出力して配分アプリに読み込ませたときと、同じ条件で配分するため）
    private async Task<string> BuildRequestCsvAsync(SiteSettings settings, int year, int no)
    {
        var (requests, staff, patrols) = await LoadRequestDataAsync(settings, year, no);
        var range = await GetRangeAsync(settings, year, no);

        // 入れない日は画面と同じく 1 列にまとめる。シフトは DB と同じ記号で書く（例: 2026/11/1A,2026/11/2AC）。A・B・C すべてに入れない日は日付だけ（例: 2026/11/1）。
        // 入れるシフトに選んでいないシフトは見ない。パトロールの日も丸一日入れないので日付だけを加える
        static string Days(RequestRow r)
        {
            var days = r.DayTexts(d => $"{d.Year}/{d.Month}/{d.Day}").Select(t => t.Text).ToList();
            return days.Count == 0 ? "なし" : string.Join(",", days);
        }
        // カンマ・改行・引用符を含む値に備えて、すべての値を "" で囲む
        static string Csv(IEnumerable<string?> values) =>
            string.Join(",", values.Select(v => "\"" + (v ?? "").Replace("\"", "\"\"") + "\""));

        // 1 行目が列名、2 行目からが 1 人 1 行。列名と Period・Pattern・Unavailable の値は DB と同じ書き方にする
        // （Mail は Staff テーブル、それ以外は ShiftRequest テーブルの列）。
        // 提出した人（新しい順）のあとに、Staff にいてこの期にまだ提出していない人を ID 順に並べる。
        // Pattern は、提出した人は提出された希望（ShiftRequest.Pattern）、まだの人は Staff の担当シフト（Status）。
        // Staff の担当シフトと提出された希望が違っても提出の方を出し、Staff は書き換えない。
        // Unavailable には、パトロールの日と、登録された「土日なし」「祝日なし」・曜日別の NG の日も入れる（まだ提出していない人だけ。提出した人は、条件を変えたのが提出の前でも後でも本人の提出を優先して足さない）。
        // まだの人は、入れない日がなければ空欄、SubmitTime 以降も空欄。
        // 配分対象外（Staff.Exclude = 1）の人は、提出していても CSV に出さない
        // WeeklyMax・MonthlyMax は Staff の「週何回まで」「月何回まで」、ShiftMonthlyMax はシフト別の月あたりの上限（例 A1,C2）。どれも配分で使い、上限なしは空欄
        var limits = staff.GroupBy(s => s.Name).ToDictionary(g => g.Key, g => (Weekly: g.First().WeeklyMax?.ToString(), Monthly: g.First().MonthlyMax?.ToString(), Shift: g.First().ShiftMax.Format()));
        var sb = new System.Text.StringBuilder();
        sb.Append(Csv(new[] { "Period", "Name", "Mail", "Pattern", "Unavailable", "SubmitTime", "UpdateTime", "WeeklyMax", "MonthlyMax", "ShiftMonthlyMax" })).Append("\r\n");
        var period = ShiftRequestStore.PeriodCode(year, no);
        foreach (var r in RequestRow.BuildForAllocation(requests, patrols, staff, range))
        {
            var days = Days(r);
            if (r.UpdateTime == null && days == "なし") days = "";
            limits.TryGetValue(r.Name, out var limit);
            sb.Append(Csv(new[]
            {
                period, r.Name, r.Mail, ShiftRequestStore.PatternCode(r.Shifts),
                days,
                r.SubmitTime?.ToString("yyyy/MM/dd HH:mm"), r.UpdateTime?.ToString("yyyy/MM/dd HH:mm"),
                limit.Weekly, limit.Monthly, limit.Shift
            })).Append("\r\n");
        }

        return sb.ToString();
    }

    // 前回・前々回の結果 CSV の大きさの上限（1 期分で数 KB なので十分に大きい）
    private const long MaxResultCsvBytes = 1024 * 1024;

    // 「配分する」：今の期の提出状況で配分を始める。計算は裏で動かし、allocation.js が AllocateStatus で終わりを確かめる
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Allocate(int gapDays, IFormFile? prev, IFormFile? prev2)
    {
        var email = AdminEmail;
        if (email == null) return LoginExpired();

        var settings = _store.GetSettings();
        if (!settings.HasPeriod)
            return BadRequest(new { message = "運転期と運転期間を保存してから配分してください。" });
        if (gapDays is not (>= 1 and <= 90))
            return BadRequest(new { message = "最小割当間隔は 1～90 日で入力してください。" });
        if (prev?.Length > MaxResultCsvBytes || prev2?.Length > MaxResultCsvBytes)
            return BadRequest(new { message = "結果 CSV のファイルが大きすぎます。選んだファイルを確認してください。" });

        var (year, no) = (settings.PeriodYear!.Value, settings.PeriodNo!.Value);
        string csv;
        Dictionary<string, string> displayNames;
        try
        {
            csv = await BuildRequestCsvAsync(settings, year, no);
            // シフト表と結果 CSV は表示名で出す（配分の計算・照合は氏名のまま）
            displayNames = (await _staff.GetMembersAsync()).Where(s => !string.IsNullOrWhiteSpace(s.DisplayName))
                .GroupBy(s => s.Name).ToDictionary(g => g.Key, g => g.First().DisplayName!.Trim());
        }
        catch (MySqlException ex)
        {
            _logger.LogError(ex, "配分のため提出状況を運転当番 DB から読めませんでした（{ErrorCode}）", ex.ErrorCode);
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new { message = UntenToubanDb.ErrorMessage(ex) });
        }

        var id = _allocator.TryStart(new AllocationInput(year, no, settings.PeriodStart!.Value, settings.PeriodEnd!.Value, gapDays, csv,
            await ReadResultFileAsync(prev), await ReadResultFileAsync(prev2), email, displayNames));
        if (id == null) return Conflict(new { message = "ほかの配分が動いています。終わってからもう一度お試しください。" });
        _logger.LogInformation("{Year}_{No} の配分を {Admin} が始めました", year, no, email);
        return Json(new { id });
    }

    private static async Task<AllocationFile?> ReadResultFileAsync(IFormFile? file)
    {
        if (file == null || file.Length == 0) return null;
        using var ms = new MemoryStream();
        await file.CopyToAsync(ms);
        return new AllocationFile(Path.GetFileName(file.FileName), ms.ToArray());
    }

    // 配分の進み具合。終わっていれば結果の画面の URL を返す
    [HttpGet]
    public IActionResult AllocateStatus(string? id)
    {
        if (AdminEmail == null) return LoginExpired();
        var job = _allocator.Find(id);
        if (job == null) return NotFound(new { message = "配分が途中で止まりました。もう一度「配分する」を押してください。" });
        return job.State switch
        {
            AllocationState.Running => Json(new { state = "running" }),
            AllocationState.Done => Json(new { state = "done", url = Url.Action(nameof(Allocation), new { year = job.Year, no = job.No }) }),
            _ => Json(new { state = "failed", message = job.Error }),
        };
    }

    // 配分結果を確認する画面。開くたびに、今の提出状況と照合する（配分のあとに再提出やパトロールの追加があっても気づけるように）
    [HttpGet]
    public async Task<IActionResult> Allocation(int year, int no)
    {
        var email = AdminEmail;
        if (email == null) return RedirectToAction(nameof(Login));

        var settings = _store.GetSettings();
        var result = _allocations.Find(year, no);
        AllocationCheck? check = null;
        string? checkError = null;
        if (result != null)
        {
            try
            {
                var (requests, staff, patrols) = await LoadRequestDataAsync(settings, year, no);
                check = AllocationChecker.Check(result, StaffWish.Build(requests, patrols, staff, result.Start, result.End));
            }
            catch (MySqlException ex)
            {
                _logger.LogError(ex, "配分結果の照合のため提出状況を運転当番 DB から読めませんでした（{ErrorCode}）", ex.ErrorCode);
                checkError = UntenToubanDb.ErrorMessage(ex);
            }
        }
        return View(new AllocationViewModel
        {
            User = new UserInfo(email, HttpContext.Session.GetString(SessionKeys.AdminName)),
            Year = year,
            No = no,
            CurrentSettings = settings.HasPeriod && settings.PeriodYear == year && settings.PeriodNo == no ? settings : null,
            Result = result,
            Check = check,
            CheckError = checkError
        });
    }

    // 配分結果の CSV。形式とファイル名（例 touban2026-3.csv）は配分アプリの「CSVで保存」と同じで、次の期の「前回の結果 CSV」に使える
    [HttpGet]
    public IActionResult AllocationCsv(int year, int no)
    {
        if (AdminEmail == null) return RedirectToAction(nameof(Login));
        var result = _allocations.Find(year, no);
        if (result == null) return RedirectToAction(nameof(Allocation), new { year, no });
        return File(BomUtf8(result.ToCsv()), "text/csv; charset=utf-8", $"touban{year}-{no}.csv");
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
    // open：保存していない変更があるまま「募集を開始」を押し、確認のポップで「保存して募集を開始」を選んだとき true（保存と同時に募集も始める）
    public IActionResult SavePeriod(int? periodYear, int? periodNo, string? start, string? end, string? deadline, string? deadlineTime, bool open = false)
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
            TempData.SetToast("運転期間の開始日と終了日を両方入力してください。", isError: true);
            return RedirectToAction(nameof(Index));
        }
        if (startDate > endDate)
        {
            TempData.SetToast("運転期間の終了日は開始日以降にしてください。", isError: true);
            return RedirectToAction(nameof(Index));
        }

        var settings = _store.GetSettings();
        settings.PeriodYear = periodYear;
        settings.PeriodNo = periodNo;
        settings.PeriodStart = startDate;
        settings.PeriodEnd = endDate;
        // 時刻を入れなければ、締切日の 0:00（今までと同じ）
        settings.Deadline = deadlineDate?.ToDateTime(deadlineClock ?? TimeOnly.MinValue);
        if (open) settings.IsOpen = true;
        if (!TrySaveSettings(settings)) return RedirectToAction(nameof(Index));
        TempData.SetToast(open
            ? $"期間を保存し、{settings.PeriodLabel}のシフト希望の募集を開始しました。"
            : "期間を保存しました。");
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
            TempData.SetToast("運転期と運転期間を保存してから、募集を開始してください。", isError: true);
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

    // パトロールシフト：保存されている受付期間の日付を縦に並べ、日付ごとに担当者を追加・削除する
    public async Task<IActionResult> Patrol()
    {
        var email = AdminEmail;
        if (email == null) return RedirectToAction(nameof(Login));

        var settings = _store.GetSettings();
        var shifts = new List<PatrolShift>();
        var members = new List<string>();
        string? error = null;
        if (settings.HasPeriod)
        {
            try
            {
                shifts = await _patrol.GetRangeAsync(settings.PeriodStart!.Value, settings.PeriodEnd!.Value);
                members = (await _staff.GetMembersAsync()).Where(s => !s.Exclude).Select(s => s.Name).Distinct().ToList();
            }
            catch (MySqlException ex)
            {
                _logger.LogError(ex, "パトロールシフトを運転当番 DB から読めませんでした（{ErrorCode}）", ex.ErrorCode);
                error = PatrolErrorMessage(ex);
            }
        }

        return View(new PatrolViewModel
        {
            User = new UserInfo(email, HttpContext.Session.GetString(SessionKeys.AdminName)),
            Settings = settings,
            Shifts = shifts.ToLookup(s => s.Date),
            Members = members,
            Error = error
        });
    }

    // パトロールシフトの追加：プルダウンで職員を選ぶと patrol.js が呼ぶ。追加した行の ID を JSON で返す
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AddPatrol(string? date, string? name)
    {
        var email = AdminEmail;
        if (email == null) return LoginExpired();

        if (DateText.ParseIso(date) is not DateOnly day || !_store.GetSettings().IsInPeriod(day))
            return BadRequest(new { message = "運転期間が変わっています。ページを再読み込みしてください。" });
        try
        {
            if (!(await _staff.GetMembersAsync()).Any(s => !s.Exclude && s.Name == name))
                return BadRequest(new { message = "この職員は選べません。ページを再読み込みしてください。" });
            if (await _patrol.AddAsync(day, name!, email) is not uint id)
                return Conflict(new { message = "この日にすでに追加されています。ページを再読み込みしてください。" });
            return Json(new { id });
        }
        catch (MySqlException ex)
        {
            _logger.LogError(ex, "パトロールシフトを追加できませんでした（{ErrorCode}）", ex.ErrorCode);
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new { message = PatrolErrorMessage(ex) });
        }
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeletePatrol(uint id)
    {
        if (AdminEmail == null) return LoginExpired();
        try
        {
            await _patrol.DeleteAsync(id);
            return Json(new { id });
        }
        catch (MySqlException ex)
        {
            _logger.LogError(ex, "パトロールシフトを削除できませんでした（{ErrorCode}）", ex.ErrorCode);
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new { message = PatrolErrorMessage(ex) });
        }
    }

    private IActionResult LoginExpired() =>
        Unauthorized(new { message = "ログインの有効期限が切れました。ログインし直してください。" });

    private static string PatrolErrorMessage(MySqlException ex) => ex.ErrorCode == MySqlErrorCode.NoSuchTable
        ? "パトロールシフトを保存する表（PatrolShift）がデータベースにありません。Database/create_PatrolShift.sql を実行してください。"
        : UntenToubanDb.ErrorMessage(ex);

    // 名簿管理：Staff テーブルの中身（Password 以外）を表で見る。編集（配分対象外の切り替えを含む）・新規登録・削除・パスワードリセットはここから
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

    // 名簿管理の編集：モーダルの確認画面で「確定」を押したときに、Staff の 1 行を書き換える（配分対象外の切り替えもここ）
    [HttpPost]
    [ValidateAntiForgeryToken]
    // パスワードはここでは変えない（本人がログイン画面の「パスワード変更」で変える）
    public async Task<IActionResult> UpdateStaff(uint id, string? name, string? displayName, string? mail, bool statusA, bool statusB, bool statusC, string? role,
        bool conditionSenior, bool conditionNoWeekend, bool conditionNoNational, string? weeklyMax, string? monthlyMax, string? shiftMaxA, string? shiftMaxB, string? shiftMaxC, string? weekdayNg, bool exclude, string? excludeReason)
    {
        var adminEmail = AdminEmail;
        if (adminEmail == null) return RedirectToAction(nameof(Login));

        var (newName, newMail, newStatus, newRole, error) = ReadStaffInput(name, mail, statusA, statusB, statusC, role);
        var (weekly, monthly, shiftMax, weekday, reason, detailError) = ReadStaffDetail(weeklyMax, monthlyMax, shiftMaxA, shiftMaxB, shiftMaxC, weekdayNg, exclude, excludeReason);
        error ??= detailError;
        if (DisplayNameValue(displayName)?.Length > 255) error ??= "表示名は 255 文字までにしてください。";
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

            if (!await _staff.UpdateAsync(id, newName, DisplayNameValue(displayName), newMail, newStatus, newRole, ConditionValue(conditionSenior, conditionNoWeekend, conditionNoNational),
                weekly, monthly, shiftMax, weekday, exclude, reason))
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

    // 名簿管理の新規登録：モーダルの確認画面で「確定」を押したときに、Staff に 1 行追加する（ID は通し番号の続き）
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateStaff(string? name, string? displayName, string? mail, bool statusA, bool statusB, bool statusC, string? role,
        bool conditionSenior, bool conditionNoWeekend, bool conditionNoNational, string? weeklyMax, string? monthlyMax, string? shiftMaxA, string? shiftMaxB, string? shiftMaxC, string? weekdayNg, bool exclude, string? excludeReason,
        string? initialPassword, string? initialPasswordConfirm)
    {
        var adminEmail = AdminEmail;
        if (adminEmail == null) return RedirectToAction(nameof(Login));

        var (newName, newMail, newStatus, newRole, error) = ReadStaffInput(name, mail, statusA, statusB, statusC, role);
        var (weekly, monthly, shiftMax, weekday, reason, detailError) = ReadStaffDetail(weeklyMax, monthlyMax, shiftMaxA, shiftMaxB, shiftMaxC, weekdayNg, exclude, excludeReason);
        error ??= detailError;
        if (DisplayNameValue(displayName)?.Length > 255) error ??= "表示名は 255 文字までにしてください。";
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
            newId = await _staff.InsertAsync(newName, DisplayNameValue(displayName), newMail, newStatus, newRole, ConditionValue(conditionSenior, conditionNoWeekend, conditionNoNational),
                weekly, monthly, shiftMax, weekday, exclude, reason, PasswordHashing.Hash(initialPassword!));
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

    // 名簿管理の削除：編集モーダルの「このユーザーを削除」→ 確認画面で「削除」を押したときに、Staff から 1 行削除する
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

    // 名簿管理のパスワードリセット：モーダルの確認画面で「確定」を押したときに、その職員のパスワードを初期パスワードにする。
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

    // 詳細設定の回数の上限（任意。空欄は上限なし = NULL。シフト別は「A1,C2」の形にする）・曜日別の入れないシフト（staff-edit.js が「土C,日ABC」の形で送る）と、配分対象外の免除理由（任意。対象外でなければ捨てる）
    private static (int? Weekly, int? Monthly, string? ShiftMax, string? Weekday, string? Reason, string? Error) ReadStaffDetail(
        string? weeklyMax, string? monthlyMax, string? shiftMaxA, string? shiftMaxB, string? shiftMaxC, string? weekdayNg, bool exclude, string? excludeReason)
    {
        var (detail, error) = StaffDetail.Read(weeklyMax, monthlyMax, shiftMaxA, shiftMaxB, shiftMaxC, weekdayNg);
        var reason = exclude ? excludeReason?.Trim() : null;
        if (reason?.Length > 255) error ??= "免除理由は 255 文字までにしてください。";
        return (detail.WeeklyMax, detail.MonthlyMax, detail.ShiftMonthlyMax, detail.WeekdayNg, string.IsNullOrEmpty(reason) ? null : reason, error);
    }

    // 表示名（任意。DB の DisplayName）：氏名と同じく空白をそろえ、空欄なら NULL
    private static string? DisplayNameValue(string? displayName)
    {
        var value = StaffDirectory.NormalizeName(displayName);
        return value.Length == 0 ? null : value;
    }

    // 個人条件（任意）：チェックしたものを「, 」区切りにする（例「シニア」「シニア, 土日なし, 祝日なし」）。どれもなしなら NULL
    private static string? ConditionValue(bool senior, bool noWeekend, bool noNational)
    {
        var items = new[] { (senior, StaffCondition.Senior), (noWeekend, StaffCondition.NoWeekendText), (noNational, StaffCondition.NoNationalText) }
            .Where(t => t.Item1).Select(t => t.Item2).ToList();
        return items.Count == 0 ? null : string.Join(", ", items);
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
