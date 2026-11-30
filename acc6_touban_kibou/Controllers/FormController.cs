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

        // この期にまだ提出していなければ、「入れるシフト」は Staff の担当シフト（Status。例「A, B」）に合わせておく。
        // 未設定・DB に届かないときは、全部（昼・準夜・夜）にチェックを入れておく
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
            draft = new ShiftRequest { Email = email, Shifts = shifts.Count > 0 ? shifts : ShiftCodes.All.ToList() };
        }

        return View(new ShiftFormViewModel
        {
            User = new UserInfo(email, name),
            Settings = settings,
            Draft = draft,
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

        var selected = ShiftCodes.Normalize(shifts);
        var posted = new Dictionary<string, List<string>?> { ["A"] = unavailableA, ["B"] = unavailableB, ["C"] = unavailableC };
        var draft = new ShiftRequest
        {
            Email = email,
            Name = CurrentName,
            Shifts = selected,
            // 入れるシフトに選んでいないシフトの日は使わない
            Unavailable = selected.ToDictionary(c => c, c => ParseDates(posted[c], settings))
        };
        SaveDraft(draft);

        if (selected.Count == 0)
        {
            TempData.SetToast("入れるシフトを 1 つ以上選んでください。", isError: true);
            return RedirectToAction(nameof(Index));
        }
        return RedirectToAction(nameof(Confirm));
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
