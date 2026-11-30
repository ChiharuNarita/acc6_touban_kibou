using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Html;

namespace acc6_touban_kibou.Services;

/// <summary>
/// お知らせの文面を HTML にする。文面はすべてエスケープしたうえで、
/// [b]…[/b] を太字、[u]…[/u] を下線、[red]…[/red] を赤字にだけ置き換える（管理者ページの装飾ボタンが付ける印）。
/// wwwroot/js/notice-editor.js は保存時に、編集欄の見た目を同じ規則の印に直す。
/// </summary>
public static class NoticeFormatter
{
    private static readonly Regex Bold = new(@"\[b\](.*?)\[/b\]", RegexOptions.Singleline);
    private static readonly Regex Underline = new(@"\[u\](.*?)\[/u\]", RegexOptions.Singleline);
    private static readonly Regex Red = new(@"\[red\](.*?)\[/red\]", RegexOptions.Singleline);

    public static IHtmlContent ToHtml(string? text)
    {
        var html = WebUtility.HtmlEncode(text ?? "");
        html = Bold.Replace(html, "<strong>$1</strong>");
        html = Underline.Replace(html, "<u>$1</u>");
        html = Red.Replace(html, "<span class=\"text-red\">$1</span>");
        return new HtmlString(html);
    }
}
