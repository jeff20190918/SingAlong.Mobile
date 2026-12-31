using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Android.Content;
using Android.Media;
using Android.Provider;
using Uri = Android.Net.Uri;
using Microsoft.Maui.Storage;
using SingAlong.Mobile.Models;

namespace SingAlong.Mobile.Services;

internal sealed class AndroidMusicFolderService
{
    private static readonly string[] AudioExtensions = [".mp3", ".flac", ".ape", ".wav", ".m4a", ".aac", ".ogg"];
    private readonly ContentResolver _resolver = Android.App.Application.Context.ContentResolver!;
    private readonly Context _context = Android.App.Application.Context;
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

    public async Task<bool> UpdateMetadataAsync(TrackResult result, string title, string artist, string album,
        uint year, uint trackNumber, CancellationToken cancellationToken)
    {
        if (!_manualRequests.TryGetValue(result, out var request))
            throw new InvalidOperationException(LocalText.T("找不到這首歌曲的檔案資訊。"));
        title = title.Trim();
        artist = artist.Trim();
        album = album.Trim();
        if (title.Length == 0)
            throw new ArgumentException(LocalText.T("歌名不可空白。"), nameof(title));

        var extension = Path.GetExtension(request.FileName);
        var temporaryPath = Path.Combine(FileSystem.CacheDirectory, $"metadata-{Guid.NewGuid():N}{extension}");
        Uri? stagedUri = null;
        Uri? backupUri = null;
        Uri? replacementUri = null;
        var backupName = $"singalong-backup-{Guid.NewGuid():N}.bak";
        try
        {
            using (var source = _resolver.OpenInputStream(request.AudioUri)
                ?? throw new IOException(LocalText.T("無法讀取原音樂檔。")))
            await using (var destination = File.Create(temporaryPath))
                await source.CopyToAsync(destination, cancellationToken);

            await Task.Run(() =>
            {
                using var file = TagLib.File.Create(temporaryPath);
                file.Tag.Title = title;
                file.Tag.Performers = string.IsNullOrWhiteSpace(artist) ? [] : [artist];
                file.Tag.Album = album;
                file.Tag.Year = year;
                file.Tag.Track = trackNumber;
                file.Save();
            }, cancellationToken);

            var parentUri = DocumentsContract.BuildDocumentUriUsingTree(request.TreeUri, request.ParentDocumentId)
                ?? throw new IOException(LocalText.T("找不到歌曲所在資料夾。"));
            EnsureSupportsRename(request.AudioUri);
            stagedUri = CreateStagingDocument(parentUri);
            EnsureSupportsRename(stagedUri);
            using (var source = File.OpenRead(temporaryPath))
            await using (var destination = _resolver.OpenOutputStream(stagedUri, "wt")
                ?? throw new IOException(LocalText.T("無法在所選資料夾建立暫存音樂檔。")))
                await source.CopyToAsync(destination, cancellationToken);

            var renamedBackupUri = DocumentsContract.RenameDocument(_resolver, request.AudioUri, backupName)
                ?? throw new IOException(LocalText.T("資料夾不支援安全替換；原音樂檔未變更。"));
            backupUri = renamedBackupUri;
            try
            {
                backupUri = DocumentsContract.BuildDocumentUriUsingTree(request.TreeUri,
                    DocumentsContract.GetDocumentId(renamedBackupUri)) ?? renamedBackupUri;
                if (!string.Equals(GetDisplayName(backupUri), backupName, StringComparison.Ordinal))
                    throw new IOException(LocalText.T("資料夾無法保留原檔備份名稱。"));
                replacementUri = DocumentsContract.RenameDocument(_resolver, stagedUri, request.FileName);
                if (replacementUri is not null)
                {
                    var treeReplacementUri = DocumentsContract.BuildDocumentUriUsingTree(request.TreeUri,
                        DocumentsContract.GetDocumentId(replacementUri));
                    replacementUri = treeReplacementUri
                        ?? throw new IOException(LocalText.T("無法將替換後的音樂檔綁回已授權資料夾。"));
                }
                if (replacementUri is null || !string.Equals(GetDisplayName(replacementUri), request.FileName, StringComparison.Ordinal))
                    throw new IOException(LocalText.T("暫存標籤檔無法換回原檔名。"));
            }
            catch (Exception replaceError)
            {
                if (replacementUri is not null)
                {
                    try { DocumentsContract.DeleteDocument(_resolver, replacementUri); }
                    catch { }
                    replacementUri = null;
                }
                Uri? restoredUri = null;
                try { restoredUri = DocumentsContract.RenameDocument(_resolver, backupUri, request.FileName); }
                catch { }
                bool restored;
                try { restored = restoredUri is not null && string.Equals(GetDisplayName(restoredUri), request.FileName, StringComparison.Ordinal); }
                catch { restored = false; }
                if (!restored)
                    throw new IOException(LocalText.F("替換失敗且無法自動還原；原檔備份仍保留為「{0}」。", backupName), replaceError);
                backupUri = null;
                throw new IOException(LocalText.T("音樂檔替換失敗，已還原原檔。"), replaceError);
            }

            stagedUri = null;
            var backupRetained = false;
            try { backupRetained = !DocumentsContract.DeleteDocument(_resolver, backupUri); }
            catch { backupRetained = true; }
            var updatedMetadata = request.Metadata with { Title = title, Artist = artist, Album = album, Year = year, TrackNumber = trackNumber };
            _manualRequests[result] = request with { AudioUri = replacementUri!, Metadata = updatedMetadata };
            result.Title = title;
            result.Artist = artist;
            result.Album = album;
            result.Year = year;
            result.TrackNumber = trackNumber;
            result.Status = backupRetained ? $"歌曲資料已儲存；舊檔備份仍留在資料夾：{backupName}" : "歌曲資料已儲存";
            var playlistSaved = await SavePlaylistAsync(request.TreeUri);
            if (!playlistSaved)
                result.Status += "；歌單記錄未能更新";
            return playlistSaved;
        }
        finally
        {
            if (stagedUri is not null)
            {
                try { DocumentsContract.DeleteDocument(_resolver, stagedUri); }
                catch { }
            }
            try { File.Delete(temporaryPath); }
            catch { }
        }
    }

    public async Task<ManualAlignmentRequest> UpdateArtworkAsync(ManualAlignmentRequest request, byte[] imageBytes,
        CancellationToken cancellationToken)
    {
        if (!_manualRequests.TryGetValue(request.Result, out var currentRequest))
            throw new InvalidOperationException(LocalText.T("找不到這首歌曲的檔案資訊。"));
        request = currentRequest;
        var extension = Path.GetExtension(request.FileName);
        if (!extension.Equals(".mp3", StringComparison.OrdinalIgnoreCase) &&
            !extension.Equals(".flac", StringComparison.OrdinalIgnoreCase))
            throw new NotSupportedException(LocalText.T("封面內嵌目前支援 MP3 與 FLAC 音樂檔。"));
        if (imageBytes.Length == 0)
            throw new InvalidDataException(LocalText.T("圖片內容是空的。"));

        var temporaryPath = Path.Combine(FileSystem.CacheDirectory, $"artwork-{Guid.NewGuid():N}{extension}");
        Uri? stagedUri = null;
        Uri? backupUri = null;
        Uri? replacementUri = null;
        var backupName = $"singalong-backup-{Guid.NewGuid():N}.bak";
        try
        {
            using (var source = _resolver.OpenInputStream(request.AudioUri)
                ?? throw new IOException(LocalText.T("無法讀取原音樂檔。")))
            await using (var destination = File.Create(temporaryPath))
                await source.CopyToAsync(destination, cancellationToken);

            await Task.Run(() =>
            {
                using var file = TagLib.File.Create(temporaryPath);
                ArtworkStore.SetFrontCover(file, imageBytes);
                file.Save();
            }, cancellationToken);

            var parentUri = DocumentsContract.BuildDocumentUriUsingTree(request.TreeUri, request.ParentDocumentId)
                ?? throw new IOException(LocalText.T("找不到歌曲所在資料夾。"));
            EnsureSupportsRename(request.AudioUri);
            stagedUri = CreateStagingDocument(parentUri);
            EnsureSupportsRename(stagedUri);
            using (var source = File.OpenRead(temporaryPath))
            await using (var destination = _resolver.OpenOutputStream(stagedUri, "wt")
                ?? throw new IOException(LocalText.T("無法在所選資料夾建立暫存音樂檔。")))
                await source.CopyToAsync(destination, cancellationToken);

            var renamedBackupUri = DocumentsContract.RenameDocument(_resolver, request.AudioUri, backupName)
                ?? throw new IOException(LocalText.T("資料夾不支援安全替換；原音樂檔未變更。"));
            backupUri = renamedBackupUri;
            try
            {
                backupUri = DocumentsContract.BuildDocumentUriUsingTree(request.TreeUri,
                    DocumentsContract.GetDocumentId(renamedBackupUri)) ?? renamedBackupUri;
                if (!string.Equals(GetDisplayName(backupUri), backupName, StringComparison.Ordinal))
                    throw new IOException(LocalText.T("資料夾無法保留原檔備份名稱。"));
                replacementUri = DocumentsContract.RenameDocument(_resolver, stagedUri, request.FileName);
                if (replacementUri is not null)
                {
                    replacementUri = DocumentsContract.BuildDocumentUriUsingTree(request.TreeUri,
                        DocumentsContract.GetDocumentId(replacementUri))
                        ?? throw new IOException(LocalText.T("無法將替換後的音樂檔綁回已授權資料夾。"));
                }
                if (replacementUri is null || !string.Equals(GetDisplayName(replacementUri), request.FileName, StringComparison.Ordinal))
                    throw new IOException(LocalText.T("暫存封面檔無法換回原檔名。"));
            }
            catch (Exception replaceError)
            {
                if (replacementUri is not null)
                {
                    try { DocumentsContract.DeleteDocument(_resolver, replacementUri); }
                    catch { }
                    replacementUri = null;
                }
                Uri? restoredUri = null;
                try { restoredUri = DocumentsContract.RenameDocument(_resolver, backupUri, request.FileName); }
                catch { }
                bool restored;
                try { restored = restoredUri is not null && string.Equals(GetDisplayName(restoredUri), request.FileName, StringComparison.Ordinal); }
                catch { restored = false; }
                if (!restored)
                    throw new IOException(LocalText.F("替換失敗且無法自動還原；原檔備份仍保留為「{0}」。", backupName), replaceError);
                backupUri = null;
                throw new IOException(LocalText.T("封面寫入失敗，已還原原音樂檔。"), replaceError);
            }

            stagedUri = null;
            var backupRetained = false;
            try { backupRetained = !DocumentsContract.DeleteDocument(_resolver, backupUri); }
            catch { backupRetained = true; }
            var updatedRequest = request with { AudioUri = replacementUri! };
            _manualRequests[request.Result] = updatedRequest;
            request.Result.NotifyArtworkChanged();
            request.Result.Status = backupRetained ? $"封面已寫入；原檔備份仍留在資料夾：{backupName}" : "封面已寫入音樂檔";
            return updatedRequest;
        }
        finally
        {
            if (stagedUri is not null)
            {
                try { DocumentsContract.DeleteDocument(_resolver, stagedUri); }
                catch { }
            }
            try { File.Delete(temporaryPath); }
            catch { }
        }
    }

    public async Task<ManualAlignmentRequest?> SearchLyricsAsync(TrackResult result, CancellationToken cancellationToken)
    {
        if (!_manualRequests.TryGetValue(result, out var request))
            return null;
        using var lyricsService = new LrclibService();
        var lyrics = await lyricsService.FindAsync(request.Metadata.Title, request.Metadata.Artist,
            request.Metadata.Album, request.DurationSeconds, cancellationToken);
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
                var lrc = LyricsFileFormatter.CreateSynchronized(lyrics.Lyrics, result, request.Metadata.Album);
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
        var lrcName = Path.ChangeExtension(request.FileName, ".lrc");
        var existingUri = FindSiblingUri(request.TreeUri, request.ParentDocumentId, lrcName);
        if (existingUri is not null && !overwrite)
            throw new IOException(LocalText.T("歌曲旁已出現同名 LRC，為避免覆蓋而取消儲存。"));

        var parentUri = DocumentsContract.BuildDocumentUriUsingTree(request.TreeUri, request.ParentDocumentId)
            ?? throw new IOException(LocalText.T("找不到歌曲所在的資料夾。"));
        var outputUri = existingUri ?? CreateLrcDocument(parentUri, request.TreeUri, lrcName);
        await using var output = _resolver.OpenOutputStream(outputUri, "wt")
            ?? throw new IOException(LocalText.T("無法寫入選取的資料夾。"));
        await output.WriteAsync(new UTF8Encoding(false).GetBytes(lrc), cancellationToken);
        _manualRequests[request.Result] = request with { Lyrics = lrc };
        request.Result.HasLrc = true;
        request.Result.Status = "已儲存 LRC，可繼續校正";
        await SavePlaylistAsync(request.TreeUri);
    }

    public async Task ProcessAsync(Uri treeUri, IProgress<(TrackResult Result, int Completed, int Total)> progress, CancellationToken cancellationToken)
    {
        _manualRequests.Clear();
        var files = await Task.Run(() => EnumerateFiles(treeUri), cancellationToken);
        files = files
            .OrderBy(file => file.FolderPath, NaturalStringComparer.Instance)
            .ThenBy(file => file.Name, NaturalStringComparer.Instance)
            .ToList();
        var completed = 0;
        var existingNames = new Dictionary<string, HashSet<string>>();

        foreach (var file in files)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var metadata = await Task.Run(() => ReadMetadata(file.Uri, file.Name), cancellationToken);
            var result = new TrackResult
            {
                Title = metadata.Title,
                Artist = metadata.Artist,
                Album = metadata.Album,
                Year = metadata.Year,
                TrackNumber = metadata.TrackNumber,
                FolderPath = string.IsNullOrEmpty(file.FolderPath) ? "根目錄" : file.FolderPath
            };
            var request = new ManualAlignmentRequest(treeUri, file.Uri, file.Name, file.ParentDocumentId,
                metadata, string.Empty, metadata.DurationSeconds, result);
            _manualRequests[result] = request;
            if (!existingNames.TryGetValue(file.ParentDocumentId, out var siblings))
            {
                siblings = GetSiblingNames(treeUri, file.ParentDocumentId);
                existingNames.Add(file.ParentDocumentId, siblings);
            }

            try
            {
                var lrcName = Path.ChangeExtension(file.Name, ".lrc");
                var legacyLrcName = lrcName + ".txt";
                var existingLrcName = siblings.Contains(lrcName) ? lrcName
                    : siblings.Contains(legacyLrcName) ? legacyLrcName : null;
                if (existingLrcName is not null)
                {
                    result.Status = existingLrcName == legacyLrcName ? "已有 LRC，副檔名待修正" : "已有 LRC，略過";
                    result.HasLrc = true;
                    request = request with { Lyrics = await ReadSiblingTextAsync(treeUri, file.ParentDocumentId, existingLrcName, cancellationToken) };
                    _manualRequests[result] = request;

                    if (existingLrcName == legacyLrcName && TryRenameLrc(treeUri, file.ParentDocumentId, legacyLrcName, lrcName))
                    {
                        siblings.Remove(legacyLrcName);
                        siblings.Add(lrcName);
                        result.Status = "已有 LRC，已修正副檔名";
                    }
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
                progress.Report((result, ++completed, files.Count));
            }
        }

    }

    public async Task RestorePlaylistAsync(Uri treeUri, SavedPlaylistRecord playlist,
        IProgress<(TrackResult Result, int Completed, int Total)> progress, CancellationToken cancellationToken) =>
        await RestorePlaylistAndRepairCacheAsync(treeUri, playlist, progress, cancellationToken);

    private async Task RestorePlaylistAndRepairCacheAsync(Uri treeUri, SavedPlaylistRecord playlist,
        IProgress<(TrackResult Result, int Completed, int Total)> progress, CancellationToken cancellationToken)
    {
        var repaired = await Task.Run(() => RestorePlaylist(treeUri, playlist, progress, cancellationToken), cancellationToken);
        if (repaired)
            await SavePlaylistAsync(treeUri);
    }

    private async Task<bool> RestorePlaylist(Uri treeUri, SavedPlaylistRecord playlist,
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
            Uri audioUri;
            try
            {
                audioUri = Uri.Parse(saved.AudioReference)
                    ?? throw new UriFormatException(LocalText.T("歌單中的音樂位置無效。"));
            }
            catch
            {
                continue;
            }
            var result = new TrackResult
            {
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
            var lyrics = saved.Lyrics ?? string.Empty;
            if (saved.HasLrc && lyrics.Contains('\uFFFD'))
            {
                try
                {
                    var lrcName = Path.ChangeExtension(saved.FileName, ".lrc");
                    var restoredLyrics = await ReadSiblingTextAsync(treeUri, saved.ParentDocumentId, lrcName, cancellationToken);
                    if (string.IsNullOrWhiteSpace(restoredLyrics))
                        restoredLyrics = await ReadSiblingTextAsync(treeUri, saved.ParentDocumentId, lrcName + ".txt", cancellationToken);
                    if (!string.IsNullOrWhiteSpace(restoredLyrics) && !restoredLyrics.Contains('\uFFFD'))
                    {
                        lyrics = restoredLyrics;
                        repaired = true;
                    }
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch
                {
                    // Keep the cached text when the original LRC cannot be read.
                }
            }
            var metadata = new TrackMetadata(saved.Title, saved.Artist, saved.Album, saved.DurationSeconds, saved.Year, saved.TrackNumber);
            var request = new ManualAlignmentRequest(treeUri, audioUri, saved.FileName,
                saved.ParentDocumentId, metadata, lyrics, saved.DurationSeconds, result);

            _manualRequests[result] = request;
            progress.Report((result, index + 1, tracks.Length));
        }
        return repaired;
    }

    public Task<bool> SavePlaylistAsync(Uri treeUri)
    {
        var location = treeUri.ToString() ?? string.Empty;
        var tracks = _manualRequests.Values
            .Where(request => string.Equals(request.TreeUri.ToString(), location, StringComparison.Ordinal))
            .Select(request => new SavedPlaylistTrack(
                request.AudioUri.ToString() ?? string.Empty, request.FileName, request.ParentDocumentId,
                request.Result.FolderPath, request.Metadata.Title, request.Metadata.Artist,
                request.Metadata.Album, request.DurationSeconds, request.Lyrics, request.Result.Status,
                request.Result.HasLyrics, request.Result.HasLrc, request.Result.RequiresManualAlignment,
                request.Metadata.Year, request.Metadata.TrackNumber))
            .OrderBy(track => track.FolderPath, NaturalStringComparer.Instance)
            .ThenBy(track => track.FileName, NaturalStringComparer.Instance)
            .ToList();
        return SavedPlaylistStore.SaveAsync(location, tracks);
    }

    private List<AudioDocument> EnumerateFiles(Uri treeUri)
    {
        var files = new List<AudioDocument>();
        var rootId = DocumentsContract.GetTreeDocumentId(treeUri)
            ?? throw new IOException(LocalText.T("無法讀取選取的資料夾。"));
        Visit(treeUri, rootId, string.Empty, files);
        return files;
    }

    private void Visit(Uri treeUri, string parentDocumentId, string folderPath, List<AudioDocument> files)
    {
        var childrenUri = DocumentsContract.BuildChildDocumentsUriUsingTree(treeUri, parentDocumentId);
        if (childrenUri is null)
            return;
        using var cursor = _resolver.Query(childrenUri,
            [DocumentsContract.Document.ColumnDocumentId, DocumentsContract.Document.ColumnDisplayName, DocumentsContract.Document.ColumnMimeType],
            null, null, null);
        if (cursor is null)
            return;

        var idColumn = cursor.GetColumnIndexOrThrow(DocumentsContract.Document.ColumnDocumentId);
        var nameColumn = cursor.GetColumnIndexOrThrow(DocumentsContract.Document.ColumnDisplayName);
        var typeColumn = cursor.GetColumnIndexOrThrow(DocumentsContract.Document.ColumnMimeType);
        while (cursor.MoveToNext())
        {
            var documentId = cursor.GetString(idColumn);
            if (documentId is null)
                continue;
            var name = cursor.GetString(nameColumn) ?? string.Empty;
            if (cursor.GetString(typeColumn) == DocumentsContract.Document.MimeTypeDir)
            {
                var childFolderPath = string.IsNullOrEmpty(folderPath) ? name : $"{folderPath}/{name}";
                Visit(treeUri, documentId, childFolderPath, files);
            }
            else if (AudioExtensions.Contains(Path.GetExtension(name), StringComparer.OrdinalIgnoreCase))
            {
                var fileUri = DocumentsContract.BuildDocumentUriUsingTree(treeUri, documentId);
                if (fileUri is not null)
                    files.Add(new AudioDocument(name, documentId, parentDocumentId, folderPath, fileUri));
            }
        }
    }

    private HashSet<string> GetSiblingNames(Uri treeUri, string parentDocumentId)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var uri = DocumentsContract.BuildChildDocumentsUriUsingTree(treeUri, parentDocumentId);
        if (uri is null)
            return names;
        using var cursor = _resolver.Query(uri, [DocumentsContract.Document.ColumnDisplayName], null, null, null);
        if (cursor is null)
            return names;
        while (cursor.MoveToNext())
            names.Add(cursor.GetString(0) ?? string.Empty);
        return names;
    }

    private async Task<string> ReadSiblingTextAsync(Uri treeUri, string parentDocumentId, string fileName,
        CancellationToken cancellationToken)
    {
        var childrenUri = DocumentsContract.BuildChildDocumentsUriUsingTree(treeUri, parentDocumentId);
        if (childrenUri is null)
            return string.Empty;
        using var cursor = _resolver.Query(childrenUri,
            [DocumentsContract.Document.ColumnDocumentId, DocumentsContract.Document.ColumnDisplayName], null, null, null);
        if (cursor is null)
            return string.Empty;
        var idColumn = cursor.GetColumnIndexOrThrow(DocumentsContract.Document.ColumnDocumentId);
        var nameColumn = cursor.GetColumnIndexOrThrow(DocumentsContract.Document.ColumnDisplayName);
        while (cursor.MoveToNext())
        {
            if (!string.Equals(cursor.GetString(nameColumn), fileName, StringComparison.OrdinalIgnoreCase))
                continue;
            var documentUri = DocumentsContract.BuildDocumentUriUsingTree(treeUri, cursor.GetString(idColumn));
            using var input = documentUri is null ? null : _resolver.OpenInputStream(documentUri);
            if (input is null)
                return string.Empty;
            return await LyricsTextReader.ReadAsync(input, cancellationToken);
        }
        return string.Empty;
    }

    private Uri? FindSiblingUri(Uri treeUri, string parentDocumentId, string fileName)
    {
        var childrenUri = DocumentsContract.BuildChildDocumentsUriUsingTree(treeUri, parentDocumentId);
        if (childrenUri is null)
            return null;
        using var cursor = _resolver.Query(childrenUri,
            [DocumentsContract.Document.ColumnDocumentId, DocumentsContract.Document.ColumnDisplayName], null, null, null);
        if (cursor is null)
            return null;
        var idColumn = cursor.GetColumnIndexOrThrow(DocumentsContract.Document.ColumnDocumentId);
        var nameColumn = cursor.GetColumnIndexOrThrow(DocumentsContract.Document.ColumnDisplayName);
        while (cursor.MoveToNext())
        {
            if (!string.Equals(cursor.GetString(nameColumn), fileName, StringComparison.OrdinalIgnoreCase))
                continue;
            return DocumentsContract.BuildDocumentUriUsingTree(treeUri, cursor.GetString(idColumn));
        }
        return null;
    }

    private Uri CreateLrcDocument(Uri parentUri, Uri treeUri, string fileName)
    {
        var documentUri = DocumentsContract.CreateDocument(_resolver, parentUri, "application/octet-stream", fileName)
            ?? throw new IOException(LocalText.T("建立 LRC 失敗。"));
        var actualName = GetDisplayName(documentUri);
        if (string.Equals(actualName, fileName, StringComparison.OrdinalIgnoreCase))
            return documentUri;

        if (Android.OS.Build.VERSION.SdkInt >= Android.OS.BuildVersionCodes.N)
        {
            var renamedUri = DocumentsContract.RenameDocument(_resolver, documentUri, fileName);
            if (renamedUri is not null && string.Equals(GetDisplayName(renamedUri), fileName, StringComparison.OrdinalIgnoreCase))
                return renamedUri;
        }

        DocumentsContract.DeleteDocument(_resolver, documentUri);
        throw new IOException(LocalText.F("資料夾無法保留 .lrc 副檔名（建立為 {0}）。", actualName ?? LocalText.T("未知檔名")));
    }

    private bool TryRenameLrc(Uri treeUri, string parentDocumentId, string oldName, string newName)
    {
        if (Android.OS.Build.VERSION.SdkInt < Android.OS.BuildVersionCodes.N)
            return false;
        var documentUri = FindSiblingUri(treeUri, parentDocumentId, oldName);
        if (documentUri is null)
            return false;
        try
        {
            var renamedUri = DocumentsContract.RenameDocument(_resolver, documentUri, newName);
            return renamedUri is not null && string.Equals(GetDisplayName(renamedUri), newName, StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    private string? GetDisplayName(Uri documentUri)
    {
        using var cursor = _resolver.Query(documentUri, [DocumentsContract.Document.ColumnDisplayName], null, null, null);
        return cursor is not null && cursor.MoveToNext() ? cursor.GetString(0) : null;
    }

    private void EnsureSupportsRename(Uri documentUri)
    {
        using var cursor = _resolver.Query(documentUri, [DocumentsContract.Document.ColumnFlags], null, null, null);
        if (cursor is null || !cursor.MoveToFirst() ||
            (((DocumentContractFlags)cursor.GetInt(0)) & DocumentContractFlags.SupportsRename) == 0)
            throw new IOException(LocalText.T("此資料夾不支援安全改名與替換；原音樂檔未修改。"));
    }

    private Uri CreateStagingDocument(Uri parentUri)
    {
        var name = $"singalong-stage-{Guid.NewGuid():N}.tmp";
        var uri = DocumentsContract.CreateDocument(_resolver, parentUri, "application/octet-stream", name)
            ?? throw new IOException(LocalText.T("無法在所選資料夾建立暫存音樂檔；原音樂檔未修改。"));
        if (string.Equals(GetDisplayName(uri), name, StringComparison.Ordinal))
            return uri;
        try { DocumentsContract.DeleteDocument(_resolver, uri); }
        catch { }
        throw new IOException(LocalText.T("資料夾無法保留暫存檔名；原音樂檔未修改。"));
    }

    private TrackMetadata ReadMetadata(Uri uri, string fileName)
    {
        var title = Path.GetFileNameWithoutExtension(fileName);
        var artist = string.Empty;
        var album = string.Empty;
        var duration = 0d;
        uint year = 0;
        uint trackNumber = 0;
        using var retriever = new MediaMetadataRetriever();
        try
        {
            retriever.SetDataSource(_context, uri);
            title = retriever.ExtractMetadata(MetadataKey.Title) ?? title;
            artist = retriever.ExtractMetadata(MetadataKey.Artist) ?? retriever.ExtractMetadata(MetadataKey.Author) ?? string.Empty;
            album = retriever.ExtractMetadata(MetadataKey.Album) ?? string.Empty;
            year = ParseNumber(retriever.ExtractMetadata(MetadataKey.Year));
            trackNumber = ParseNumber(retriever.ExtractMetadata(MetadataKey.CdTrackNumber));
            if (double.TryParse(retriever.ExtractMetadata(MetadataKey.Duration), NumberStyles.Number,
                    CultureInfo.InvariantCulture, out var milliseconds))
                duration = milliseconds / 1000d;
        }
        catch
        {
            // Android might not read tags from APE containers; those songs are searched by file name.
        }

        title = Regex.Replace(title, @"^\s*\d{1,3}[ ._-]+", string.Empty).Trim();
        return new TrackMetadata(title, artist, album, duration, year, trackNumber);
    }

    private static uint ParseNumber(string? text)
    {
        var number = Regex.Match(text ?? string.Empty, @"^\s*\d+").Value;
        return uint.TryParse(number, NumberStyles.None, CultureInfo.InvariantCulture, out var value) ? value : 0;
    }

    internal sealed record ManualAlignmentRequest(Uri TreeUri, Uri AudioUri, string FileName,
        string ParentDocumentId, TrackMetadata Metadata, string Lyrics, double DurationSeconds, TrackResult Result);
    internal sealed record TrackMetadata(string Title, string Artist, string Album, double DurationSeconds, uint Year, uint TrackNumber);
    private sealed record AudioDocument(string Name, string DocumentId, string ParentDocumentId, string FolderPath, Uri Uri);
}
