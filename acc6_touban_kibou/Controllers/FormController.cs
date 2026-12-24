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
        if (draft != null && !isClosed && settings.HasPeriod)
        {
            try
            {
                StaffCondition? condition = null;
                if (fromPrevious && await _staff.GetStatusChangesByEmailAsync(email) is var (changes, staffCondition))
                {
                    condition = staffCondition;
                    draft.Shifts = draft.Shifts.ToList();
                    (addedShifts, removedShifts) = changes.ApplyTo(draft.Shifts, draft.Unavailable, previous!.UpdateTime, condition,
                        settings.PeriodStart!.Value, settings.PeriodEnd!.Value);
                }
                // 入れるシフトは本人が変えられないので、名簿の担当シフトにそろえる（担当シフトが未設定なら今のまま）
                var status = ShiftCodes.Parse(await _staff.GetStatusByEmailAsync(email));
                if (status.Count > 0)
                {
                    draft.Shifts = draft.Shifts.ToList();
                    var (added, removed) = StatusChanges.AlignTo(status, draft.Shifts, draft.Unavailable, condition,
                        settings.PeriodStart!.Value, settings.PeriodEnd!.Value);
                    if (fromPrevious)
                    {
                        addedShifts = ShiftCodes.Normalize(addedShifts.Union(added));
                        removedShifts = ShiftCodes.Normalize(removedShifts.Union(removed));
                    }
                }
            }
            catch (MySqlException ex)
            {
                _logger.LogError(ex, "担当シフトの変更を運転当番 DB から読めませんでした（{ErrorCode}）", ex.ErrorCode);
            }
        }

        // 毎週決まって入れない曜日とシフト（Staff の詳細設定の曜日別）。まだ提出していない人は、その日を最初からグレーにする。
        // 提出済みの人は、管理者が条件を変えたのが提出の前でも後でも、本人の提出を優先する（グレーを足さない）
        // 締切後も、未提出の人には登録された条件だけのカレンダーを見せるので読む
        var weekdayNg = new WeekdayNg();
        if (settings.IsAccepting && (!isClosed || previous == null))
        {
            try
            {
                var (text, _) = await _staff.GetWeekdayNgByEmailAsync(email);
                weekdayNg = WeekdayNg.Parse(text);
            }
            catch (MySqlException ex)
            {
                _logger.LogError(ex, "曜日別の登録を運転当番 DB から読めませんでした（{ErrorCode}）", ex.ErrorCode);
            }
        }

        // 本人の詳細設定（管理者が名簿管理で登録したもの。この画面では表示するだけ）
        // 個人条件の「土日なし」「祝日なし」も表示する（土日あり／なし・祝日あり／なし。本人は変えられない）
        // これらも、提出済みの人には足さない（管理者が付けたのが提出の前でも後でも、本人の提出を優先する）
        StaffDetail? detail = null;
        var noWeekend = false;
        var noNational = false;
        if (settings.IsAccepting)
        {
            try
            {
                (detail, _) = await _staff.GetDetailByEmailAsync(email);
                var condition = await _staff.GetConditionByEmailAsync(email);
                noWeekend = StaffCondition.HasNoWeekend(condition);
                noNational = StaffCondition.HasNoNational(condition);
            }
            catch (MySqlException ex)
            {
                _logger.LogError(ex, "詳細設定を運転当番 DB から読めませんでした（{ErrorCode}）", ex.ErrorCode);
            }
        }

        // この期にまだ提出していなければ、「入れるシフト」は Staff の担当シフト（Status。例「A, B」）に合わせておく。
        // 未設定・DB に届かないときは、全部（昼・準夜・深夜）にチェックを入れておく。
        // 個人条件（PersonalCondition）に「土日なし」「祝日なし」がある人は、その日を最初からグレーにしておく
        if (draft == null)
        {
            var shifts = new List<string>();
            try
            {
                shifts = ShiftCodes.Parse(await _staff.GetStatusByEmailAsync(email));
            }
            catch (MySqlException ex)
            {
                _logger.LogError(ex, "担当シフトを運転当番 DB から読めませんでした（{ErrorCode}）", ex.ErrorCode);
            }
            if (shifts.Count == 0) shifts = ShiftCodes.All.ToList();
            draft = new ShiftRequest { Email = email, Shifts = shifts };
            if (settings.HasPeriod)
            {
                draft.Unavailable = shifts.ToDictionary(c => c, _ => new List<DateOnly>());
                for (var d = settings.PeriodStart!.Value; d <= settings.PeriodEnd!.Value; d = d.AddDays(1))
                    foreach (var code in shifts)
                        if (StaffCondition.IsDayOff(d, noWeekend, noNational) || weekdayNg.IsNg(d, code)) draft.Unavailable[code].Add(d);
            }
        }

        return View(new ShiftFormViewModel
        {
            User = new UserInfo(email, name),
            Settings = settings,
            Draft = draft,
            WeekdayNg = weekdayNg,
            AddedShifts = addedShifts,
            RemovedShifts = removedShifts,
            Detail = detail,
            NoWeekend = noWeekend,
            NoNational = noNational,
            IsExcluded = isExcluded,
            // 締切後は、カレンダーを表示のみで出す（未提出の人は、登録された条件だけを反映したもの）
            Months = settings.IsAccepting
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
    public async Task<IActionResult> Confirm(List<string>? shifts, List<string>? unavailableA, List<string>? unavailableB, List<string>? unavailableC)
    {
        var email = CurrentEmail;
        if (email == null) return RedirectToAction("Index", "Home");

        var settings = _store.GetSettings();
        if (!settings.IsAccepting) return RedirectToAction(nameof(Index));
        if (IsClosed(settings)) return ClosedRedirect();

        // 入れるシフトは本人が変えられないので、画面から送られた値ではなく名簿の担当シフトを使う（担当シフトが未設定・DB に届かないときだけ、送られた値）
        var status = new List<string>();
        try
        {
            status = ShiftCodes.Parse(await _staff.GetStatusByEmailAsync(email));
        }
        catch (MySqlException ex)
        {
            _logger.LogError(ex, "担当シフトを運転当番 DB から読めませんでした（{ErrorCode}）", ex.ErrorCode);
        }
        var draft = ReadCalendar(email, settings, status.Count > 0 ? status : shifts, unavailableA, unavailableB, unavailableC);
        SaveDraft(draft);

        if (draft.Shifts.Count == 0)
        {
            TempData.SetToast("入れるシフトが登録されていません。管理者(北野)までご連絡ください。", isError: true);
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
