using System.Collections.Concurrent;
using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace MultiCustomRP.App.Services;

/// <summary>Decoded preview image: one frame for still images, several frames for animated GIFs.</summary>
public sealed class PreviewImage
{
    public PreviewImage(IReadOnlyList<BitmapSource> frames, IReadOnlyList<TimeSpan> delays)
    {
        Frames = frames;
        Delays = delays;
    }

    public IReadOnlyList<BitmapSource> Frames { get; }
    public IReadOnlyList<TimeSpan> Delays { get; }
    public bool IsAnimated => Frames.Count > 1;
}

/// <summary>
/// Downloads remote images (http/https URLs typed into the image key fields)
/// for the live preview card and keeps the bytes in memory per URL.
/// Animated GIFs are decoded into frames so the card can play them.
/// </summary>
public static class PreviewImageLoader
{
    // Hosts such as catbox.moe reset requests that have no User-Agent header.
    private static readonly HttpClient Http = CreateClient();
    private static readonly ConcurrentDictionary<string, Task<byte[]?>> Cache = new(StringComparer.Ordinal);
    private static readonly string DiskCacheFolder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "MultiCustomRP", "preview-cache");
    // Keep the disk cache bounded: at most this many bytes and this many files.
    private const long MaxDiskCacheBytes = 200L * 1024 * 1024;
    private const int MaxDiskCacheFiles = 150;
    private static readonly object DiskLock = new();

    private static HttpClient CreateClient()
    {
        // Large GIFs on catbox can take a minute or more on a slow connection.
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(120) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Multi-CustomRP/2.0");
        return client;
    }

    public static bool IsImageUrl(string? key) =>
        !string.IsNullOrWhiteSpace(key) &&
        Uri.TryCreate(key.Trim(), UriKind.Absolute, out Uri? uri) &&
        (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp);

    /// <summary>Returns the raw bytes, or null when the URL is not reachable.</summary>
    public static Task<byte[]?> DownloadAsync(string url)
    {
        string key = url.Trim();
        return Cache.GetOrAdd(key, _ => GetBytesAsync(key));
    }

    /// <summary>Gets bytes already in memory, so the card can show them without a loading flash.</summary>
    public static bool TryGetCached(string url, out byte[]? bytes)
    {
        bytes = null;
        string key = url.Trim();
        if (!Cache.TryGetValue(key, out Task<byte[]?>? task) || !task.IsCompletedSuccessfully)
            return false;
        byte[]? value = task.Result;
        if (value is null || value.Length == 0) return false;
        bytes = value;
        return true;
    }

    /// <summary>Stores known bytes for a URL (for example, the local file that was just uploaded).</summary>
    public static void Seed(string url, byte[] bytes)
    {
        if (bytes.Length == 0) return;
        string key = url.Trim();
        Cache[key] = Task.FromResult<byte[]?>(bytes);
        SaveToDisk(key, bytes);
    }

    private static async Task<byte[]?> GetBytesAsync(string url)
    {
        byte[]? disk = ReadFromDisk(url);
        if (disk is not null) return disk;

        // Slow hosts such as catbox can take minutes for a large GIF. The free
        // wsrv.nl image proxy fetches and compresses the file in a few seconds.
        string? proxyUrl = BuildProxyUrl(url);
        if (proxyUrl is not null)
        {
            byte[]? proxied = await TryDownloadAsync(proxyUrl, TimeSpan.FromSeconds(60)).ConfigureAwait(false);
            if (proxied is not null && proxied.Length > 0)
            {
                SaveToDisk(url, proxied);
                return proxied;
            }
        }

        byte[]? direct = await TryDownloadAsync(url, TimeSpan.FromSeconds(120)).ConfigureAwait(false);
        if (direct is not null && direct.Length > 0)
        {
            SaveToDisk(url, direct);
            return direct;
        }

        // Evict failures so the next edit of the field tries again.
        Cache.TryRemove(url, out _);
        return null;
    }

    private static string DiskCachePath(string url)
    {
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(url));
        return Path.Combine(DiskCacheFolder, Convert.ToHexString(hash) + ".img");
    }

    private static byte[]? ReadFromDisk(string url)
    {
        try
        {
            string path = DiskCachePath(url);
            if (!File.Exists(path)) return null;
            byte[] bytes = File.ReadAllBytes(path);
            if (bytes.Length == 0) return null;
            // Mark as recently used so cleanup removes the oldest unused files first.
            try { File.SetLastWriteTimeUtc(path, DateTime.UtcNow); } catch { }
            return bytes;
        }
        catch
        {
            return null;
        }
    }

    private static void SaveToDisk(string url, byte[] bytes)
    {
        try
        {
            Directory.CreateDirectory(DiskCacheFolder);
            string path = DiskCachePath(url);
            File.WriteAllBytes(path, bytes);
            PruneDiskCache(path);
        }
        catch
        {
            // A full or read-only disk must not stop the preview.
        }
    }

    /// <summary>Deletes the oldest cached files when the cache passes its size or file limit.</summary>
    private static void PruneDiskCache(string keepPath)
    {
        lock (DiskLock)
        {
            try
            {
                var files = new DirectoryInfo(DiskCacheFolder).GetFiles("*.img");
                long total = 0;
                foreach (FileInfo file in files) total += file.Length;

                int count = files.Length;
                if (total <= MaxDiskCacheBytes && count <= MaxDiskCacheFiles) return;

                Array.Sort(files, (a, b) => a.LastWriteTimeUtc.CompareTo(b.LastWriteTimeUtc));
                foreach (FileInfo file in files)
                {
                    if (total <= MaxDiskCacheBytes && count <= MaxDiskCacheFiles) break;
                    if (string.Equals(file.FullName, keepPath, StringComparison.OrdinalIgnoreCase)) continue;
                    try
                    {
                        long length = file.Length;
                        file.Delete();
                        total -= length;
                        count--;
                    }
                    catch
                    {
                        // A file in use is skipped and retried next time.
                    }
                }
            }
            catch
            {
                // Cleanup must not stop the preview.
            }
        }
    }

    private static string? BuildProxyUrl(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out Uri? uri)) return null;
        if (uri.Host.EndsWith("wsrv.nl", StringComparison.OrdinalIgnoreCase)) return null;
        // wsrv.nl blocks pomf domains, so waiting for its error only slows the preview.
        if (uri.Host.EndsWith("lain.la", StringComparison.OrdinalIgnoreCase)) return null;
        // wsrv.nl wants the URL without the scheme; a full URL hangs.
        // n=125 keeps all GIF frames (the default returns only the first frame).
        string target = (uri.Host + uri.PathAndQuery).Replace("&", "%26");
        return "https://wsrv.nl/?url=" + target + "&w=160&output=gif&n=125";
    }

    private static async Task<byte[]?> TryDownloadAsync(string url, TimeSpan timeout)
    {
        try
        {
            using var cts = new CancellationTokenSource(timeout);
            using HttpResponseMessage response = await Http
                .GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cts.Token)
                .ConfigureAwait(false);
            if (!response.IsSuccessStatusCode) return null;
            return await response.Content.ReadAsByteArrayAsync(cts.Token).ConfigureAwait(false);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>Decodes image bytes (still or animated GIF). Returns null when the data is not an image.</summary>
    public static PreviewImage? Decode(byte[] bytes, int decodePixelWidth)
    {
        if (bytes.Length == 0) return null;

        if (bytes.Length > 6 &&
            bytes[0] == (byte)'G' && bytes[1] == (byte)'I' && bytes[2] == (byte)'F')
        {
            try
            {
                PreviewImage? gif = DecodeGif(bytes, decodePixelWidth);
                if (gif is not null) return gif;
            }
            catch
            {
                // Fall back to the still-image decoder below.
            }
        }

        try
        {
            BitmapSource still = DecodeStill(bytes, decodePixelWidth);
            return new PreviewImage([still], [TimeSpan.Zero]);
        }
        catch
        {
            return null;
        }
    }

    private static BitmapSource DecodeStill(byte[] bytes, int decodePixelWidth)
    {
        using var stream = new MemoryStream(bytes);
        var bitmap = new BitmapImage();
        bitmap.BeginInit();
        bitmap.CacheOption = BitmapCacheOption.OnLoad;
        if (decodePixelWidth > 0) bitmap.DecodePixelWidth = decodePixelWidth;
        bitmap.StreamSource = stream;
        bitmap.EndInit();
        bitmap.Freeze();
        return bitmap;
    }

    private static PreviewImage? DecodeGif(byte[] bytes, int decodePixelWidth)
    {
        using var stream = new MemoryStream(bytes);
        var decoder = new GifBitmapDecoder(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        int count = decoder.Frames.Count;
        if (count <= 1) return null;

        BitmapSource first = decoder.Frames[0];
        int width = first.PixelWidth;
        int height = first.PixelHeight;
        double scale = decodePixelWidth > 0 && decodePixelWidth < width ? (double)decodePixelWidth / width : 1.0;
        int outWidth = Math.Max(1, (int)Math.Round(width * scale));
        int outHeight = Math.Max(1, (int)Math.Round(height * scale));

        var frames = new List<BitmapSource>(count);
        var delays = new List<TimeSpan>(count);
        RenderTargetBitmap? canvas = null;

        for (int i = 0; i < count; i++)
        {
            BitmapFrame frame = decoder.Frames[i];
            int left = ReadMetadataInt(frame, "/imgdesc/Left");
            int top = ReadMetadataInt(frame, "/imgdesc/Top");
            int delayCentiseconds = ReadMetadataInt(frame, "/grctlext/Delay");
            int disposal = ReadMetadataInt(frame, "/grctlext/Disposal");

            RenderTargetBitmap? before = canvas;

            var visual = new DrawingVisual();
            using (DrawingContext dc = visual.RenderOpen())
            {
                if (canvas is not null)
                    dc.DrawImage(canvas, new Rect(0, 0, outWidth, outHeight));

                var target = new Rect(
                    left * scale,
                    top * scale,
                    frame.PixelWidth * scale,
                    frame.PixelHeight * scale);
                dc.DrawImage(frame, target);
            }

            var rendered = new RenderTargetBitmap(outWidth, outHeight, 96, 96, PixelFormats.Pbgra32);
            rendered.Render(visual);
            rendered.Freeze();

            frames.Add(rendered);
            // GIF delays are in 1/100 s; 0 or 1 means "as fast as possible", browsers use 100 ms.
            int ms = delayCentiseconds <= 1 ? 100 : delayCentiseconds * 10;
            delays.Add(TimeSpan.FromMilliseconds(Math.Clamp(ms, 20, 5000)));

            canvas = disposal switch
            {
                2 => null,      // restore to background
                3 => before,    // restore to previous frame
                _ => rendered,  // keep the frame
            };
        }

        return new PreviewImage(frames, delays);
    }

    private static int ReadMetadataInt(BitmapFrame frame, string query)
    {
        try
        {
            if (frame.Metadata is BitmapMetadata metadata &&
                metadata.ContainsQuery(query) &&
                metadata.GetQuery(query) is { } value)
            {
                return Convert.ToInt32(value, CultureInfo.InvariantCulture);
            }
        }
        catch
        {
            // Missing metadata is normal for some frames.
        }

        return 0;
    }
}
