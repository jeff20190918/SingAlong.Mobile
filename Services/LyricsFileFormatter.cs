using SingAlong.Mobile.Models;

namespace SingAlong.Mobile.Services;

internal static class LyricsFileFormatter
{
    public static string CreateSynchronized(string lyrics, TrackResult track, string album)
    {
        var body = string.Join(Environment.NewLine, lyrics.Split('\n').Select(line => line.TrimEnd('\r')));
        return AddMetadata(body, track, album);
    }

    public static string AddMetadata(string lrc, TrackResult track, string album)
    {
        var lines = lrc.Split('\n').Select(line => line.TrimEnd('\r')).ToArray();
        var tags = new List<string>();
        AddTag("ti", track.Title);
        AddTag("ar", track.Artist);
        AddTag("al", album);
        return tags.Count == 0 ? lrc : string.Join(Environment.NewLine, tags.Concat(lines)) + Environment.NewLine;

        void AddTag(string name, string value)
        {
            if (string.IsNullOrWhiteSpace(value) || lines.Any(line => line.StartsWith($"[{name}:", StringComparison.OrdinalIgnoreCase)))
                return;
            tags.Add($"[{name}:{value}]");
        }
    }
}
