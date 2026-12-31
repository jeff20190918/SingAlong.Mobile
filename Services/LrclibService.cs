using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace SingAlong.Mobile.Services;

internal sealed class LrclibService : IDisposable
{
    private readonly HttpClient _client = new()
    {
        BaseAddress = new Uri("https://lrclib.net/api/"),
        Timeout = TimeSpan.FromSeconds(15)
    };

    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    public LrclibService()
    {
        _client.DefaultRequestHeaders.UserAgent.ParseAdd("SingAlong.Mobile/1.0");
        _client.DefaultRequestHeaders.Accept.ParseAdd("application/json");
    }

    public async Task<LyricsResult?> FindAsync(string title, string artist, string album, double durationSeconds, CancellationToken cancellationToken)
    {
        LyricsResponse? exact = null;
        if (!string.IsNullOrWhiteSpace(artist))
        {
            var query = $"get?track_name={Escape(title)}&artist_name={Escape(artist)}";
            if (!string.IsNullOrWhiteSpace(album))
                query += $"&album_name={Escape(album)}";
            if (durationSeconds > 0)
                query += $"&duration={durationSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture)}";

            exact = await GetAsync<LyricsResponse>(query, cancellationToken);
            if (exact is { SyncedLyrics: { } exactSynced } && HasSyncedLyrics(exactSynced))
                return new(exactSynced, false, exact.Duration);
        }

        var queryText = string.IsNullOrWhiteSpace(artist) ? title : $"{title} {artist}";
        var search = await GetAsync<List<LyricsResponse>>($"search?q={Escape(queryText)}", cancellationToken);
        var matches = search?.Where(item => IsSameTrack(item, title, artist, durationSeconds)).ToList() ?? [];
        if (matches.Count == 0 && !string.IsNullOrWhiteSpace(artist))
        {
            search = await GetAsync<List<LyricsResponse>>($"search?q={Escape(title)}", cancellationToken);
            matches = search?.Where(item => IsSameTrack(item, title, artist, durationSeconds)).ToList() ?? [];
        }
        var match = matches
            .OrderByDescending(item => HasSyncedLyrics(item.SyncedLyrics))
            .ThenBy(item => Normalize(item.ArtistName ?? string.Empty) == Normalize(artist) ? 0 : 1)
            .ThenBy(item => durationSeconds <= 0 ? 0 : Math.Abs(item.Duration - durationSeconds))
            .FirstOrDefault();
        if (match is { SyncedLyrics: { } searchSynced } && HasSyncedLyrics(searchSynced))
            return new(searchSynced, false, match.Duration);
        if (exact is { PlainLyrics: { } plain })
            return new(plain, true, exact.Duration);
        return match?.PlainLyrics is { } matchPlain ? new(matchPlain, true, match!.Duration) : null;
    }

    private async Task<T?> GetAsync<T>(string relativeUrl, CancellationToken cancellationToken)
    {
        using var response = await _client.GetAsync(relativeUrl, cancellationToken);
        if (response.StatusCode == HttpStatusCode.NotFound)
            return default;
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        return await JsonSerializer.DeserializeAsync<T>(stream, JsonOptions, cancellationToken);
    }

    private static string Escape(string value) => Uri.EscapeDataString(value);

    private static bool HasSyncedLyrics(string? lyrics) =>
        !string.IsNullOrWhiteSpace(lyrics) && Regex.IsMatch(lyrics, @"\[\d{1,3}:\d{2}(?:\.\d{1,3})?\]");

    private static bool IsSameTrack(LyricsResponse candidate, string title, string artist, double durationSeconds)
    {
        if (Normalize(candidate.TrackName ?? string.Empty) != Normalize(title))
            return false;
        var candidateArtist = Normalize(candidate.ArtistName ?? string.Empty);
        var requestedArtist = Normalize(artist);
        if (!string.IsNullOrWhiteSpace(requestedArtist))
        {
            if (string.IsNullOrWhiteSpace(candidateArtist) ||
                (!candidateArtist.Contains(requestedArtist, StringComparison.Ordinal) &&
                 !requestedArtist.Contains(candidateArtist, StringComparison.Ordinal)))
                return false;
        }
        return durationSeconds <= 0 || candidate.Duration <= 0 || Math.Abs(candidate.Duration - durationSeconds) <= 20;
    }

    private static string Normalize(string value) =>
        string.Concat(value.Where(char.IsLetterOrDigit)).ToLowerInvariant();

    public void Dispose() => _client.Dispose();

    private sealed class LyricsResponse
    {
        public string? TrackName { get; init; }
        public string? ArtistName { get; init; }
        public double Duration { get; init; }
        public string? PlainLyrics { get; init; }
        public string? SyncedLyrics { get; init; }
    }

    internal sealed record LyricsResult(string Lyrics, bool IsPlainText, double DurationSeconds);
}
