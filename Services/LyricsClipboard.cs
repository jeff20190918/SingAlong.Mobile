using System.Net;
using System.Text.RegularExpressions;

namespace SingAlong.Mobile.Services;

internal static class LyricsClipboard
{
    public static async Task<string?> GetTextAsync()
    {
        string? html = null;
        string? text = null;
#if WINDOWS
        var data = Windows.ApplicationModel.DataTransfer.Clipboard.GetContent();
        if (data.Contains(Windows.ApplicationModel.DataTransfer.StandardDataFormats.Html))
            html = await data.GetHtmlFormatAsync();
        if (data.Contains(Windows.ApplicationModel.DataTransfer.StandardDataFormats.Text))
            text = await data.GetTextAsync();
#elif ANDROID
        var clipboard = Android.App.Application.Context.GetSystemService(Android.Content.Context.ClipboardService)
            as Android.Content.ClipboardManager;
        var item = clipboard?.PrimaryClip?.GetItemAt(0);
        html = item?.HtmlText;
        text = item?.Text?.ToString();
#endif
        if (!string.IsNullOrWhiteSpace(html))
        {
            var formatted = HtmlToText(html);
#if ANDROID
            var androidFormatted = string.Empty;
            if (OperatingSystem.IsAndroidVersionAtLeast(24))
                androidFormatted = NormalizeText(
                    Android.Text.Html.FromHtml(html, Android.Text.FromHtmlOptions.ModeLegacy)?.ToString() ?? string.Empty);
            if (CountLines(androidFormatted) > CountLines(formatted))
                formatted = androidFormatted;
#endif
            if (!string.IsNullOrWhiteSpace(formatted) &&
                (formatted.Contains('\n') || string.IsNullOrWhiteSpace(text)))
                return formatted;
        }
        return string.IsNullOrWhiteSpace(text) ? await Clipboard.Default.GetTextAsync() : text;
    }

    private static string HtmlToText(string html)
    {
        var start = html.IndexOf("<!--StartFragment-->", StringComparison.OrdinalIgnoreCase);
        var end = html.IndexOf("<!--EndFragment-->", StringComparison.OrdinalIgnoreCase);
        if (start >= 0 && end > start)
            html = html[(start + "<!--StartFragment-->".Length)..end];

        html = Regex.Replace(html, @"<(script|style)\b[^>]*>.*?</\1\s*>", "", RegexOptions.IgnoreCase | RegexOptions.Singleline);
        html = Regex.Replace(html, @"<br\b[^>]*>|<hr\b[^>]*>", "\n", RegexOptions.IgnoreCase);
        html = Regex.Replace(html, @"</p\s*>|</blockquote\s*>|</li\s*>", "\n\n", RegexOptions.IgnoreCase);
        html = Regex.Replace(html, @"</(div|section|article|ul|ol|tr|h[1-6])\s*>", "\n", RegexOptions.IgnoreCase);
        html = Regex.Replace(html, @"<[^>]+>", " ");
        return NormalizeText(WebUtility.HtmlDecode(html));
    }

    private static string NormalizeText(string text)
    {
        text = text
            .Replace('\u00a0', ' ')
            .Replace("\r\n", "\n")
            .Replace('\r', '\n');
        text = Regex.Replace(text, @"[ \t]*\n[ \t]*", "\n");
        text = Regex.Replace(text, @"\n{3,}", "\n\n");
        return text.Trim();
    }

    private static int CountLines(string text) => text.Count(character => character == '\n');
}
