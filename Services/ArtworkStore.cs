using System.Text.RegularExpressions;
using System.Net;
using SkiaSharp;
using System.Runtime.CompilerServices;
using SingAlong.Mobile.Models;

namespace SingAlong.Mobile.Services;

internal static class ArtworkStore
{
    private static readonly ConditionalWeakTable<TrackResult, Lazy<Task<ImageSource?>>> Thumbnails = new();
    private static readonly SemaphoreSlim ThumbnailReaders = new(2);

    public static void InvalidateThumbnail(TrackResult track) => Thumbnails.Remove(track);

    public static Task<ImageSource?> GetThumbnailAsync(TrackResult track, string audioPath) =>
        GetThumbnailAsync(track, () => ReadEmbeddedArtwork(audioPath));

#if ANDROID
    public static Task<ImageSource?> GetThumbnailAsync(TrackResult track, AndroidMusicFolderService.ManualAlignmentRequest request) =>
        GetThumbnailAsync(track, () =>
        {
            if (!IsSupportedAudio(request.FileName)) return null;
            using var retriever = new Android.Media.MediaMetadataRetriever();
            retriever.SetDataSource(Android.App.Application.Context, request.AudioUri);
            return retriever.GetEmbeddedPicture();
        });
#endif

    private static Task<ImageSource?> GetThumbnailAsync(TrackResult track, Func<byte[]?> read) =>
        Thumbnails.GetValue(track, _ => new Lazy<Task<ImageSource?>>(() => Task.Run(async () =>
        {
            await ThumbnailReaders.WaitAsync();
            try
            {
                var bytes = read();
                if (bytes is null) return null;
                using var bitmap = SKBitmap.Decode(bytes);
                if (bitmap is null || bitmap.Width < 1 || bitmap.Height < 1) return null;
                var scale = Math.Min(1f, 64f / Math.Max(bitmap.Width, bitmap.Height));
                using var small = bitmap.Resize(new SKImageInfo(Math.Max(1, (int)(bitmap.Width * scale)),
                    Math.Max(1, (int)(bitmap.Height * scale))), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
                if (small is null) return null;
                using var image = SKImage.FromBitmap(small);
                using var encoded = image.Encode(SKEncodedImageFormat.Png, 90);
                if (encoded is null) return null;
                var thumbnail = encoded.ToArray();
                return ImageSource.FromStream(() => new MemoryStream(thumbnail));
            }
            catch (Exception) { return null; }
            finally { ThumbnailReaders.Release(); }
        }))).Value;
    private const int ImageSize = 512;
    private const int MaxSourceBytes = 20 * 1024 * 1024;
    private const int MaxOutputBytes = 600 * 1024;

    public static ImageSource? GetImageSource(string audioPath)
    {
        var bytes = ReadEmbeddedArtwork(audioPath);
        return bytes is null ? null : ImageSource.FromStream(() => new MemoryStream(bytes));
    }

#if ANDROID
    public static async Task<ImageSource?> GetImageSourceAsync(AndroidMusicFolderService.ManualAlignmentRequest request)
    {
        if (!IsSupportedAudio(request.FileName))
            return null;

        var temporaryPath = Path.Combine(FileSystem.CacheDirectory, $"artwork-read-{Guid.NewGuid():N}{Path.GetExtension(request.FileName)}");
        try
        {
            using (var source = Android.App.Application.Context.ContentResolver?.OpenInputStream(request.AudioUri)
                ?? throw new IOException(LocalText.T("無法讀取原音樂檔。")))
            await using (var destination = File.Create(temporaryPath))
                await source.CopyToAsync(destination);

            var bytes = await Task.Run(() => ReadEmbeddedArtwork(temporaryPath));
            return bytes is null ? null : ImageSource.FromStream(() => new MemoryStream(bytes));
        }
        finally
        {
            try { File.Delete(temporaryPath); }
            catch { }
        }
    }

    public static async Task<byte[]> PrepareImageAsync(Stream source) => await ImportCoreAsync(source);
#endif

    public static async Task EmbedImageAsync(string audioPath, Stream source)
    {
        var bytes = await ImportCoreAsync(source);
        await SaveEmbeddedArtworkAsync(audioPath, bytes);
    }

    public static Task SaveEmbeddedArtworkAsync(string audioPath, byte[] imageBytes, CancellationToken cancellationToken = default)
    {
        EnsureSupportedAudio(audioPath);
        return Task.Run(() =>
        {
            using var file = TagLib.File.Create(audioPath);
            SetFrontCover(file, imageBytes);
            file.Save();
        }, cancellationToken);
    }

    internal static void SetFrontCover(TagLib.File file, byte[] imageBytes)
    {
        var cover = new TagLib.Picture(new TagLib.ByteVector(imageBytes))
        {
            Type = TagLib.PictureType.FrontCover,
            MimeType = "image/jpeg",
            Filename = "cover.jpg"
        };
        file.Tag.Pictures = (file.Tag.Pictures ?? [])
            .Where(picture => picture.Type != TagLib.PictureType.FrontCover)
            .Append(cover)
            .ToArray();
    }

    private static byte[]? ReadEmbeddedArtwork(string audioPath)
    {
        if (!IsSupportedAudio(audioPath))
            return null;
        using var file = TagLib.File.Create(audioPath);
        var picture = file.Tag.Pictures.FirstOrDefault(item => item.Type == TagLib.PictureType.FrontCover)
            ?? file.Tag.Pictures.FirstOrDefault();
        return picture?.Data.Data is { Length: > 0 } bytes ? bytes : null;
    }

    private static bool IsSupportedAudio(string audioPath) =>
        Path.GetExtension(audioPath).Equals(".mp3", StringComparison.OrdinalIgnoreCase) ||
        Path.GetExtension(audioPath).Equals(".flac", StringComparison.OrdinalIgnoreCase);

    private static void EnsureSupportedAudio(string audioPath)
    {
        if (!IsSupportedAudio(audioPath))
            throw new NotSupportedException(LocalText.T("封面內嵌目前支援 MP3 與 FLAC 音樂檔。"));
    }

    public static async Task<byte[]> ImportCoreAsync(Stream source)
    {
        using var input = new MemoryStream();
        var buffer = new byte[81920];
        int read;
        while ((read = await source.ReadAsync(buffer)) > 0)
        {
            if (input.Length + read > MaxSourceBytes)
                throw new InvalidDataException(LocalText.T("圖片檔案太大，請選擇 20 MB 以下的圖片。"));
            await input.WriteAsync(buffer.AsMemory(0, read));
        }

        input.Position = 0;
        using var codec = SKCodec.Create(input) ?? throw new InvalidDataException(LocalText.T("無法讀取這個圖片格式。"));
        var sourceInfo = codec.Info;
        if (sourceInfo.Width < 1 || sourceInfo.Height < 1)
            throw new InvalidDataException(LocalText.T("圖片尺寸無效。"));

        var scale = Math.Min(1f, (float)ImageSize / Math.Max(sourceInfo.Width, sourceInfo.Height));
        var scaledSize = codec.GetScaledDimensions(scale);
        using var decoded = SKBitmap.Decode(codec, new SKImageInfo(scaledSize.Width, scaledSize.Height))
            ?? throw new InvalidDataException(LocalText.T("無法解碼這張圖片。"));
        using var decodedImage = SKImage.FromBitmap(decoded);
        using var resized = new SKBitmap(new SKImageInfo(ImageSize, ImageSize, SKColorType.Rgba8888, SKAlphaType.Premul));
        using (var canvas = new SKCanvas(resized))
        {
            canvas.Clear(SKColors.Black);
            var left = (ImageSize - decoded.Width) / 2f;
            var top = (ImageSize - decoded.Height) / 2f;
            canvas.DrawImage(decodedImage, new SKRect(0, 0, decoded.Width, decoded.Height),
                new SKRect(left, top, left + decoded.Width, top + decoded.Height),
                new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear), null!);
        }

        using var image = SKImage.FromBitmap(resized);
        for (var quality = 85; quality >= 45; quality -= 10)
        {
            using var encoded = image.Encode(SKEncodedImageFormat.Jpeg, quality)
                ?? throw new InvalidDataException(LocalText.T("圖片轉換失敗。"));
            if (encoded.Size > MaxOutputBytes) continue;
            using var output = new MemoryStream();
            encoded.SaveTo(output);
            return output.ToArray();
        }

        throw new InvalidDataException(LocalText.T("圖片轉換失敗。"));
    }

    public static Task ImportFromClipboardAsync(Func<Stream, Task> import) =>
        ReadClipboardAndImportAsync(import);

    private static async Task ReadClipboardAndImportAsync(Func<Stream, Task> import)
    {
#if ANDROID
        var context = Android.App.Application.Context;
        var clipboard = context.GetSystemService(Android.Content.Context.ClipboardService) as Android.Content.ClipboardManager;
        var item = clipboard?.PrimaryClip?.GetItemAt(0);
        Exception? uriError = null;
        if (item?.Uri is { } imageUri)
        {
            try
            {
                if (Uri.TryCreate(imageUri.ToString(), UriKind.Absolute, out var uri) &&
                    uri.Scheme is "http" or "https")
                {
                    await ImportFromUrlAsync(uri, import);
                    return;
                }

                if (imageUri.Scheme == "file" && !string.IsNullOrWhiteSpace(imageUri.Path))
                {
                    await using var fileStream = File.OpenRead(imageUri.Path);
                    await import(fileStream);
                    return;
                }

                if (imageUri.Scheme == "content")
                {
                    using var imageStream = context.ContentResolver?.OpenInputStream(imageUri)
                        ?? throw new IOException(LocalText.T("無法讀取剪貼簿中的圖片。"));
                    await import(imageStream);
                    return;
                }
            }
            catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or Java.IO.FileNotFoundException)
            {
                uriError = error;
            }
        }
        var html = item?.HtmlText;
        var htmlImageUrl = GetImageUrlFromHtml(html);
        if (htmlImageUrl is not null)
        {
            await ImportFromUrlAsync(htmlImageUrl, import);
            return;
        }
        var text = item?.Text?.ToString();
#elif WINDOWS
        var data = Windows.ApplicationModel.DataTransfer.Clipboard.GetContent();
        string? html = null;
        string? text = null;
        if (data.Contains(Windows.ApplicationModel.DataTransfer.StandardDataFormats.Html))
            html = await data.GetHtmlFormatAsync();
        if (data.Contains(Windows.ApplicationModel.DataTransfer.StandardDataFormats.Text))
            text = await data.GetTextAsync();

        Exception? sourceError = null;
        Uri? previousSourceUri = null;
        foreach (var sourceUri in new[] { GetImageUrlFromHtml(html), GetWebUri(text) })
        {
            if (sourceUri is null || sourceUri == previousSourceUri)
                continue;
            previousSourceUri = sourceUri;
            try
            {
                await ImportFromUrlAsync(sourceUri, import);
                return;
            }
            catch (Exception error) when (error is HttpRequestException or IOException or InvalidDataException or TaskCanceledException)
            {
                sourceError = error;
            }
        }

        if (data.Contains(Windows.ApplicationModel.DataTransfer.StandardDataFormats.Bitmap))
        {
            var bitmap = await data.GetBitmapAsync();
            using var imageStream = await bitmap.OpenReadAsync();
            using var stream = imageStream.AsStream();
            await import(stream);
            return;
        }
        if (sourceError is not null)
            throw new InvalidDataException(LocalText.T("無法讀取剪貼簿中的圖片網址。"), sourceError);
#else
        var text = await Clipboard.Default.GetTextAsync();
#endif

        var textUri = GetWebUri(text);
        if (textUri is not null)
        {
            await ImportFromUrlAsync(textUri, import);
            return;
        }

#if ANDROID
        textUri = GetWebUri(await Clipboard.Default.GetTextAsync());
        if (textUri is not null)
        {
            await ImportFromUrlAsync(textUri, import);
            return;
        }
        if (uriError is not null)
            throw new InvalidDataException(LocalText.T("手機無法讀取複製的圖片；請在搜尋頁長按圖片，選「複製圖片連結」，再回來貼上。"), uriError);
#endif
        throw new InvalidDataException(LocalText.T("剪貼簿沒有圖片或圖片網址；在網頁複製圖片，或複製圖片連結後再試一次。"));
    }

    private static async Task ImportFromUrlAsync(Uri uri, Func<Stream, Task> import)
    {
        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        using var response = await client.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead);
        response.EnsureSuccessStatusCode();
        if (response.Content.Headers.ContentLength > MaxSourceBytes)
            throw new InvalidDataException(LocalText.T("圖片檔案太大，請選擇 20 MB 以下的圖片。"));
        await using var imageStream = await response.Content.ReadAsStreamAsync();
        await import(imageStream);
    }

    private static Uri? GetImageUrlFromHtml(string? html)
    {
        if (string.IsNullOrWhiteSpace(html)) return null;
        var match = Regex.Match(html, "<img\\b[^>]*\\bsrc\\s*=\\s*['\\\"](?<url>[^'\\\"]+)", RegexOptions.IgnoreCase);
        return Uri.TryCreate(WebUtility.HtmlDecode(match.Groups["url"].Value), UriKind.Absolute, out var uri) &&
            uri.Scheme is "http" or "https" ? uri : null;
    }

    private static Uri? GetWebUri(string? text) =>
        Uri.TryCreate(text?.Trim(), UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https" ? uri : null;

    public static Task SearchOnlineAsync(TrackResult track)
    {
        var query = string.Join(" ", new[] { track.Artist, track.Album, track.Title, "專輯封面" }
            .Where(value => !string.IsNullOrWhiteSpace(value)));
#if ANDROID
        var uri = new Uri($"https://www.bing.com/images/search?q={Uri.EscapeDataString(query)}");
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
        var uri = new Uri($"https://www.google.com/search?tbm=isch&q={Uri.EscapeDataString(query)}");
        return Launcher.Default.OpenAsync(uri);
#endif
    }
}
