using System.Globalization;
using System.Text.Json;

namespace SingAlong.Mobile.Services;

internal static class LocalText
{
    private static Dictionary<string, Dictionary<string, string>> _translations = [];
    public static readonly string[] Codes = ["zh-TW", "zh-CN", "en", "ja", "ko", "ru", "es", "fr", "de", "it", "pt-BR"];
    public static readonly string[] Names = ["繁體中文", "简体中文", "English", "日本語", "한국어", "Русский", "Español", "Français", "Deutsch", "Italiano", "Português (Brasil)"];
    public static string Code { get; private set; } = "zh-TW";

    public static void Initialize()
    {
        using var stream = typeof(LocalText).Assembly.GetManifestResourceStream("SingAlong.Mobile.Translations.json");
        if (stream is not null)
            _translations = JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, string>>>(stream) ?? [];
        var saved = Preferences.Default.Get("InterfaceLanguage", "System");
        Apply(saved);
    }

    public static void Apply(string selection)
    {
        var culture = CultureInfo.CurrentUICulture;
#if ANDROID
        var deviceLanguage = Java.Util.Locale.Default?.ToLanguageTag();
        if (!string.IsNullOrWhiteSpace(deviceLanguage))
        {
            try { culture = CultureInfo.GetCultureInfo(deviceLanguage); }
            catch (CultureNotFoundException) { }
        }
#endif
        var systemCode = culture.Name.StartsWith("zh", StringComparison.OrdinalIgnoreCase)
            ? (culture.Name.Contains("Hans", StringComparison.OrdinalIgnoreCase) || culture.Name is "zh-CN" or "zh-SG" ? "zh-CN" : "zh-TW")
            : Codes.FirstOrDefault(code => code.Split('-')[0].Equals(culture.TwoLetterISOLanguageName, StringComparison.OrdinalIgnoreCase));
        Code = Codes.Contains(selection) ? selection : systemCode ?? "zh-TW";
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(Code);
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(Code);
    }

    public static void Save(string selection)
    {
        Preferences.Default.Set("InterfaceLanguage", selection);
    }

    public static string Selection => Preferences.Default.Get("InterfaceLanguage", "System");

    public static string T(string text)
    {
        if (Code == "zh-TW" || !_translations.TryGetValue(Code, out var values)) return text;
        var key = text.Replace("\n", "\\n");
        return values.TryGetValue(key, out var translated) ? translated.Replace("\\n", "\n") : text;
    }

    public static string F(string format, params object?[] args) => string.Format(CultureInfo.CurrentCulture, T(format), args);

    public static string Status(string text)
    {
        var translated = T(text);
        if (translated != text) return translated;
        foreach (var (prefix, format) in new[]
        {
            ("搜尋失敗：", "搜尋失敗：{0}"), ("失敗：", "失敗：{0}"),
            ("歌曲資料已儲存；舊檔備份仍留在資料夾：", "歌曲資料已儲存；舊檔備份仍留在資料夾：{0}"),
            ("封面已寫入；原檔備份仍留在資料夾：", "封面已寫入；原檔備份仍留在資料夾：{0}")
        })
            if (text.StartsWith(prefix, StringComparison.Ordinal)) return F(format, text[prefix.Length..]);
        return text;
    }
}
