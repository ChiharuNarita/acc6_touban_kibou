using Microsoft.AspNetCore.Mvc.ViewFeatures;

namespace acc6_touban_kibou.Services;

/// <summary>
/// 次に表示するページの右上に、3秒で消えるトーストを出す（_Layout.cshtml が表示する）。
/// </summary>
public static class ToastExtensions
{
    public static void SetToast(this ITempDataDictionary tempData, string message, bool isError = false)
    {
        tempData["Toast"] = message;
        if (isError) tempData["ToastStyle"] = "toast-error";
    }

    // ログアウトしたときのトースト（赤）
    public static void SetLogoutToast(this ITempDataDictionary tempData) => tempData.SetRedToast("ログアウトしました");

    // ログアウトと同じ赤のトースト（ユーザーの削除など）
    public static void SetRedToast(this ITempDataDictionary tempData, string message)
    {
        tempData["Toast"] = message;
        tempData["ToastStyle"] = "toast-logout";
    }
}
