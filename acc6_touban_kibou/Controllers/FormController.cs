using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using MySqlConnector;
using acc6_touban_kibou.Models;
using acc6_touban_kibou.Services;

namespace acc6_touban_kibou.Controllers;

public class FormController : Controller
{
    private readonly AppStore _store;
    private readonly ShiftRequestStore _requests;
    private readonly StaffDirectory _staff;
    private readonly ILogger<FormController> _logger;

    public FormController(AppStore store, ShiftRequestStore requests, StaffDirectory staff, ILogger<FormController> logger)
    {
        _store = store;
        _requests = requests;
        _staff = staff;
        _logger = logger;
    }

    private string? CurrentEmail => HttpContext.Session.GetString(SessionKeys.Email);
    // ログイン時に Staff テーブルから取った氏名（ShiftRequest.Name に保存する）
    private string? CurrentName => HttpContext.Session.GetString(SessionKeys.Name);

    public async Task<IActionResult> Index()
    {
        var email = CurrentEmail;
        if (email == null) return RedirectToAction("Index", "Home");

        var settings = _store.GetSettings();
        var isClosed = settings.IsAccepting && settings.IsClosed(DateText.JapanNow());

        // この期に前回提出した内容を最初から入れておく（別の期の提出は引き継がない）。
        // 確認画面から「戻る」で来たときは、入力途中の内容（セッションの下書き）のほうを使う。
        // 締切後は修正できないので、下書きは使わず提出した内容を表示だけする
        var draft = isClosed ? null : LoadDraft();
        SubmittedShiftRequest? previous = null;
        string? previousError = null;
        var name = CurrentName;
        if (settings.IsAccepting && !string.IsNullOrEmpty(name))
        {
            try
            {
                previous = await _requests.FindAsync(name, settings.PeriodYear!.Value, settings.PeriodNo!.Value);
            }
            catch (MySqlException ex)
            {
                _logger.LogError(ex, "前回のシフト希望を運転当番 DB から読めませんでした（{ErrorCode}）", ex.ErrorCode);
                previousError = "データベースに接続できないため、前回の提出内容を表示できません。";
            }
        }
        var fromPrevious = draft == null && previous != null;
        if (draft == null && previous != null)
        {
            draft = new ShiftRequest
            {
                Email = email,
                Name = name,
                Shifts = previous.Shifts,
                // 管理者が受付期間を変えていたら、期間外になった日は捨てる。選んでいないシフトの日も捨てる
                Unavailable = previous.UnavailableForShifts()
                    .ToDictionary(kv => kv.Key, kv => kv.Value.Where(settings.IsInPeriod).ToList())
            };
        }

        // 配分対象外の人には、そのことを画面の上に出す（提出は今まで通りできる）
        var isExcluded = false;
        try
        {
            isExcluded = await _staff.IsExcludedByEmailAsync(email);
        }
        catch (MySqlException ex)
        {
            _logger.LogError(ex, "配分対象外かどうかを運転当番 DB から読めませんでした（{ErrorCode}）", ex.ErrorCode);
        }

        // 提出より後に管理者が担当シフトを変えていたら、提出した内容に反映して開く（再提出したあとは本人の内容を優先する）
        var addedShifts = new List<string>();
        var removedShifts = new List<string>();
        if (fromPrevious && !isClosed)
        {
            try
            {
                if (await _staff.GetStatusChangesByEmailAsync(email) is var (changes, condition))
                {
                    draft!.Shifts = draft.Shifts.ToList();
                    (addedShifts, removedShifts) = changes.ApplyTo(draft.Shifts, draft.Unavailable, previous!.UpdateTime, condition,
                        settings.PeriodStart!.Value, settings.PeriodEnd!.Value);
                }
            }
            catch (MySqlException ex)
            {
                _logger.LogError(ex, "担当シフトの変更を運転当番 DB から読めませんでした（{ErrorCode}）", ex.ErrorCode);
            }
        }

        // 毎週決まって入れない曜日とシフト（Staff の詳細設定の曜日別）。まだ提出していない人は、その日を最初からグレーにする。
        // 提出済みの人は、提出より後に条件が変わったときだけ、提出した内容にその日のグレーを足す（再提出したあとは本人の内容を優先する）
        var weekdayNg = new WeekdayNg();
        var weekdayNgAdded = false;
        if (settings.IsAccepting && !isClosed)
        {
            try
            {
                var (text, changedAt) = await _staff.GetWeekdayNgByEmailAsync(email);
                weekdayNg = WeekdayNg.Parse(text);
                if (fromPrevious && !weekdayNg.IsEmpty && changedAt > previous!.UpdateTime)
                {
                    weekdayNg.AddTo(draft!.Unavailable, draft.Shifts, settings.PeriodStart!.Value, settings.PeriodEnd!.Value);
                    weekdayNgAdded = true;
                }
            }
            catch (MySqlException ex)
            {
                _logger.LogError(ex, "曜日別の登録を運転当番 DB から読めませんでした（{ErrorCode}）", ex.ErrorCode);
            }
        }

        // 本人の詳細設定（締切までは、この画面で本人が編集できる）
        StaffDetail? detail = null;
        var canSaveShiftMax = false;
        if (settings.IsAccepting)
        {
            try
            {
                (detail, canSaveShiftMax) = await _staff.GetDetailByEmailAsync(email);
            }
            catch (MySqlException ex)
            {
                _logger.LogError(ex, "詳細設定を運転当番 DB から読めませんでした（{ErrorCode}）", ex.ErrorCode);
            }
        }

        // この期にまだ提出していなければ、「入れるシフト」は Staff の担当シフト（Status。例「A, B」）に合わせておく。
        // 未設定・DB に届かないときは、全部（昼・準夜・深夜）にチェックを入れておく。
        // 個人条件（PersonalCondition）に「休日なし」がある人は、休日（土日祝）を最初からグレーにしておく
        if (draft == null)
        {
            var shifts = new List<string>();
            var noHoliday = false;
            try
            {
                shifts = ShiftCodes.Parse(await _staff.GetStatusByEmailAsync(email));
                noHoliday = (await _staff.GetConditionByEmailAsync(email))?.Contains("休日なし") == true;
            }
            catch (MySqlException ex)
            {
                _logger.LogError(ex, "担当シフト・個人条件を運転当番 DB から読めませんでした（{ErrorCode}）", ex.ErrorCode);
            }
            if (shifts.Count == 0) shifts = ShiftCodes.All.ToList();
            draft = new ShiftRequest { Email = email, Shifts = shifts };
            if (settings.HasPeriod)
            {
                draft.Unavailable = shifts.ToDictionary(c => c, _ => new List<DateOnly>());
                for (var d = settings.PeriodStart!.Value; d <= settings.PeriodEnd!.Value; d = d.AddDays(1))
                    foreach (var code in shifts)
                        if ((noHoliday && DateText.IsHoliday(d)) || weekdayNg.IsNg(d, code)) draft.Unavailable[code].Add(d);
            }
        }

        return View(new ShiftFormViewModel
        {
            User = new UserInfo(email, name),
            Settings = settings,
            Draft = draft,
            WeekdayNg = weekdayNg,
            WeekdayNgAdded = weekdayNgAdded,
            AddedShifts = addedShifts,
            RemovedShifts = removedShifts,
            Detail = detail,
            CanSaveShiftMax = canSaveShiftMax,
            IsExcluded = isExcluded,
            // 締切後は、提出済みの人にだけカレンダー（表示のみ）を出す
            Months = settings.IsAccepting && (!isClosed || previous != null)
                ? CalendarMonth.Build(settings.PeriodStart!.Value, settings.PeriodEnd!.Value)
                : new List<CalendarMonth>(),
            FromAdmin = FromAdmin,
            IsClosed = isClosed,
            PreviousSubmittedAt = previous?.UpdateTime,
            PreviousError = previousError
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult Confirm(List<string>? shifts, List<string>? unavailableA, List<string>? unavailableB, List<string>? unavailableC)
    {
        var email = CurrentEmail;
        if (email == null) return RedirectToAction("Index", "Home");

        var settings = _store.GetSettings();
        if (!settings.IsAccepting) return RedirectToAction(nameof(Index));
        if (IsClosed(settings)) return ClosedRedirect();

        var draft = ReadCalendar(email, settings, shifts, unavailableA, unavailableB, unavailableC);
        SaveDraft(draft);

        if (draft.Shifts.Count == 0)
        {
            TempData.SetToast("入れるシフトを 1 つ以上選んでください。", isError: true);
            return RedirectToAction(nameof(Index));
        }
        return RedirectToAction(nameof(Confirm));
    }

    // カレンダーから送られた、入れるシフトと入れない日
    private ShiftRequest ReadCalendar(string email, SiteSettings settings, List<string>? shifts,
        List<string>? unavailableA, List<string>? unavailableB, List<string>? unavailableC)
    {
        var selected = ShiftCodes.Normalize(shifts);
        var posted = new Dictionary<string, List<string>?> { ["A"] = unavailableA, ["B"] = unavailableB, ["C"] = unavailableC };
        return new ShiftRequest
        {
            Email = email,
            Name = CurrentName,
            Shifts = selected,
            // 入れるシフトに選んでいないシフトの日は使わない
            Unavailable = selected.ToDictionary(c => c, c => ParseDates(posted[c], settings))
        };
    }

    /// <summary>
    /// 職員が自分の詳細設定（回数の上限と曜日別の NG）を保存する。書き換えるのは、ログイン中のメールアドレスの行だけ（だれの設定かは画面から受け取らない）。
    /// 管理者のデータベース管理と同じ列に書くので、管理者の画面と配分にもそのまま反映される。提出と同じく、募集中で締切前のときだけ保存できる。
    /// カレンダーに入力中だった内容も一緒に受け取り、下書きにして画面に戻す。曜日別の NG が変わったら、その日のグレーを足しておく。
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveDetail(string? weeklyMax, string? monthlyMax, string? shiftMaxA, string? shiftMaxB, string? shiftMaxC, string? weekdayNg,
        List<string>? shifts, List<string>? unavailableA, List<string>? unavailableB, List<string>? unavailableC)
    {
        var email = CurrentEmail;
        if (email == null) return RedirectToAction("Index", "Home");

        var settings = _store.GetSettings();
        if (!settings.IsAccepting || IsClosed(settings))
        {
            TempData.SetToast("シフト希望の受付期間中ではないため、詳細設定は変更できません。", isError: true);
            return RedirectToAction(nameof(Index));
        }

        var draft = ReadCalendar(email, settings, shifts, unavailableA, unavailableB, unavailableC);
        var (detail, error) = StaffDetail.Read(weeklyMax, monthlyMax, shiftMaxA, shiftMaxB, shiftMaxC, weekdayNg);
        var weekdayChanged = false;
        if (error == null)
        {
            try
            {
                var (before, _) = await _staff.GetDetailByEmailAsync(email);
                if (before == null || !await _staff.UpdateDetailByEmailAsync(email, detail)) error = "職員の登録が見つからないため、保存できませんでした。";
                else weekdayChanged = before.WeekdayNg != detail.WeekdayNg && detail.WeekdayNg != null;
            }
            catch (MySqlException ex)
            {
                _logger.LogError(ex, "詳細設定を運転当番 DB に保存できませんでした（{ErrorCode}）", ex.ErrorCode);
                error = "データベースに接続できないため、保存できませんでした。";
            }
        }

        if (error == null && weekdayChanged)
            WeekdayNg.Parse(detail.WeekdayNg).AddTo(draft.Unavailable, draft.Shifts, settings.PeriodStart!.Value, settings.PeriodEnd!.Value);
        SaveDraft(draft);

        if (error != null)
        {
            TempData.SetToast(error, isError: true);
            return RedirectToAction(nameof(Index));
        }
        _logger.LogInformation("{Email} が自分の詳細設定を更新しました", email);
        TempData.SetToast(weekdayChanged
            ? "詳細設定を保存しました。曜日別のNGの日をカレンダーでグレーにしたので、確認して提出してください。"
            : "詳細設定を保存しました。");
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public IActionResult Confirm()
    {
        var email = CurrentEmail;
        if (email == null) return RedirectToAction("Index", "Home");

        var draft = LoadDraft();
        if (draft == null || draft.Shifts.Count == 0) return RedirectToAction(nameof(Index));

        var settings = _store.GetSettings();
        if (!settings.IsAccepting) return RedirectToAction(nameof(Index));
        if (IsClosed(settings)) return ClosedRedirect();

        // 受付期間の全日を並べ、入れない日に印を付ける
        var rows = new List<ConfirmRow>();
        for (var d = settings.PeriodStart!.Value; d <= settings.PeriodEnd!.Value; d = d.AddDays(1))
        {
            var date = d;
            rows.Add(new ConfirmRow(date, draft.Shifts.Where(c => draft.IsOff(c, date)).ToHashSet()));
        }

        return View(new ConfirmViewModel
        {
            User = new UserInfo(email, CurrentName),
            Settings = settings,
            Draft = draft,
            Rows = rows
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Submit()
    {
        var name = CurrentName;
        if (CurrentEmail == null || string.IsNullOrEmpty(name)) return RedirectToAction("Index", "Home");

        var draft = LoadDraft();
        if (draft == null || draft.Shifts.Count == 0) return RedirectToAction(nameof(Index));

        var settings = _store.GetSettings();
        if (!settings.IsAccepting)
        {
            TempData.SetToast("現在、シフト希望を受け付けていません。", isError: true);
            return RedirectToAction(nameof(Index));
        }
        // 確認画面を開いたあとに締切日になった場合も、送信は受け付けない
        if (IsClosed(settings)) return ClosedRedirect();

        // 今設定されている運転期の行として保存する（同じ人・同じ期の行があれば更新）
        try
        {
            await _requests.SaveAsync(name, settings.PeriodYear!.Value, settings.PeriodNo!.Value,
                draft.Shifts, draft.Unavailable);
        }
        catch (MySqlException ex)
        {
            _logger.LogError(ex, "シフト希望を運転当番 DB に保存できませんでした（{ErrorCode}）", ex.ErrorCode);
            TempData.SetToast("送信できませんでした。データベースに接続できません。しばらくしてからもう一度お試しください。", isError: true);
            return RedirectToAction(nameof(Confirm));
        }

        TempData.SetToast("シフト希望が送信されました。");

        // 管理者ページから提出した場合は、管理者のログインを残して管理者ページに戻る
        if (FromAdmin)
        {
            HttpContext.Session.Remove(SessionKeys.Email);
            HttpContext.Session.Remove(SessionKeys.Name);
            HttpContext.Session.Remove(SessionKeys.Draft);
            return RedirectToAction("Index", "Admin");
        }

        // 送信後はログインしたままカレンダーの画面に戻る。下書きは消し、いま送信した内容（DB の提出）を表示する
        HttpContext.Session.Remove(SessionKeys.Draft);
        return RedirectToAction(nameof(Index));
    }

    // 管理者ページの「シフト希望を提出」から来たか（管理者としてもログインしているか）
    private bool FromAdmin => HttpContext.Session.GetString(SessionKeys.AdminEmail) != null;

    // 提出締切の日時（日本時間）を過ぎたか
    private static bool IsClosed(SiteSettings settings) => settings.IsClosed(DateText.JapanNow());

    private IActionResult ClosedRedirect()
    {
        HttpContext.Session.Remove(SessionKeys.Draft);
        TempData.SetToast("提出締切を過ぎたため、シフト希望の提出・修正はできません。", isError: true);
        return RedirectToAction(nameof(Index));
    }

    // 受付期間外の日付や不正な値は捨てる
    private static List<DateOnly> ParseDates(List<string>? values, SiteSettings settings) =>
        (values ?? new List<string>())
            .Select(DateText.ParseIso)
            .OfType<DateOnly>()
            .Where(settings.IsInPeriod)
            .Distinct()
            .Order()
            .ToList();

    // 以前の形（Pattern が AOnly / AB）の下書きは読めないので、ないものとして扱う
    private ShiftRequest? LoadDraft()
    {
        var json = HttpContext.Session.GetString(SessionKeys.Draft);
        if (json == null) return null;
        try
        {
            var draft = JsonSerializer.Deserialize<ShiftRequest>(json);
            return draft is { Shifts.Count: > 0 } ? draft : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private void SaveDraft(ShiftRequest draft) =>
        HttpContext.Session.SetString(SessionKeys.Draft, JsonSerializer.Serialize(draft));
}
