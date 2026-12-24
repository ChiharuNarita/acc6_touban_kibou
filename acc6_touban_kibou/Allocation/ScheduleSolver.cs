using System.Diagnostics;

namespace acc6_touban_kibou.Allocation
{
    public readonly record struct Slot(DateOnly Date, ShiftType Shift);

    public class SolveResult
    {
        public required bool Success { get; init; }
        public string? ErrorMessage { get; init; }
        public Dictionary<Slot, StaffMember>? Assignments { get; init; }

        /// <summary>合計シフト回数について、どこまで満たせたか。</summary>
        public CountBalance Balance { get; init; }

        /// <summary>割り当て不可日や回数の上限のため最低回数に届かず、今回の差1以下の対象から外した人と、その人の回数。</summary>
        public List<(string Name, int Count)> Exempt { get; init; } = new();

        /// <summary>昼シフトに入れる日があるのに、今回の昼シフトが0回の人（画面に注意を出す）。昼が担当外・全部の日がNGの人は含まない。</summary>
        public List<string> NoDayShift { get; init; } = new();
    }

    public enum CountBalance
    {
        /// <summary>今回の差1以下で、1年分（前回・前々回＋今回）の合計の差も最小。</summary>
        CumulativeMinimized,
        /// <summary>今回の差1以下だが、1年分の合計の差は最小にできなかった。</summary>
        PeriodEven,
        /// <summary>今回の差1以下にもできなかった（評価値でなるべく均等にした）。</summary>
        Relaxed,
    }

    /// <summary>
    /// 昼・準夜・夜の3シフトへの担当者割り当てを求める。運転期間は初日の昼から最終日の深夜（深夜はその日の朝の勤務）までなので、初日の深夜と最終日の昼・準夜は配分しない。
    /// 1. バックトラッキング法（制約充足探索）で全条件を満たす解を1つ見つける。
    ///    各ステップで候補数が最も少ないスロットから割り当て（MRVヒューリスティック）、
    ///    候補の並び順は「今回の回数が少ない担当者」「（祝日スロットでは）祝日割当回数が少ない担当者」「（休日スロットでは）休日割当回数が少ない担当者」
    ///    「総割当回数が少ない担当者」「そのシフトの回数が他のシフトより少ない担当者」を優先する。
    /// 2. 見つかった解を焼きなまし法（担当者の付け替え・入れ替え）で改善し、
    ///    総割当回数・休日（土日祝）割当回数・祝日（土日以外）割当回数・昼／準夜／夜それぞれの回数ができるだけ均等になるようにする。
    /// 必ず守る条件は、全日に昼・準夜・夜 各1人、Pattern、不可日、同じ日に2つ以上のシフトは不可、割り当て間隔、
    /// 週・月の回数の上限、シフト別の月あたりの上限、今回昼シフト最低1回（期間中に昼に入れる日が無い人は除く）の8つで、
    /// 守れない場合だけ失敗を返す。合計シフト回数（昼・準夜・夜とも1回と数える）は、なるべく次を満たすよう段階的に解く。
    /// 今回の差1以下を最優先にし、その範囲で1年分（前回・前々回＋今回）の合計をそろえる。
    ///   1回目: 今回の差1以下（各人 floor 回か floor+1 回）＋ floor+1 回の人は前回・前々回の合計が少ない人から（1年分の差が最小）
    ///   2回目: 今回の差1以下だけ
    ///   3回目: 回数の条件なし（評価値でなるべく均等にする）
    /// </summary>
    public class ScheduleSolver
    {
        private readonly List<StaffMember> _staff;
        private readonly int _minGapDays;
        private readonly Func<DateOnly, bool> _isHoliday;
        private readonly Dictionary<Slot, StaffMember> _assignment = new();
        private readonly Dictionary<StaffMember, List<DateOnly>> _staffDates;
        // シフトごとの回数（添字は ShiftType の値）。前回・前々回の回数から始める累計
        private readonly Dictionary<StaffMember, int[]> _count;
        private readonly Dictionary<StaffMember, int> _holidayCount;
        // 土日以外の祝日（振替休日・国民の休日を含む）の回数。休日（土日祝）の回数がそろっても、祝日ばかりの人が出ないよう別にそろえる
        private readonly Dictionary<StaffMember, int> _nationalCount;
        private readonly List<Slot> _unassigned = new();

        // 今回の期間内の回数（前回・前々回を含まない）と、各人の今回の最低・最高回数。
        // _quotaGroup の人は最高回数（floor+1）に達してよい人数が _groupQuota 人までで、それ以外の人は必ず最高回数ちょうどになる
        // （全員の最高回数の合計が必要シフト数と等しくなるようにしてあるため）。
        private readonly Dictionary<StaffMember, int> _periodTotal;
        private readonly Dictionary<StaffMember, int> _minTotal = new();
        private readonly Dictionary<StaffMember, int> _maxTotal = new();
        private readonly HashSet<StaffMember> _quotaGroup = new();
        private int _groupQuota;
        private int _atMaxGroup;
        private int _floor;
        private int _periodDays;
        private DateOnly _start, _end;
        private readonly Dictionary<StaffMember, int> _capacity = new();
        private readonly HashSet<StaffMember> _exempt = new();

        // 探索の打ち切りは時間ではなく回数で決める（PC の速さや混み具合で、条件をゆるめるかどうかが変わらないように）。
        // 開発 PC では 100 万ノードで約 20 秒。
        private long _nodeCount;
        private const long NodeLimit = 1_000_000;
        private bool _aborted;

        // 改善フェーズ（焼きなまし法）の設定。評価値は各項の二乗和で、小さいほど均等。
        // 試す回数で打ち切る（開発 PC では 300 万回で約 2〜4 秒）。温度も回数の進み具合で下げる。
        private const long ImproveIterations = 3_000_000;

        // 今回の期間に昼シフトを最低1回入れる人と、各人の今回のシフトごとの回数（添字は ShiftType の値）。
        // 期間中に昼シフトに入れる日が1日もない人は対象から外す。
        private readonly HashSet<StaffMember> _needsDay = new();
        private readonly Dictionary<StaffMember, int[]> _periodCount;

        private readonly Dictionary<StaffMember, int[]> _shiftWeights;

        private const int WeightTotal = 4;
        private const int WeightHoliday = 4;
        private const int WeightNational = 4;
        private const int WeightShiftBalance = 1;
        private const int WeightSpacing = 1;
        private const double InitialTemperature = 10.0;
        private const double FinalTemperature = 0.05;

        /// <param name="history">
        /// 前回・前々回の結果による各担当者の当番回数（無い人は0回）。回数のカウンタをこの値から始めるので、
        /// 均等化（候補の並び順・改善フェーズの評価値）は前回・前々回を含めた累計で行われる。
        /// </param>
        public ScheduleSolver(List<StaffMember> staff, int minGapDays, Func<DateOnly, bool> isHoliday,
            IReadOnlyDictionary<StaffMember, StaffHistory>? history = null)
        {
            _staff = staff;
            _minGapDays = minGapDays;
            _isHoliday = isHoliday;
            _history = history;
            _staffDates = staff.ToDictionary(s => s, _ => new List<DateOnly>());
            _count = staff.ToDictionary(s => s, s => History(s)?.Counts.ToArray() ?? new int[Shifts.Count]);
            _holidayCount = staff.ToDictionary(s => s, s => History(s)?.Holiday ?? 0);
            _nationalCount = staff.ToDictionary(s => s, s => History(s) is StaffHistory h ? h.Holiday - h.Weekend : 0);
            _periodTotal = staff.ToDictionary(s => s, _ => 0);
            _periodCount = staff.ToDictionary(s => s, _ => new int[Shifts.Count]);
            _shiftWeights = staff.ToDictionary(s => s, ShiftWeights);
        }

        private readonly IReadOnlyDictionary<StaffMember, StaffHistory>? _history;

        private StaffHistory? History(StaffMember s) =>
            _history != null && _history.TryGetValue(s, out var h) ? h : null;

        public SolveResult Solve(DateOnly start, DateOnly end)
        {
            if (end < start)
                return Fail("終了日は開始日以降の日付を指定してください。");
            if (_staff.Count == 0)
                return Fail("担当者が登録されていません。");

            _start = start;
            _end = end;
            _periodDays = end.DayNumber - start.DayNumber + 1;
            // 初日の深夜と、最終日の昼・準夜は配分しない（Shifts.IsServed）
            int totalSlots = 0;
            for (var d = start; d <= end; d = d.AddDays(1))
                totalSlots += Shifts.All.Count(shift => Shifts.IsServed(d, shift, start, end));
            int totalCapacity = _staff.Sum(s => MaxPossibleAssignments(s, start, end));
            if (totalCapacity < totalSlots)
            {
                return Fail("担当者の割り当て可能日数（割り当て間隔日数と、週・月の回数の上限を考慮）の合計が、必要なシフト数に足りません。" +
                             "担当者を増やす、割り当て間隔日数を短くする、期間を短くするなどしてください。" +
                             $"（必要シフト数: {totalSlots}, 最大割り当て可能数の合計: {totalCapacity}）");
            }

            // 期間中に1日でも昼シフトに入れる人は、今回昼シフトを最低1回入れる（必ず守る条件）
            _needsDay.Clear();
            for (var d = start; d <= end; d = d.AddDays(1))
                foreach (var s in _staff)
                    if (CanWork(s, d, ShiftType.Day)) _needsDay.Add(s);

            // 割り当て不可日や回数の上限で均等な回数（floor 回）に届かない人は、入れる最大回数に固定して差1以下の対象から外し、
            // 残りの枠を残りの人で分ける（残りの人の floor が上がって届かなくなる人が出たら、その人も外す）
            _capacity.Clear();
            foreach (var s in _staff) _capacity[s] = MaxPossibleAssignments(s, start, end);
            _exempt.Clear();
            int extra;
            while (true)
            {
                int rest = _staff.Count - _exempt.Count;
                int slots = totalSlots - _exempt.Sum(s => _capacity[s]);
                _floor = slots / rest;
                extra = slots % rest;
                var add = _staff.Where(s => !_exempt.Contains(s) && _capacity[s] < _floor).ToList();
                if (add.Count == 0) break;
                _exempt.UnionWith(add);
            }

            // 回数の条件を段階的にゆるめながら解く
            CountBalance? balance = null;
            foreach (var level in new[] { CountBalance.CumulativeMinimized, CountBalance.PeriodEven, CountBalance.Relaxed })
            {
                if (SetLimits(extra, level) && Search(start, end))
                {
                    balance = level;
                    break;
                }
            }

            if (balance == null)
            {
                if (_aborted)
                {
                    return Fail("条件を満たす割り当ての探索が複雑すぎて、規定の探索回数内に解を求められませんでした。" +
                                "期間を短くする、割り当て間隔日数を短くするなど条件を緩和して再度お試しください。");
                }
                return Fail("必ず守る条件をすべて満たすシフト表を作成できませんでした。" +
                             "（全員に今回昼シフトを最低1回入れることも条件に含みます）" +
                             "担当者数、割り当て不可日、割り当て間隔日数、週・月の回数の上限などの条件を見直してください。");
            }

            Improve();

            return new SolveResult
            {
                Success = true,
                Assignments = new Dictionary<Slot, StaffMember>(_assignment),
                Balance = balance.Value,
                Exempt = balance == CountBalance.Relaxed
                    ? new()
                    : _staff.Where(_exempt.Contains).Select(s => (s.Name, _periodTotal[s])).ToList(),
                NoDayShift = _staff.Where(LacksDay).Select(s => s.Name).ToList(),
            };
        }

        /// <summary>
        /// 今回の最低・最高回数を決める。
        /// CumulativeMinimized・PeriodEven: 各人 floor 回か floor+1 回で、floor+1 回の人はちょうど extra 人。
        ///   CumulativeMinimized では、前回・前々回の合計が少ない順に extra 人を floor+1 回にする
        ///   （境目と同じ合計の人が複数いるときは、その人たちの中から残りの人数分を選べるようにする）。
        ///   どちらも、floor 回までしか入れない人は floor+1 回の候補から外す。
        /// Relaxed: 回数の制限なし。
        /// floor+1 回にできる人が extra 人に足りず、差1以下にできないと分かれば false。
        /// </summary>
        private bool SetLimits(int extra, CountBalance level)
        {
            _minTotal.Clear();
            _maxTotal.Clear();
            _quotaGroup.Clear();
            _atMaxGroup = 0;
            if (level == CountBalance.Relaxed)
            {
                foreach (var s in _staff)
                {
                    _minTotal[s] = 0;
                    _maxTotal[s] = int.MaxValue;
                }
                return true;
            }

            foreach (var s in _staff)
            {
                if (_exempt.Contains(s))
                {
                    _minTotal[s] = _maxTotal[s] = _capacity[s];
                    continue;
                }
                _minTotal[s] = _floor;
                _maxTotal[s] = extra == 0 || _capacity[s] == _floor ? _floor : _floor + 1;
            }
            if (extra == 0) return true;

            bool cumulative = level == CountBalance.CumulativeMinimized;
            var targets = _staff.Where(s => !_exempt.Contains(s) && _capacity[s] > _floor).ToList();
            if (targets.Count < extra) return false;

            if (!cumulative)
            {
                _quotaGroup.UnionWith(targets);
                _groupQuota = extra;
                return true;
            }

            int Past(StaffMember s) => History(s)?.Total ?? 0;
            int border = targets.Select(Past).OrderBy(p => p).ElementAt(extra - 1);
            int below = 0;
            foreach (var s in targets)
            {
                int p = Past(s);
                if (p < border) { _minTotal[s] = _floor + 1; below++; }
                else if (p > border) _maxTotal[s] = _floor;
                else _quotaGroup.Add(s);
            }
            _groupQuota = extra - below;
            return true;
        }

        /// <summary>
        /// 数え上げだけで解が無いと分かるか（探索で 100 万ノードを使い切るのを避ける、必要条件の判定）。
        /// シフトの組み合わせ T ごとに、「T の中のシフトにしか入れない人の最低回数の合計」と
        /// 「T に昼が入っていれば、T の外にも入れる人の昼シフト最低1回の分」を足した数が、T のシフトの枠の数を超えたら解は無い。
        /// </summary>
        private bool CountsCannotFit()
        {
            for (int t = 1; t <= (int)ShiftFlags.All; t++)
            {
                var set = (ShiftFlags)t;
                long need = 0;
                foreach (var s in _staff)
                {
                    int dayNeed = set.HasFlag(ShiftFlags.Day) && _needsDay.Contains(s) ? 1 : 0;
                    if ((s.Shifts & ~set) == ShiftFlags.None) need += Math.Max(_minTotal[s], dayNeed);
                    else need += dayNeed;
                }
                long slots = 0;
                for (var d = _start; d <= _end; d = d.AddDays(1))
                    slots += Shifts.All.Count(shift => set.HasFlag(Shifts.Flag(shift)) && Shifts.IsServed(d, shift, _start, _end));
                if (need > slots) return true;
            }
            return false;
        }

        private bool Search(DateOnly start, DateOnly end)
        {
            _aborted = false;
            if (CountsCannotFit()) return false;

            _unassigned.Clear();
            for (var d = start; d <= end; d = d.AddDays(1))
            {
                foreach (var shift in Shifts.All)
                    if (Shifts.IsServed(d, shift, start, end)) _unassigned.Add(new Slot(d, shift));
            }
            _nodeCount = 0;
            _aborted = false;

            return Backtrack();
        }

        private static SolveResult Fail(string message) => new() { Success = false, ErrorMessage = message };

        /// <summary>そのシフトを配分する日で（初日の深夜・最終日の昼と準夜ではなく）、s が入れるか。</summary>
        private bool CanWork(StaffMember s, DateOnly d, ShiftType shift) =>
            Shifts.IsServed(d, shift, _start, _end) && s.CanWork(d, shift);

        /// <summary>
        /// ある担当者が期間中に理論上（他の担当者との競合を無視して）割り当てられ得る最大回数を求める
        /// （早い日から貪欲に採用するのが、割り当て間隔と週・月の回数の上限の下での最適解になる）。
        /// </summary>
        private int MaxPossibleAssignments(StaffMember s, DateOnly start, DateOnly end)
        {
            if (s.ShiftMonthlyMax != null) return MaxWithShiftLimits(s, start, end);

            int count = 0;
            var picker = new EarliestPicker(this, s);
            for (var d = start; d <= end; d = d.AddDays(1))
            {
                if (picker.CanTake(d) && Shifts.All.Any(shift => CanWork(s, d, shift)))
                {
                    picker.Take(d);
                    count++;
                }
            }
            return count;
        }

        /// <summary>
        /// シフト別の上限がある人の最大回数。どのシフトに入るかで残りが変わり、早い日から選ぶだけでは求まらないので、
        /// 「次に入れるまでの日数・今週の回数・今月の回数・今月のシフト別の回数」ごとの最大を1日ずつ進めて求める。
        /// </summary>
        private int MaxWithShiftLimits(StaffMember s, DateOnly start, DateOnly end)
        {
            var max = s.ShiftMonthlyMax!;
            var states = new Dictionary<(int Wait, int Week, int Month, int A, int B, int C), int> { [default] = 0 };
            for (var d = start; d <= end; d = d.AddDays(1))
            {
                bool newWeek = d > start && StaffMember.WeekOf(d) != StaffMember.WeekOf(d.AddDays(-1));
                bool newMonth = d > start && StaffMember.MonthOf(d) != StaffMember.MonthOf(d.AddDays(-1));
                var next = new Dictionary<(int, int, int, int, int, int), int>();
                void Put((int, int, int, int, int, int) key, int n)
                {
                    if (!next.TryGetValue(key, out var old) || old < n) next[key] = n;
                }
                foreach (var (state, n) in states)
                {
                    var (wait, week, month, a, b, c) = state;
                    if (newWeek) week = 0;
                    // シフト別の上限も月ごとなので、月が変わったら数え直す
                    if (newMonth) month = a = b = c = 0;
                    Put((Math.Max(0, wait - 1), week, month, a, b, c), n);
                    if (wait > 0 || week >= (s.WeeklyMax ?? int.MaxValue) || month >= (s.MonthlyMax ?? int.MaxValue)) continue;
                    // 上限のない項目は数えない（状態を増やさないため）
                    int w2 = s.WeeklyMax == null ? 0 : week + 1, m2 = s.MonthlyMax == null ? 0 : month + 1;
                    foreach (var shift in Shifts.All)
                    {
                        int used = shift == ShiftType.Day ? a : shift == ShiftType.Evening ? b : c;
                        if (!CanWork(s, d, shift) || used >= (max[(int)shift] ?? int.MaxValue)) continue;
                        int add = max[(int)shift] == null ? 0 : 1;
                        Put((_minGapDays - 1, w2, m2, a + (shift == ShiftType.Day ? add : 0), b + (shift == ShiftType.Evening ? add : 0),
                            c + (shift == ShiftType.Night ? add : 0)), n + 1);
                    }
                }
                states = next;
            }
            return states.Values.Max();
        }

        /// <summary>
        /// シフト別の上限から決まる、月に入れる回数の上限。入れるシフトのすべてにシフト別の上限があれば、その合計。それ以外は上限なし（null）。
        /// </summary>
        private static int? ShiftSumMonthlyMax(StaffMember s)
        {
            if (s.ShiftMonthlyMax is not { } max) return null;
            int sum = 0;
            foreach (var shift in Shifts.All)
            {
                if (!s.Allows(shift)) continue;
                if (max[(int)shift] is not int n) return null;
                sum += n;
            }
            return sum;
        }

        /// <summary>月の回数の上限。「月何回まで」（MonthlyMax）と、シフト別の上限の合計の小さいほう。どちらもなければ null。</summary>
        private static int? EffectiveMonthlyMax(StaffMember s) =>
            (s.MonthlyMax, ShiftSumMonthlyMax(s)) switch
            {
                (int m, int sum) => Math.Min(m, sum),
                (int m, null) => m,
                (null, int sum) => sum,
                _ => null,
            };

        /// <summary>s が、d の月に shift をシフト別の上限まで使い切っているか。</summary>
        private bool IsShiftFull(StaffMember s, ShiftType shift, DateOnly d) =>
            s.ShiftMonthlyMax?[(int)shift] is int max &&
            _monthShiftCount.TryGetValue((s, StaffMember.MonthOf(d)), out var counts) && counts[(int)shift] >= max;

        // 各人の月（MonthOf）ごとのシフト別の回数（シフト別の上限がある人だけ数える）
        private readonly Dictionary<(StaffMember, int), int[]> _monthShiftCount = new();

        private void CountMonthShift(StaffMember s, Slot slot, int add)
        {
            if (s.ShiftMonthlyMax == null) return;
            var key = (s, StaffMember.MonthOf(slot.Date));
            if (!_monthShiftCount.TryGetValue(key, out var counts)) _monthShiftCount[key] = counts = new int[Shifts.Count];
            counts[(int)slot.Shift] += add;
        }

        /// <summary>
        /// 早い日から順に、割り当て間隔と週・月の回数の上限を守って日を選んでいくための状態。
        /// シフト別の上限は合計だけを見る（実際より多めに数えることはあっても、少なく数えることはない）。
        /// 上限の残りは、すでに割り当てた回数（_staffDates）を引いて数える。日付は昇順に渡すこと。
        /// </summary>
        private struct EarliestPicker
        {
            private readonly ScheduleSolver _solver;
            private readonly StaffMember _s;
            private DateOnly? _last;
            private readonly int? _monthlyMax;
            private int _week, _weekLeft, _month, _monthLeft;

            public EarliestPicker(ScheduleSolver solver, StaffMember s)
            {
                _solver = solver;
                _s = s;
                _monthlyMax = EffectiveMonthlyMax(s);
                _last = null;
                _week = _month = -1;
                _weekLeft = _monthLeft = 0;
            }

            public bool CanTake(DateOnly d)
            {
                if (_last != null && d.DayNumber - _last.Value.DayNumber < _solver._minGapDays) return false;
                if (_s.WeeklyMax is int weekly)
                {
                    int week = StaffMember.WeekOf(d);
                    if (week != _week) { _week = week; _weekLeft = weekly - _solver.CountInWeek(_s, d); }
                    if (_weekLeft <= 0) return false;
                }
                if (_monthlyMax is int monthly)
                {
                    int month = StaffMember.MonthOf(d);
                    if (month != _month) { _month = month; _monthLeft = monthly - _solver.CountInMonth(_s, d); }
                    if (_monthLeft <= 0) return false;
                }
                return true;
            }

            public void Take(DateOnly d)
            {
                _last = d;
                _weekLeft--;
                _monthLeft--;
            }
        }

        // d と同じ週（日曜〜土曜）・同じ月に、s が今すでに割り当てられている回数
        private int CountInWeek(StaffMember s, DateOnly d)
        {
            int n = 0;
            foreach (var x in _staffDates[s]) if (StaffMember.WeekOf(x) == StaffMember.WeekOf(d)) n++;
            return n;
        }

        private int CountInMonth(StaffMember s, DateOnly d)
        {
            int n = 0;
            foreach (var x in _staffDates[s]) if (StaffMember.MonthOf(x) == StaffMember.MonthOf(d)) n++;
            return n;
        }

        private bool Backtrack()
        {
            // 全スロットが埋まっても、昼シフトが0回のままの人がいれば解ではない
            if (_unassigned.Count == 0) return !_needsDay.Any(LacksDay);

            _nodeCount++;
            if (_nodeCount > NodeLimit)
            {
                _aborted = true;
                return false;
            }

            int bestIdx = -1;
            List<StaffMember>? bestCandidates = null;
            int bestCount = int.MaxValue;
            for (int i = 0; i < _unassigned.Count; i++)
            {
                var candidates = GetCandidates(_unassigned[i]);
                if (candidates.Count < bestCount)
                {
                    bestCount = candidates.Count;
                    bestIdx = i;
                    bestCandidates = candidates;
                    if (bestCount == 0) break;
                }
            }

            if (bestCount == 0 || bestCandidates == null) return false;
            if (!EveryoneCanReachMin()) return false;
            if (!EveryoneCanGetDay()) return false;

            var slot = _unassigned[bestIdx];
            OrderCandidates(bestCandidates, slot);

            _unassigned.RemoveAt(bestIdx);
            foreach (var candidate in bestCandidates)
            {
                Assign(slot, candidate);
                if (Backtrack()) return true;
                Unassign(slot, candidate);

                if (_aborted)
                {
                    _unassigned.Insert(bestIdx, slot);
                    return false;
                }
            }
            _unassigned.Insert(bestIdx, slot);
            return false;
        }

        /// <summary>
        /// 残りのスロットで、全員が今回の最低回数に届く見込みがあるか。
        /// 割り当て間隔と週・月の回数の上限を守って入れる日を早い日から数え、足りない人がいればこの先は行き詰まるので打ち切る。
        /// </summary>
        private bool EveryoneCanReachMin()
        {
            var dates = _unassigned.Select(s => s.Date).Distinct().OrderBy(d => d).ToList();
            foreach (var s in _staff)
            {
                int need = _minTotal[s] - _periodTotal[s];
                if (need <= 0) continue;

                int total = 0;
                var picker = new EarliestPicker(this, s);
                foreach (var d in dates)
                {
                    if (!picker.CanTake(d) || !IsOpenFor(s, d)) continue;
                    total++;
                    picker.Take(d);
                    if (total >= need) break;
                }
                if (total < need) return false;
            }
            return true;
        }

        /// <summary>
        /// まだ今回昼シフトが0回の人それぞれに、残りの昼シフトのうち入れるものが1つ以上あるか
        /// （その人数が残りの昼シフトの数を超えていないかも見る）。
        /// 足りなければこの先は行き詰まるので打ち切る。
        /// </summary>
        private bool EveryoneCanGetDay()
        {
            // 昼シフトが0回の人の数が、残りの昼シフトの数より多ければ、全員には行き渡らない
            int lacking = _needsDay.Count(LacksDay);
            if (lacking == 0) return true;
            if (lacking > _unassigned.Count(slot => slot.Shift == ShiftType.Day)) return false;

            foreach (var s in _needsDay)
            {
                if (_periodCount[s][(int)ShiftType.Day] > 0) continue;
                bool found = false;
                foreach (var slot in _unassigned)
                {
                    if (slot.Shift == ShiftType.Day && IsFeasible(slot, s)) { found = true; break; }
                }
                if (!found) return false;
            }
            return true;
        }

        /// <summary>s が「昼シフト最低1回」の対象なのに、今回の昼シフトが0回になっているか。</summary>
        private bool LacksDay(StaffMember s) => _periodCount[s][(int)ShiftType.Day] == 0 && _needsDay.Contains(s);

        // 日付 d のまだ空いているスロットのどれかに s が入れるか（今回の上限回数は見ない）
        private bool IsOpenFor(StaffMember s, DateOnly d)
        {
            foreach (var d2 in _staffDates[s])
            {
                if (Math.Abs(d2.DayNumber - d.DayNumber) < _minGapDays) return false;
            }
            foreach (var shift in Shifts.All)
            {
                if (!_assignment.ContainsKey(new Slot(d, shift)) && CanWork(s, d, shift) && !IsShiftFull(s, shift, d)) return true;
            }
            return false;
        }

        private List<StaffMember> GetCandidates(Slot slot)
        {
            var result = new List<StaffMember>();
            foreach (var s in _staff)
            {
                if (IsFeasible(slot, s)) result.Add(s);
            }
            return result;
        }

        /// <summary>現在の割り当て状態で、担当者 s を slot に割り当てても全条件を満たすか。</summary>
        private bool IsFeasible(Slot slot, StaffMember s)
        {
            if (!CanWork(s, slot.Date, slot.Shift)) return false;

            // 同じ日のほかのシフトに入っている人は不可
            foreach (var otherShift in Shifts.All)
            {
                if (otherShift == slot.Shift) continue;
                if (_assignment.TryGetValue(new Slot(slot.Date, otherShift), out var otherStaff) && ReferenceEquals(otherStaff, s))
                    return false;
            }

            if (!WithinLimit(s, _periodTotal[s] + 1)) return false;

            foreach (var d in _staffDates[s])
            {
                if (Math.Abs(d.DayNumber - slot.Date.DayNumber) < _minGapDays) return false;
            }

            if (s.WeeklyMax is int weekly && CountInWeek(s, slot.Date) >= weekly) return false;
            if (s.MonthlyMax is int monthly && CountInMonth(s, slot.Date) >= monthly) return false;
            if (IsShiftFull(s, slot.Shift, slot.Date)) return false;
            return true;
        }

        // 土日以外の祝日（休日のうち土曜・日曜でない日）
        private bool IsNational(DateOnly date) => _isHoliday(date) && date.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday);

        private void OrderCandidates(List<StaffMember> candidates, Slot slot)
        {
            bool holiday = _isHoliday(slot.Date);
            bool national = IsNational(slot.Date);
            candidates.Sort((a, b) =>
            {
                // 今回の回数の条件で行き詰まらないよう、最低回数までの残りが多い人（今回の回数が少ない人）を最優先にする
                int restA = _periodTotal[a] - _minTotal[a];
                int restB = _periodTotal[b] - _minTotal[b];
                if (restA != restB) return restA.CompareTo(restB);

                // 昼シフトでは、今回まだ昼シフトが0回の人を優先する
                if (slot.Shift == ShiftType.Day)
                {
                    bool needA = LacksDay(a), needB = LacksDay(b);
                    if (needA != needB) return needA ? -1 : 1;
                }

                // 祝日スロットでは、祝日の回数が少ない人を先にする
                if (national && _nationalCount[a] != _nationalCount[b])
                    return _nationalCount[a].CompareTo(_nationalCount[b]);

                if (holiday && _holidayCount[a] != _holidayCount[b])
                    return _holidayCount[a].CompareTo(_holidayCount[b]);

                int totalA = _count[a].Sum();
                int totalB = _count[b].Sum();
                if (totalA != totalB) return totalA.CompareTo(totalB);

                // このシフトの今回の回数が、その人の入れるシフトの平均より少ない人を優先する
                int balA = ShiftLead(a, slot.Shift), balB = ShiftLead(b, slot.Shift);
                if (balA != balB) return balA.CompareTo(balB);

                return string.CompareOrdinal(a.Name, b.Name);
            });
        }

        /// <summary>
        /// s の今回の shift の回数が、目標の割合（ShiftWeights。ふつうは均等）よりどれだけ多いか（割合の合計を掛けて整数にした値）。
        /// 負なら、そのシフトがほかのシフトより少ない。
        /// </summary>
        private int ShiftLead(StaffMember s, ShiftType shift)
        {
            var weights = _shiftWeights[s];
            return weights.Sum() * _periodCount[s][(int)shift] - weights[(int)shift] * _periodTotal[s];
        }

        /// <summary>
        /// 昼・準夜・夜の回数の目標の割合。ふつうは入れるシフトを 1:1 にする。
        /// 入れるシフトのすべてにシフト別の上限がある人は、その上限の割合にする（「昼は1回・夜は2回まで」なら 1:2）。
        /// </summary>
        private static int[] ShiftWeights(StaffMember s)
        {
            bool byLimit = Shifts.All.All(shift => !s.Allows(shift) || s.ShiftMonthlyMax?[(int)shift] != null);
            return Shifts.All.Select(shift => !s.Allows(shift) ? 0 : byLimit ? s.ShiftMonthlyMax![(int)shift]!.Value : 1).ToArray();
        }

        /// <summary>s の今回の回数が count になっても、最高回数と「最高回数に達してよい人数」の範囲内か。</summary>
        private bool WithinLimit(StaffMember s, int count) =>
            count < _maxTotal[s] ||
            (count == _maxTotal[s] && (!_quotaGroup.Contains(s) || _atMaxGroup < _groupQuota));

        private void Assign(Slot slot, StaffMember staff)
        {
            _assignment[slot] = staff;
            _staffDates[staff].Add(slot.Date);
            _count[staff][(int)slot.Shift]++;
            _periodCount[staff][(int)slot.Shift]++;
            CountMonthShift(staff, slot, 1);
            if (_isHoliday(slot.Date)) _holidayCount[staff]++;
            if (IsNational(slot.Date)) _nationalCount[staff]++;
            if (++_periodTotal[staff] == _maxTotal[staff] && _quotaGroup.Contains(staff)) _atMaxGroup++;
        }

        private void Unassign(Slot slot, StaffMember staff)
        {
            _assignment.Remove(slot);
            _staffDates[staff].Remove(slot.Date);
            _count[staff][(int)slot.Shift]--;
            _periodCount[staff][(int)slot.Shift]--;
            CountMonthShift(staff, slot, -1);
            if (_isHoliday(slot.Date)) _holidayCount[staff]--;
            if (IsNational(slot.Date)) _nationalCount[staff]--;
            if (_periodTotal[staff]-- == _maxTotal[staff] && _quotaGroup.Contains(staff)) _atMaxGroup--;
        }

        /// <summary>
        /// 均等性の評価値（小さいほど良い）。総割当回数・休日割当回数・祝日（土日以外）割当回数の二乗和（スロット総数が一定なので分散の最小化と同値）と、
        /// 各担当者の昼・準夜・夜の回数の偏り（今回の期間内と、1年分の累計の両方。ShiftImbalance）を重み付けして合計する。
        /// 全員の合計回数がそろい、各人の中で昼・準夜・夜がそろえば、昼・準夜・夜それぞれの回数も人の間でそろう。
        /// 今回の回数の二乗和も加える（今回の差1以下の条件を外して解いた場合に、今回の回数もなるべくそろえるため。
        /// 条件を守っている場合は一定値なので結果に影響しない）。
        /// </summary>
        private long Cost()
        {
            long cost = 0;
            foreach (var s in _staff) cost += StaffCost(s);
            return cost;
        }

        /// <summary>評価値のうち、担当者 s の分（評価値はこれの全員分の合計）。</summary>
        private long StaffCost(StaffMember s)
        {
            long total = _count[s].Sum();
            long holiday = _holidayCount[s];
            long national = _nationalCount[s];
            long period = _periodTotal[s];
            long cost = WeightTotal * total * total + WeightHoliday * holiday * holiday + WeightNational * national * national + WeightTotal * period * period;
            // 昼・準夜・夜の回数は、今回の期間内と、1年分（前回・前々回＋今回）の累計の両方で 1:1:1（シフト別の上限がある人はその割合）に近づける
            cost += WeightShiftBalance * (ShiftImbalance(s, _periodCount[s]) + ShiftImbalance(s, _count[s]));
            return cost + WeightSpacing * SpacingPenalty(s);
        }

        /// <summary>
        /// s が入れるシフトの回数の、目標の割合（ShiftWeights）からの偏り。各シフトの「割合の合計×回数−割合×合計回数」の二乗和を、
        /// 割合の合計で割った値で、目標どおりなら0、外れるほど大きい。割合が均等（m 種類）なら m×（各回数の二乗和）−（回数の合計）² になり、
        /// 合計回数が同じなら回数の分散に比例する（2シフトなら「昼回数−夜回数」の二乗と同じ）。1種類しか入れない人は常に0。
        /// </summary>
        private long ShiftImbalance(StaffMember s, int[] counts)
        {
            var weights = _shiftWeights[s];
            long weightSum = 0, sum = 0, squares = 0;
            for (int i = 0; i < Shifts.Count; i++)
            {
                if (weights[i] == 0) continue;
                weightSum += weights[i];
                sum += counts[i];
            }
            for (int i = 0; i < Shifts.Count; i++)
            {
                if (weights[i] == 0) continue;
                long diff = weightSum * counts[i] - weights[i] * sum;
                squares += diff * diff;
            }
            return squares / weightSum;
        }

        /// <summary>
        /// 当番どうしの間隔が詰まっている度合い。期間の日数を今回の回数で割った日数（均等に散らしたときの間隔）を目安にし、
        /// 続けて入る2回の間隔がそれより短い分の二乗を合計する（間隔が目安以上なら0）。
        /// </summary>
        private long SpacingPenalty(StaffMember s)
        {
            var dates = _staffDates[s];
            int n = dates.Count;
            if (n < 2) return 0;
            int ideal = _periodDays / n;
            Span<int> days = stackalloc int[n];
            for (int i = 0; i < n; i++) days[i] = dates[i].DayNumber;
            days.Sort();
            long penalty = 0;
            for (int i = 1; i < n; i++)
            {
                int shortBy = ideal - (days[i] - days[i - 1]);
                if (shortBy > 0) penalty += (long)shortBy * shortBy;
            }
            return penalty;
        }

        /// <summary>
        /// バックトラッキングで得た解を焼きなまし法で改善する。
        /// 近傍操作は「1スロットの担当者を別の人に付け替える」「2スロットの担当者を入れ替える」の2種類で、
        /// 全条件（不可日・同じ日に2つ以上のシフト・割り当て間隔・週と月の回数の上限）を満たす操作のみを試す。
        /// 乱数の種は固定しないので、ボタンを押すたびに別の案になる。打ち切りは時間ではなく試す回数（ImproveIterations）で、
        /// PC の速さによって改善の度合いが変わらないようにしている。
        /// </summary>
        private void Improve()
        {
            var slots = _assignment.Keys.ToList();
            if (slots.Count < 2 || _staff.Count < 2) return;

            var rng = new Random();
            long current = Cost();
            long best = current;
            var bestAssignment = new Dictionary<Slot, StaffMember>(_assignment);
            double temperature = InitialTemperature;

            for (long iter = 0; iter < ImproveIterations; iter++)
            {
                if ((iter & 1023) == 0)
                {
                    double progress = iter / (double)ImproveIterations;
                    temperature = InitialTemperature * Math.Pow(FinalTemperature / InitialTemperature, progress);
                }

                var s1 = slots[rng.Next(slots.Count)];
                var a = _assignment[s1];

                if (rng.Next(2) == 0)
                {
                    // 付け替え: s1 の担当を a から b へ
                    var b = _staff[rng.Next(_staff.Count)];
                    if (ReferenceEquals(a, b)) continue;

                    Unassign(s1, a);
                    // a が今回の最低回数を下回る付け替えはしない（今回の差1以下を崩さないため）
                    if (_periodTotal[a] < _minTotal[a] || !IsFeasible(s1, b))
                    {
                        Assign(s1, a);
                        continue;
                    }
                    // 評価値は担当者ごとの和なので、変わる2人の分だけ計算し直す
                    Assign(s1, a);
                    long before = StaffCost(a) + StaffCost(b);
                    Unassign(s1, a);
                    Assign(s1, b);

                    long next = current - before + StaffCost(a) + StaffCost(b);
                    if (!LacksDay(a) && Accept(next - current, temperature, rng))
                    {
                        current = next;
                    }
                    else
                    {
                        Unassign(s1, b);
                        Assign(s1, a);
                    }
                }
                else
                {
                    // 入れ替え: s1 と s2 の担当者を交換
                    var s2 = slots[rng.Next(slots.Count)];
                    var b = _assignment[s2];
                    if (ReferenceEquals(a, b)) continue;

                    long before = StaffCost(a) + StaffCost(b);
                    Unassign(s1, a);
                    Unassign(s2, b);
                    bool ok = IsFeasible(s1, b);
                    if (ok)
                    {
                        Assign(s1, b);
                        ok = IsFeasible(s2, a);
                        if (!ok) Unassign(s1, b);
                    }
                    if (!ok)
                    {
                        Assign(s1, a);
                        Assign(s2, b);
                        continue;
                    }
                    Assign(s2, a);

                    long next = current - before + StaffCost(a) + StaffCost(b);
                    if (!LacksDay(a) && !LacksDay(b) && Accept(next - current, temperature, rng))
                    {
                        current = next;
                    }
                    else
                    {
                        Unassign(s1, b);
                        Unassign(s2, a);
                        Assign(s1, a);
                        Assign(s2, b);
                    }
                }

                if (current < best)
                {
                    best = current;
                    bestAssignment = new Dictionary<Slot, StaffMember>(_assignment);
                }
            }

            // 最良解に戻す
            RestoreAssignment(bestAssignment);
        }

        private void RestoreAssignment(Dictionary<Slot, StaffMember> assignment)
        {
            foreach (var (slot, staff) in _assignment.ToList()) Unassign(slot, staff);
            foreach (var (slot, staff) in assignment) Assign(slot, staff);
        }

        private static bool Accept(long delta, double temperature, Random rng) =>
            delta <= 0 || rng.NextDouble() < Math.Exp(-delta / temperature);
    }
}
