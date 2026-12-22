using System.Collections.Concurrent;
using System.Globalization;
using System.IO;
using System.Net.Http;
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

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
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

    private static async Task<byte[]?> GetBytesAsync(string url)
    {
        try
        {
            return await Http.GetByteArrayAsync(url).ConfigureAwait(false);
        }
        catch
        {
            // Evict failures so the next edit of the field tries again.
            Cache.TryRemove(url, out _);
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
