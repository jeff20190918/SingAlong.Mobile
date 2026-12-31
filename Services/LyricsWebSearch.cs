namespace SingAlong.Mobile.Services;

internal static class LyricsWebSearch
{
    public static Task OpenAsync(string title, string artist)
    {
        var query = string.Join(" ", new[] { title, artist, "歌詞 lyrics" }
            .Where(value => !string.IsNullOrWhiteSpace(value)));
        var uri = new Uri($"https://www.google.com/search?q={Uri.EscapeDataString(query)}");
#if ANDROID
        var androidUri = Android.Net.Uri.Parse(uri.AbsoluteUri);
        var context = Android.App.Application.Context;
        var intent = context.PackageManager?.GetLaunchIntentForPackage("com.android.chrome");
        if (intent is null)
        {
            intent = new Android.Content.Intent(Android.Content.Intent.ActionView, androidUri);
        }
        else
        {
            intent.SetAction(Android.Content.Intent.ActionView);
            intent.SetData(androidUri);
            intent.RemoveCategory(Android.Content.Intent.CategoryLauncher);
        }
        intent.AddFlags(Android.Content.ActivityFlags.NewTask);
        context.StartActivity(intent);
        return Task.CompletedTask;
#else
        return Launcher.Default.OpenAsync(uri);
#endif
    }
}
