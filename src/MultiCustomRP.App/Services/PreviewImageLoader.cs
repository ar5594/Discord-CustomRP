using System.Collections.Concurrent;
using System.IO;
using System.Net.Http;
using System.Windows.Media.Imaging;

namespace MultiCustomRP.App.Services;

/// <summary>
/// Downloads remote images (http/https URLs typed into the image key fields)
/// for the live preview card and keeps them in memory per URL.
/// </summary>
public static class PreviewImageLoader
{
    // Hosts such as catbox.moe reset requests that have no User-Agent header.
    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Multi-CustomRP/2.0");
        return client;
    }
    private static readonly ConcurrentDictionary<string, Task<BitmapSource?>> Cache = new(StringComparer.Ordinal);

    public static bool IsImageUrl(string? key) =>
        !string.IsNullOrWhiteSpace(key) &&
        Uri.TryCreate(key.Trim(), UriKind.Absolute, out Uri? uri) &&
        (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp);

    /// <summary>Returns the decoded image, or null when the URL is not reachable or not a decodable image.</summary>
    public static Task<BitmapSource?> LoadAsync(string url, int decodePixelWidth)
    {
        string key = $"{decodePixelWidth}|{url.Trim()}";
        return Cache.GetOrAdd(key, _ => DownloadAsync(url.Trim(), key, decodePixelWidth));
    }

    private static async Task<BitmapSource?> DownloadAsync(string url, string cacheKey, int decodePixelWidth)
    {
        try
        {
            byte[] bytes = await Http.GetByteArrayAsync(url).ConfigureAwait(false);
            using var stream = new MemoryStream(bytes);
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.DecodePixelWidth = decodePixelWidth;
            bitmap.StreamSource = stream;
            bitmap.EndInit();
            bitmap.Freeze();
            return bitmap;
        }
        catch
        {
            // Evict failures so the next edit of the field tries again.
            Cache.TryRemove(cacheKey, out _);
            return null;
        }
    }
}
