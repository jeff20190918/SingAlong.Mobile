namespace SingAlong.Mobile.Services;

internal static class SearchHintSession
{
    private static bool _shown;

    public static async Task ShowOnceAsync(Page page)
    {
        if (_shown) return;
        _shown = true;
        await page.DisplayAlert("搜尋後貼回 App",
            "在瀏覽器找到圖片或歌詞後先複製，返回 App，再按「貼上圖片」或「貼上剪貼簿」。本次開啟只提示一次。",
            "知道了");
    }
}
