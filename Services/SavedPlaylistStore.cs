using System.Text.Json;
using Microsoft.Maui.Storage;

namespace SingAlong.Mobile.Services;

internal sealed record SavedPlaylistRecord(string Location, List<SavedPlaylistTrack> Tracks);

internal sealed record SavedPlaylistTrack(string AudioReference, string FileName, string ParentDocumentId,
    string FolderPath, string Title, string Artist, string Album, double DurationSeconds, string Lyrics,
    string Status, bool HasLyrics, bool HasLrc, bool RequiresManualAlignment, uint Year = 0, uint TrackNumber = 0);

internal static class SavedPlaylistStore
{
    public const string UnsavedLyricsDraftStatus = "歌詞草稿已暫存，尚未寫入 LRC";
    private static readonly string PlaylistPath = Path.Combine(FileSystem.AppDataDirectory, "music-playlist.json");

    public static async Task<SavedPlaylistRecord?> LoadAsync(string location)
    {
        try
        {
            if (!File.Exists(PlaylistPath))
                return null;

            await using var input = File.OpenRead(PlaylistPath);
            var record = await JsonSerializer.DeserializeAsync<SavedPlaylistRecord>(input);
            var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            return string.Equals(record?.Location, location, comparison) ? record : null;
        }
        catch
        {
            return null;
        }
    }

    public static async Task<bool> SaveAsync(string location, List<SavedPlaylistTrack> tracks)
    {
        var temporaryPath = PlaylistPath + ".tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(PlaylistPath)!);
            await using (var output = File.Create(temporaryPath))
                await JsonSerializer.SerializeAsync(output, new SavedPlaylistRecord(location, tracks));
            File.Move(temporaryPath, PlaylistPath, overwrite: true);
            return true;
        }
        catch
        {
            try
            {
                File.Delete(temporaryPath);
            }
            catch
            {
                // Ignore temporary cache cleanup failures.
            }
            return false;
        }
    }
}
