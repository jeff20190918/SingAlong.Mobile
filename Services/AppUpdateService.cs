using System.Net.Http.Headers;
using System.Text.Json;

namespace SingAlong.Mobile;

internal static class AppUpdateService
{
    private static readonly HttpClient Client = CreateClient();

    public static async Task<string?> GetLatestVersionAsync(CancellationToken cancellationToken = default)
    {
        using var response = await Client.GetAsync(AppVersion.LatestReleaseApiUrl, cancellationToken);
        if (!response.IsSuccessStatusCode)
            return null;

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
        return document.RootElement.TryGetProperty("tag_name", out var tag)
            ? tag.GetString()?.TrimStart('v', 'V')
            : null;
    }

    public static Task<bool> OpenReleasesAsync() =>
        Microsoft.Maui.ApplicationModel.Launcher.Default.OpenAsync(AppVersion.ReleasesUrl);

    private static HttpClient CreateClient()
    {
        var client = new HttpClient();
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("SingAlong.Mobile", AppVersion.Current));
        client.Timeout = TimeSpan.FromSeconds(10);
        return client;
    }
}
