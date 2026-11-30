using System.Text.Json.Serialization;

namespace acc6_touban_kibou.Models;

/// <summary>
/// 管理者ページで設定する内容（お知らせの文面と、シフト希望の受付期間）。
/// </summary>
public class SiteSettings
{
    public string Notice { get; set; } = "";
    // 運転期（年＋期番号 1～3）。過去の配分結果ファイル toubanYYYY-N.txt の YYYY と N に対応し、ShiftRequest.Period には「YYYY_N」で保存する
    public int? PeriodYear { get; set; }
    public int? PeriodNo { get; set; }
    public DateOnly? PeriodStart { get; set; }
    public DateOnly? PeriodEnd { get; set; }
    // 提出締切（任意、日本時間の日時）。フォームの対象期間の欄に赤字で表示する。この日時で受付を終える
    public DateTime? Deadline { get; set; }

    // 締切の日時になったら（それ以降は）提出も修正もできない
    public bool IsClosed(DateTime japanNow) => Deadline.HasValue && japanNow >= Deadline.Value;

    // 募集中か。管理者ページの「募集を開始」で true、「募集を停止」で false。「期間を保存」では変えない
    public bool IsOpen { get; set; }

    // 運転期と受付期間がそろって設定されているか（計算で出す値なので settings.json には書かない）
    [JsonIgnore]
    public bool HasPeriod =>
        PeriodYear.HasValue && PeriodNo.HasValue && PeriodStart.HasValue && PeriodEnd.HasValue;

    // 職員のフォームにカレンダーを出すのは、期間がそろっていて募集中のときだけ
    [JsonIgnore]
    public bool IsAccepting => HasPeriod && IsOpen;

    public bool IsInPeriod(DateOnly date) =>
        HasPeriod && date >= PeriodStart!.Value && date <= PeriodEnd!.Value;

    // 例: 2026年度 第Ⅲ期
    [JsonIgnore]
    public string PeriodLabel => HasPeriod ? PeriodText.FiscalLabel(PeriodYear!.Value, PeriodNo!.Value) : "";
}

public static class PeriodText
{
    public const int MaxNo = 3;
    private static readonly string[] Roman = { "", "Ⅰ", "Ⅱ", "Ⅲ" };

    public static string RomanNo(int no) => no >= 1 && no <= MaxNo ? Roman[no] : no.ToString();

    // 例: 2026年度 第Ⅲ期（画面に出す運転期の書き方は、すべてこれにそろえる）
    public static string FiscalLabel(int year, int no) => $"{year}年度 第{RomanNo(no)}期";
}
