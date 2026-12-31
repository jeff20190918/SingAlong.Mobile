using System.Net.Http.Headers;
using System.Text.Json;

namespace SingAlong.Mobile;

internal sealed record AppReleaseInfo(string Version, string? Name, string? Notes, string HtmlUrl);

internal static class AppUpdateService
{
    private static readonly HttpClient Client = CreateClient();

    public static async Task<AppReleaseInfo?> GetLatestReleaseAsync(CancellationToken cancellationToken = default)
    {
        using var response = await Client.GetAsync(AppVersion.LatestReleaseApiUrl, cancellationToken);
        if (!response.IsSuccessStatusCode)
            return null;

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
        var root = document.RootElement;
        if (!root.TryGetProperty("tag_name", out var tag))
            return null;

        var version = tag.GetString()?.TrimStart('v', 'V');
        if (string.IsNullOrWhiteSpace(version))
            return null;

        var name = root.TryGetProperty("name", out var releaseName) ? releaseName.GetString() : null;
        var notes = root.TryGetProperty("body", out var releaseNotes) ? releaseNotes.GetString() : null;
        var htmlUrl = root.TryGetProperty("html_url", out var releaseUrl)
            ? releaseUrl.GetString()
            : null;

        return new AppReleaseInfo(version, name, notes, htmlUrl ?? AppVersion.ReleasesUrl);
    }

    public static async Task<string?> GetLatestVersionAsync(CancellationToken cancellationToken = default) =>
        (await GetLatestReleaseAsync(cancellationToken))?.Version;

    public static Task<bool> OpenReleasesAsync() =>
        Microsoft.Maui.ApplicationModel.Launcher.Default.OpenAsync(AppVersion.ReleasesUrl);

    public static Task<bool> OpenReleaseAsync(AppReleaseInfo release) =>
        Microsoft.Maui.ApplicationModel.Launcher.Default.OpenAsync(release.HtmlUrl);

    private static HttpClient CreateClient()
    {
        var client = new HttpClient();
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("SingAlong.Mobile", AppVersion.Current));
        client.Timeout = TimeSpan.FromSeconds(10);
        return client;
    }
}
