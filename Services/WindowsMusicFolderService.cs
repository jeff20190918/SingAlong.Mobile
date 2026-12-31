using System.Text;
using System.Text.RegularExpressions;
using SingAlong.Mobile.Models;
using Windows.Storage;

namespace SingAlong.Mobile.Services;

internal sealed class WindowsMusicFolderService
{
    private static readonly string[] AudioExtensions = [".mp3", ".flac", ".ape", ".wav", ".m4a", ".aac", ".ogg"];
    private readonly Dictionary<TrackResult, ManualAlignmentRequest> _manualRequests = [];

    public ManualAlignmentRequest? GetManualAlignmentRequest(TrackResult result) =>
        _manualRequests.GetValueOrDefault(result);

    public void UpdateLyricsDraft(TrackResult result, string lyrics)
    {
        if (!_manualRequests.TryGetValue(result, out var request))
            return;
        _manualRequests[result] = request with { Lyrics = lyrics };
        result.HasLyrics = true;
        result.RequiresManualAlignment = !lyrics.Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Any(line => Regex.IsMatch(line, @"^\[\d+:\d{2}(?:\.\d{1,3})?\]"));
        result.Status = SavedPlaylistStore.UnsavedLyricsDraftStatus;
    }

    public async Task<bool> UpdateMetadataAsync(TrackResult result, string title, string artist, string album, uint year, uint trackNumber,
        string folder, CancellationToken cancellationToken)
    {
        if (!_manualRequests.TryGetValue(result, out var request))
            throw new InvalidOperationException(LocalText.T("找不到這首歌曲的檔案資訊。"));

        title = title.Trim();
        artist = artist.Trim();
        album = album.Trim();
        if (title.Length == 0)
            throw new ArgumentException(LocalText.T("歌名不可空白。"), nameof(title));

        await Task.Run(() =>
        {
            using var file = TagLib.File.Create(request.AudioPath);
            file.Tag.Title = title;
            file.Tag.Performers = string.IsNullOrWhiteSpace(artist) ? [] : [artist];
            file.Tag.Album = album;
            file.Tag.Year = year;
            file.Tag.Track = trackNumber;
            file.Save();
        }, cancellationToken);

        result.Title = title;
        result.Artist = artist;
        result.Album = album;
        result.Year = year;
        result.TrackNumber = trackNumber;
        result.Status = "歌曲資料已儲存";
        _manualRequests[result] = request with { Title = title, Artist = artist, Album = album, Year = year, TrackNumber = trackNumber };
        return await SavePlaylistAsync(folder);
    }

    public async Task<ManualAlignmentRequest?> SearchLyricsAsync(TrackResult result, CancellationToken cancellationToken)
    {
        if (!_manualRequests.TryGetValue(result, out var request))
            return null;
        using var lyricsService = new LrclibService();
        var lyrics = await lyricsService.FindAsync(request.Title, request.Artist, request.Album,
            request.DurationSeconds, cancellationToken);
        if (lyrics is null)
        {
            result.HasLyrics = false;
            result.Status = "找不到歌詞，可貼上純歌詞";
            result.RequiresManualAlignment = true;
            request = request with { Lyrics = string.Empty };
        }
        else
        {
            result.HasLyrics = true;
            request = request with
            {
                Lyrics = lyrics.Lyrics,
                DurationSeconds = request.DurationSeconds > 0 ? request.DurationSeconds : lyrics.DurationSeconds
            };
            result.RequiresManualAlignment = lyrics.IsPlainText;
            if (lyrics.IsPlainText)
                result.Status = "找到純歌詞";
            else if (result.HasLrc)
                result.Status = "找到同步歌詞（保留原有 LRC）";
            else
            {
                var lrc = LyricsFileFormatter.CreateSynchronized(lyrics.Lyrics, result, request.Album);
                await SaveManualLrcAsync(request, lrc, cancellationToken);
                result.Status = "已下載同步歌詞";
                request = _manualRequests[result];
            }
        }
        _manualRequests[result] = request;
        return request;
    }

    public async Task SaveManualLrcAsync(ManualAlignmentRequest request, string lrc, CancellationToken cancellationToken, bool overwrite = false)
    {
        var outputPath = Path.ChangeExtension(request.AudioPath, ".lrc");
        await using var output = new FileStream(outputPath, overwrite ? FileMode.Create : FileMode.CreateNew, FileAccess.Write, FileShare.None);
        await output.WriteAsync(new UTF8Encoding(false).GetBytes(lrc), cancellationToken);
        _manualRequests[request.Result] = request with { Lyrics = lrc };
        request.Result.HasLrc = true;
    }

    public async Task ProcessAsync(string folder, IProgress<(TrackResult Result, int Completed, int Total)> progress, CancellationToken cancellationToken)
    {
        _manualRequests.Clear();
        var files = Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
            .Where(path => AudioExtensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase))
            .OrderBy(path => Path.GetRelativePath(folder, Path.GetDirectoryName(path) ?? folder), NaturalStringComparer.Instance)
            .ThenBy(path => Path.GetFileName(path) ?? path, NaturalStringComparer.Instance)
            .ToArray();
        for (var index = 0; index < files.Length; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var path = files[index];
            var metadata = await ReadMetadataAsync(path, cancellationToken);
            var relativeFolder = Path.GetRelativePath(folder, Path.GetDirectoryName(path) ?? folder);
            var result = new TrackResult
            {
                AudioPath = path,
                Title = metadata.Title,
                Artist = metadata.Artist,
                Album = metadata.Album,
                Year = metadata.Year,
                TrackNumber = metadata.TrackNumber,
                FolderPath = relativeFolder == "." ? "根目錄" : relativeFolder
            };
            var request = new ManualAlignmentRequest(path, result.Title, result.Artist,
                metadata.Album, string.Empty, metadata.DurationSeconds, result, metadata.Year, metadata.TrackNumber);
            _manualRequests[result] = request;
            try
            {
                var outputPath = Path.ChangeExtension(path, ".lrc");
                if (File.Exists(outputPath))
                {
                    result.Status = "已有 LRC，略過";
                    result.HasLrc = true;
                    request = request with { Lyrics = await LyricsTextReader.ReadFileAsync(outputPath, cancellationToken) };
                    _manualRequests[result] = request;
                }
                else
                    result.Status = "尚未搜尋歌詞";
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                result.Status = $"失敗：{ex.Message}";
            }
            finally
            {
                progress.Report((result, index + 1, files.Length));
            }
        }

    }

    public async Task RestorePlaylistAsync(SavedPlaylistRecord playlist,
        IProgress<(TrackResult Result, int Completed, int Total)> progress, CancellationToken cancellationToken) =>
        await RestorePlaylistAndRepairCacheAsync(playlist, progress, cancellationToken);

    private async Task RestorePlaylistAndRepairCacheAsync(SavedPlaylistRecord playlist,
        IProgress<(TrackResult Result, int Completed, int Total)> progress, CancellationToken cancellationToken)
    {
        var repaired = await Task.Run(() => RestorePlaylist(playlist, progress, cancellationToken), cancellationToken);
        if (repaired)
            await SavePlaylistAsync(playlist.Location);
    }

    private bool RestorePlaylist(SavedPlaylistRecord playlist,
        IProgress<(TrackResult Result, int Completed, int Total)> progress, CancellationToken cancellationToken)
    {
        _manualRequests.Clear();
        var repaired = false;
        var tracks = playlist.Tracks
            .OrderBy(track => track.FolderPath, NaturalStringComparer.Instance)
            .ThenBy(track => track.FileName, NaturalStringComparer.Instance)
            .ToArray();

        for (var index = 0; index < tracks.Length; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var saved = tracks[index];
            var lyrics = saved.Lyrics;
            if (saved.HasLrc && lyrics.Contains('\uFFFD'))
            {
                try
                {
                    var lrcPath = Path.ChangeExtension(saved.AudioReference, ".lrc");
                    if (File.Exists(lrcPath))
                    {
                        lyrics = LyricsTextReader.ReadFile(lrcPath);
                        repaired = true;
                    }
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException or NotSupportedException)
                {
                    // Keep the cached text when the original LRC cannot be read.
                }
            }
            var result = new TrackResult
            {
                AudioPath = saved.AudioReference,
                Title = saved.Title,
                Artist = saved.Artist,
                Album = saved.Album,
                Year = saved.Year,
                TrackNumber = saved.TrackNumber,
                FolderPath = saved.FolderPath
            };
            result.HasLyrics = saved.HasLyrics || !string.IsNullOrWhiteSpace(saved.Lyrics);
            result.HasLrc = saved.HasLrc;
            result.RequiresManualAlignment = saved.RequiresManualAlignment;
            result.Status = string.IsNullOrWhiteSpace(saved.Status) ? "尚未搜尋歌詞" : saved.Status;
            var request = new ManualAlignmentRequest(saved.AudioReference, saved.Title, saved.Artist,
                saved.Album, lyrics, saved.DurationSeconds, result, saved.Year, saved.TrackNumber);

            _manualRequests[result] = request;
            progress.Report((result, index + 1, tracks.Length));
        }
        return repaired;
    }

    public Task<bool> SavePlaylistAsync(string folder)
    {
        var tracks = _manualRequests.Values.Select(request => new SavedPlaylistTrack(
                request.AudioPath, Path.GetFileName(request.AudioPath), string.Empty, request.Result.FolderPath,
                request.Title, request.Artist, request.Album, request.DurationSeconds, request.Lyrics,
                request.Result.Status, request.Result.HasLyrics, request.Result.HasLrc,
                request.Result.RequiresManualAlignment, request.Year, request.TrackNumber))
            .OrderBy(track => track.FolderPath, NaturalStringComparer.Instance)
            .ThenBy(track => track.FileName, NaturalStringComparer.Instance)
            .ToList();
        return SavedPlaylistStore.SaveAsync(folder, tracks);
    }

    private static async Task<TrackMetadata> ReadMetadataAsync(string path, CancellationToken cancellationToken)
    {
        var title = Regex.Replace(Path.GetFileNameWithoutExtension(path), @"^\s*\d{1,3}[ ._-]+", string.Empty).Trim();
        try
        {
            var file = await StorageFile.GetFileFromPathAsync(path);
            var properties = await file.Properties.GetMusicPropertiesAsync().AsTask(cancellationToken);
            return new TrackMetadata(
                string.IsNullOrWhiteSpace(properties.Title) ? title : properties.Title,
                properties.Artist ?? string.Empty,
                properties.Album ?? string.Empty,
                properties.Duration.TotalSeconds,
                properties.Year,
                properties.TrackNumber);
        }
        catch
        {
            return new TrackMetadata(title, string.Empty, string.Empty, 0, 0, 0);
        }
    }

    private sealed record TrackMetadata(string Title, string Artist, string Album, double DurationSeconds, uint Year, uint TrackNumber);

    internal sealed record ManualAlignmentRequest(string AudioPath, string Title, string Artist, string Album,
        string Lyrics, double DurationSeconds, TrackResult Result, uint Year = 0, uint TrackNumber = 0);
}
