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
    // 今設定されている運転期の提出（運転当番 DB の ShiftRequest）
    public required List<acc6_touban_kibou.Services.SubmittedShiftRequest> Requests { get; init; }
    public string? RequestsError { get; init; }
    public required List<int> YearOptions { get; init; }
    // 提出状況に表示している運転期。「過去の記録を見る」で選んだ期、選んでいなければ今設定されている期（未設定なら null）
    public int? ViewYear { get; init; }
    public int? ViewNo { get; init; }
    // 今設定されている期とは別の期（過去の記録）を表示しているとき true
    public bool IsHistory { get; init; }
    // 「過去の記録を見る」の年の選択肢（提出のある年と、ここ数年）
    public required List<int> HistoryYearOptions { get; init; }
}

public class StaffViewModel
{
    public required UserInfo User { get; init; }
    public acc6_touban_kibou.Services.StaffTable? Table { get; init; }
    public string? Error { get; init; }
}
