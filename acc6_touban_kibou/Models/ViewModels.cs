namespace acc6_touban_kibou.Models;

public record UserInfo(string Email, string? Name);

public class HomeViewModel
{
    public string Notice { get; init; } = "";
    public string? Error { get; init; }
    public string? Email { get; init; }
}

public class ShiftFormViewModel
{
    public required UserInfo User { get; init; }
    public required SiteSettings Settings { get; init; }
    public required ShiftRequest Draft { get; init; }
    // 配分対象外（Staff.Exclude = 1）の人のとき true
    public bool IsExcluded { get; init; }
    // 毎週決まって入れない曜日とシフト（登録がなければ空）
    public WeekdayNg WeekdayNg { get; init; } = new();
    // 提出したあとに条件が変わったので、提出した内容に条件の日のグレーを足して開いているか
    public bool WeekdayNgAdded { get; init; }
    // 提出したあとに管理者が加えた・外した担当シフト（記号）。提出した内容に反映して開いている
    public List<string> AddedShifts { get; init; } = new();
    public List<string> RemovedShifts { get; init; } = new();
    // 本人の詳細設定（回数の上限と曜日別の NG）。DB から読めなかったときは null。CanSaveShiftMax は、シフト別の上限を保存する列が DB にあるか
    public StaffDetail? Detail { get; init; }
    public bool CanSaveShiftMax { get; init; }
    public required List<CalendarMonth> Months { get; init; }
    // 管理者ページの「シフト希望を提出」から開いたとき true（管理者ページへ戻るリンクを出す）
    public bool FromAdmin { get; init; }
    // 提出締切の日になり、受付を終えたとき true（フォームは出さない）
    public bool IsClosed { get; init; }
    // この期に提出済みなら、最後に提出した日時（前回の内容をフォームに入れてある）
    public DateTime? PreviousSubmittedAt { get; init; }
    // 前回の提出を DB から読めなかったときのメッセージ
    public string? PreviousError { get; init; }
}

// Off は、その日に入れないシフトの記号
public record ConfirmRow(DateOnly Date, IReadOnlySet<string> Off);

public class ConfirmViewModel
{
    public required UserInfo User { get; init; }
    public required SiteSettings Settings { get; init; }
    public required ShiftRequest Draft { get; init; }
    public required List<ConfirmRow> Rows { get; init; }
}

public class AdminViewModel
{
    public required UserInfo User { get; init; }
    public required SiteSettings Settings { get; init; }
    // 表示している期の提出（運転当番 DB の ShiftRequest）。件数の表示に使う
    public required List<acc6_touban_kibou.Services.SubmittedShiftRequest> Requests { get; init; }
    public string? RequestsError { get; init; }
    // 提出状況の表の行：提出に、パトロールの日を重ねたもの。未提出でもパトロールのある人の行を含む
    public required List<acc6_touban_kibou.Services.RequestRow> Rows { get; init; }
    // 表示している期の受付期間のパトロールシフト（日付順）
    public required List<acc6_touban_kibou.Services.PatrolShift> PatrolShifts { get; init; }
    public string? PatrolError { get; init; }
    public required List<int> YearOptions { get; init; }
    // 提出状況に表示している運転期。「過去の記録を見る」で選んだ期、選んでいなければ今設定されている期（未設定なら null）
    public int? ViewYear { get; init; }
    public int? ViewNo { get; init; }
    // 今設定されている期とは別の期（過去の記録）を表示しているとき true
    public bool IsHistory { get; init; }
    // 「過去の記録を見る」の年の選択肢（提出のある年と、ここ数年）
    public required List<int> HistoryYearOptions { get; init; }
    // 表示している期の配分結果が保存されているとき true（「配分結果を確認」を押せるようにする）
    public bool HasAllocation { get; init; }
}

// 配分の設定のモーダル（_AllocateDialog）。GapDays は最小割当間隔の初期値
public record AllocateDialogModel(SiteSettings Settings, bool HasAllocation, int GapDays = 5);

public class AllocationViewModel
{
    // 今の期の結果を見ているとき、再配分に使う設定（過去の期は配分し直せないので null）
    public SiteSettings? CurrentSettings { get; init; }
    public required UserInfo User { get; init; }
    public required int Year { get; init; }
    public required int No { get; init; }
    // 保存されている配分結果（まだ配分していなければ null）
    public acc6_touban_kibou.Allocation.AllocationResult? Result { get; init; }
    // 配分結果と、今の提出状況との照合（結果がないとき・DB から読めなかったときは null）
    public acc6_touban_kibou.Allocation.AllocationCheck? Check { get; init; }
    public string? CheckError { get; init; }
}

public class PatrolViewModel
{
    public required UserInfo User { get; init; }
    public required SiteSettings Settings { get; init; }
    // 日付ごとの担当者（担当者のいない日は入っていない）
    public required ILookup<DateOnly, acc6_touban_kibou.Services.PatrolShift> Shifts { get; init; }
    // プルダウンに出す職員の氏名（配分対象外の人を除く、ID 順）
    public required List<string> Members { get; init; }
    public string? Error { get; init; }
}

public class StaffViewModel
{
    public required UserInfo User { get; init; }
    public acc6_touban_kibou.Services.StaffTable? Table { get; init; }
    public string? Error { get; init; }
}
