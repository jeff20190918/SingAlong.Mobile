using System.Text;

namespace SingAlong.Mobile.Services;

internal static class LyricsTextReader
{
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    public static async Task<string> ReadFileAsync(string path, CancellationToken cancellationToken)
    {
        await using var stream = File.OpenRead(path);
        return await ReadAsync(stream, cancellationToken);
    }

    public static async Task<string> ReadAsync(Stream stream, CancellationToken cancellationToken)
    {
        using var buffer = new MemoryStream();
        await stream.CopyToAsync(buffer, cancellationToken);
        return Decode(buffer.ToArray());
    }

    public static string ReadFile(string path) => Decode(File.ReadAllBytes(path));

    private static string Decode(byte[] bytes)
    {
        foreach (var encoding in new Encoding[]
        {
            new UTF32Encoding(false, true, true),
            new UTF32Encoding(true, true, true),
            new UnicodeEncoding(false, true, true),
            new UnicodeEncoding(true, true, true),
            new UTF8Encoding(true, true)
        })
        {
            var preamble = encoding.GetPreamble();
            if (StartsWith(bytes, preamble))
                return encoding.GetString(bytes, preamble.Length, bytes.Length - preamble.Length);
        }

        try
        {
            return StrictUtf8.GetString(bytes);
        }
        catch (DecoderFallbackException)
        {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            return Encoding.GetEncoding(950).GetString(bytes);
        }
    }

    private static bool StartsWith(byte[] bytes, byte[] prefix)
    {
        if (bytes.Length < prefix.Length)
            return false;
        for (var index = 0; index < prefix.Length; index++)
            if (bytes[index] != prefix[index])
                return false;
        return true;
    }
}
