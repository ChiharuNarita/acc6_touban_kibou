namespace acc6_touban_kibou.Allocation;

/// <summary>アップロードされた前回・前々回の結果 CSV。</summary>
public record AllocationFile(string Name, byte[] Bytes);

/// <summary>配分 1 回分の入力。StaffCsv は管理者ページの「CSVで出力」と同じ中身。DisplayNames は氏名 → 表示名（表示名のある人だけ）。</summary>
public record AllocationInput(
    int Year, int No, DateOnly Start, DateOnly End, int GapDays, string StaffCsv,
    AllocationFile? Prev, AllocationFile? Prev2, string? CreatedBy, IReadOnlyDictionary<string, string>? DisplayNames = null);

public enum AllocationState { Running, Done, Failed }

/// <summary>配分の進み具合。Error は Failed のときだけ。</summary>
public record AllocationJob(string Id, int Year, int No, AllocationState State, string? Error);

/// <summary>
/// 「配分する」の処理。計算・読み込み・メッセージは配分アプリ（acc6_touban_allocation）と同じで、
/// 希望 CSV をファイルで受け渡す代わりに、同じ中身をサーバーの中で渡す。
/// 計算は数秒（条件が厳しいと数分）かかり、中継する Apache の待ち時間を超えることがあるので、裏で動かして画面から進み具合を確かめる。
/// サーバーの負担を抑えるため、同時に動かすのは 1 つだけ。
/// </summary>
public class AllocationRunner
{
    private readonly AllocationStore _store;
    private readonly ILogger<AllocationRunner> _logger;
    private readonly object _lock = new();
    private AllocationJob? _job;

    public AllocationRunner(AllocationStore store, ILogger<AllocationRunner> logger)
    {
        _store = store;
        _logger = logger;
    }

    /// <summary>配分を始めて、その番号を返す。ほかの配分が動いていれば null。</summary>
    public string? TryStart(AllocationInput input)
    {
        AllocationJob job;
        lock (_lock)
        {
            if (_job?.State == AllocationState.Running) return null;
            _job = job = new AllocationJob(Guid.NewGuid().ToString("N"), input.Year, input.No, AllocationState.Running, null);
        }
        _ = Task.Run(async () =>
        {
            string? error;
            try
            {
                var (result, failure) = await RunAsync(input);
                if (result != null) _store.Save(result);
                error = failure;
            }
            catch (ListLoadException ex)
            {
                error = ex.Message;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "配分に失敗しました（{Year}_{No}）", input.Year, input.No);
                error = "配分中に予期しないエラーが発生しました。もう一度お試しください。";
            }
            lock (_lock)
            {
                _job = job with { State = error == null ? AllocationState.Done : AllocationState.Failed, Error = error };
            }
        });
        return job.Id;
    }

    /// <summary>その番号の配分の進み具合。サーバーの再起動などで残っていなければ null。</summary>
    public AllocationJob? Find(string? id)
    {
        lock (_lock) return _job?.Id == id ? _job : null;
    }

    /// <summary>配分して結果を返す。条件を満たす表を作れなければ、Result は null で Error に理由が入る。</summary>
    public static async Task<(AllocationResult? Result, string? Error)> RunAsync(AllocationInput input)
    {
        var data = StaffCsvLoader.Parse(input.StaffCsv);
        var staff = data.Staff;
        var displayNames = input.DisplayNames ?? new Dictionary<string, string>();
        var history = LoadHistory(staff, input.Prev, input.Prev2, displayNames);
        var calendar = await JapaneseHolidays.LoadAsync(input.Start, input.End);

        var solved = new ScheduleSolver(staff, input.GapDays, calendar.IsHoliday, history.ByStaff).Solve(input.Start, input.End);
        if (!solved.Success || solved.Assignments == null)
            return (null, solved.ErrorMessage ?? "シフト表を作成できませんでした。");
        var assignments = solved.Assignments;

        var days = new List<AllocationDay>();
        for (var d = input.Start; d <= input.End; d = d.AddDays(1))
            days.Add(new AllocationDay(d, calendar.GetHolidayName(d),
                Shifts.All.Select(s => assignments.TryGetValue(new Slot(d, s), out var p) ? p.Name : "").ToArray()));

        var counts = staff.ToDictionary(s => s, _ => new int[Shifts.Count]);
        var holidays = staff.ToDictionary(s => s, _ => 0);
        var weekends = staff.ToDictionary(s => s, _ => 0);
        foreach (var (slot, person) in assignments)
        {
            counts[person][(int)slot.Shift]++;
            if (calendar.IsHoliday(slot.Date)) holidays[person]++;
            if (AllocationResult.IsWeekend(slot.Date)) weekends[person]++;
        }
        // 1 日も入れないかを見るとき、期間にその日がなければ入れないとはみなさない
        bool CannotWorkAny(StaffMember s, Func<DateOnly, bool> matches) =>
            days.Any(d => matches(d.Date)) && !days.Any(d => matches(d.Date) && Shifts.All.Any(shift => s.CanWork(d.Date, shift)));
        bool IsNational(DateOnly d) => calendar.IsHoliday(d) && !AllocationResult.IsWeekend(d);

        return (new AllocationResult
        {
            Year = input.Year,
            No = input.No,
            Start = input.Start,
            End = input.End,
            GapDays = input.GapDays,
            CreatedAt = Services.DateText.JapanNow(),
            CreatedBy = input.CreatedBy,
            HasHistory = history.Files.Count > 0,
            DisplayNames = staff.Where(s => displayNames.ContainsKey(s.Name)).ToDictionary(s => s.Name, s => displayNames[s.Name]),
            Notes = new List<string> { TotalRangeNote(staff, solved, history), LimitNote(staff), $"祝日: {calendar.SourceDescription}", HistoryNote(history) },
            Days = days,
            Staff = staff.Select(s =>
            {
                var h = history.ByStaff.GetValueOrDefault(s);
                return new AllocationStaff(s.Name, Shifts.Describe(s.Shifts), s.LimitText(), counts[s], holidays[s],
                    // 表の累計には、実際に入った回数だけを出す
                    Shifts.All.Select(shift => h?.Actual(shift) ?? 0).ToArray(), h?.ActualHoliday ?? 0, h?.Assumed ?? false,
                    Shifts.All.Select(shift => !days.Any(d => s.CanWork(d.Date, shift))).ToArray(),
                    CannotWorkAny(s, calendar.IsHoliday),
                    history.AssumedText.GetValueOrDefault(s),
                    weekends[s], h?.ActualWeekend ?? 0,
                    CannotWorkAny(s, AllocationResult.IsWeekend), CannotWorkAny(s, IsNational));
            }).ToList(),
        }, null);
    }

    // ここから下は、配分アプリの MainForm と同じ数え方・文面

    private class HistoryInfo
    {
        public required Dictionary<StaffMember, StaffHistory> ByStaff { get; init; }
        public required List<string> Files { get; init; }
        /// <summary>前回・前々回のどちらかに当番が無い人と、平均とみなした回数。例: 「前回 7回・前々回 7回」</summary>
        public required Dictionary<StaffMember, string> AssumedText { get; init; }
    }

    /// <summary>
    /// 前回・前々回の結果 CSV から、今回の各担当者の回数を数える（どちらも任意）。
    /// その期に当番が無い人は、ほかの担当者の平均回数を持っているとみなす（0 回のままだと、今回に当番が集中するため）。
    /// </summary>
    private static HistoryInfo LoadHistory(List<StaffMember> staff, AllocationFile? prev, AllocationFile? prev2, IReadOnlyDictionary<string, string> displayNames)
    {
        var results = new List<ShiftResultData>();
        var labels = new List<string>();
        foreach (var (file, label) in new[] { (prev, "前回"), (prev2, "前々回") })
        {
            if (file == null) continue;
            results.Add(ShiftResultCsvLoader.Parse(file.Bytes, file.Name, $"{label}の結果CSV"));
            labels.Add(label);
        }

        var perPeriod = ShiftResultCsvLoader.BuildHistory(results);
        var periodsByStaff = staff.ToDictionary(s => s, _ => new List<StaffHistory>());
        var missingByStaff = staff.ToDictionary(s => s, _ => new List<string>());
        for (var i = 0; i < perPeriod.Count; i++)
        {
            var present = new Dictionary<StaffMember, StaffHistory>();
            // 結果 CSV は表示名で書いてあることがあるので、氏名で見つからなければ表示名で探す
            foreach (var s in staff)
                if (perPeriod[i].TryGetValue(ShiftResultCsvLoader.NameKey(s.Name), out var h)
                    || (displayNames.TryGetValue(s.Name, out var display) && perPeriod[i].TryGetValue(ShiftResultCsvLoader.NameKey(display), out h)))
                    present[s] = h;
            var others = present.Values.ToList();
            foreach (var s in staff)
            {
                if (present.TryGetValue(s, out var h)) periodsByStaff[s].Add(h);
                else
                {
                    var assumed = StaffHistory.AverageOf(others, s.Name, s.Shifts);
                    periodsByStaff[s].Add(assumed);
                    missingByStaff[s].Add($"{labels[i]} {assumed.Total}回");
                }
            }
        }

        return new HistoryInfo
        {
            ByStaff = perPeriod.Count == 0 ? new() : staff.ToDictionary(s => s, s => StaffHistory.Sum(s.Name, periodsByStaff[s])),
            Files = results.Select(r => r.FileName).ToList(),
            AssumedText = staff.Where(s => missingByStaff[s].Count > 0).ToDictionary(s => s, s => string.Join("・", missingByStaff[s])),
        };
    }

    // 例: 今回のシフト回数: 2〜3回／1年分の合計: 10〜11回
    private static string TotalRangeNote(List<StaffMember> staff, SolveResult result, HistoryInfo history)
    {
        var current = staff.ToDictionary(s => s, _ => 0);
        foreach (var s in result.Assignments!.Values) current[s]++;
        string Range(IReadOnlyCollection<int> values) =>
            values.Min() == values.Max() ? $"{values.Min()}回" : $"{values.Min()}〜{values.Max()}回";

        var note = $"今回のシフト回数: {Range(current.Values)}";
        if (result.Balance == CountBalance.Relaxed)
            note += "（割り当て不可日や回数の上限などのため、今回の差を1以下にできませんでした）";
        else if (result.Exempt.Count > 0)
            note += "（割り当て不可日や回数の上限のため少なくした人: " +
                    string.Join("、", result.Exempt.Select(e => $"{e.Name} {e.Count}回")) + "）";
        if (history.Files.Count == 0) return note;

        // 当番が無い期のある人は、1 年分の実際の回数がほかの人より少なくて当然なので、範囲には含めない
        var total = staff.Where(s => !history.ByStaff[s].Assumed).Select(s => current[s] + history.ByStaff[s].Total).ToList();
        if (total.Count == 0) return note;
        note += $"／1年分（前回・前々回＋今回）の合計: {Range(total)}" + (total.Count < staff.Count ? "（＊の人を除く）" : "");
        if (result.Balance != CountBalance.CumulativeMinimized)
            note += "（割り当て不可日などのため、1年分の合計の差を最小にできませんでした）";
        else if (total.Max() - total.Min() > 1)
            note += "（割り当て不可日などのため1年分の合計をそろえきれず、今回の差1以下の範囲で縮めました）";
        return note;
    }

    private static string LimitNote(List<StaffMember> staff)
    {
        var limited = staff.Where(s => s.LimitText().Length > 0).ToList();
        return "回数の上限: " + (limited.Count == 0 ? "設定された人なし"
            : string.Join("、", limited.Select(s => $"{s.Name}（{s.LimitText()}）")));
    }

    // 平均とみなした人は、回数の表の下に注意書きで出す（AssumedText）
    private static string HistoryNote(HistoryInfo info) => info.Files.Count == 0
        ? "前回・前々回の結果CSV: 未選択（今回の希望だけで計算）" : "前回・前々回: " + string.Join(", ", info.Files);
}
