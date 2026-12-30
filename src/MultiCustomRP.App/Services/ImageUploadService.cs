using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;

namespace MultiCustomRP.App.Services;

/// <summary>
/// Uploads a local image file to a public host and returns an HTTPS link that
/// Discord can show as the large or small presence image.
/// pomf.lain.la is tried first because it is faster; catbox.moe is the
/// fallback when pomf fails or does not keep the file.
/// </summary>
public static class ImageUploadService
{
    public const long MaxFileBytes = 10 * 1024 * 1024;
    public const string FileDialogFilter = "*.png;*.jpg;*.jpeg;*.gif;*.webp";

    private const string CatboxEndpoint = "https://catbox.moe/user/api.php";
    private const string PomfEndpoint = "https://pomf.lain.la/upload.php";

    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Multi-CustomRP/2.0");
        return client;
    }

    public static bool IsSupported(string path)
    {
        string extension = Path.GetExtension(path);
        return extension.Equals(".png", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".jpg", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".jpeg", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".gif", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".webp", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Uploads the file and returns its public URL. Throws on failure.</summary>
    public static async Task<string> UploadAsync(string filePath, CancellationToken cancellationToken = default)
    {
        var info = new FileInfo(filePath);
        if (!info.Exists)
            throw new FileNotFoundException("file not found", filePath);
        if (info.Length == 0)
            throw new InvalidOperationException("empty file");
        if (info.Length > MaxFileBytes)
            throw new InvalidOperationException("file too large");

        byte[] bytes = await File.ReadAllBytesAsync(filePath, cancellationToken);
        string contentType = ContentTypeFor(filePath);

        string? url = await UploadToPomfAsync(bytes, info.Name, contentType, cancellationToken);
        if (url is not null)
            return url;

        url = await UploadToCatboxAsync(bytes, info.Name, contentType, filePath, cancellationToken);
        if (url is not null)
            return url;

        throw new InvalidOperationException("the image host did not keep the file. Try again later");
    }

    // ------------------------------------------------------------------ catbox.moe

    private static async Task<string?> UploadToCatboxAsync(
        byte[] bytes, string fileName, string contentType, string filePath, CancellationToken cancellationToken)
    {
        string? url = await TryPostCatboxAsync(bytes, fileName, contentType, cancellationToken);
        if (url is not null && await ServesSameFileAsync(url, bytes, cancellationToken))
            return url;

        // catbox returns the link of an earlier upload when the file content is the same.
        // Some of those links serve an empty file, so retry with one harmless trailing byte.
        // catbox also accepts uploads and still serves 0 bytes, so the result is checked too.
        if (CanAddTrailingByte(filePath))
        {
            byte[] padded = new byte[bytes.Length + 1];
            bytes.CopyTo(padded, 0);
            string? retryUrl = await TryPostCatboxAsync(padded, fileName, contentType, cancellationToken);
            if (retryUrl is not null && await ServesSameFileAsync(retryUrl, padded, cancellationToken))
                return retryUrl;
        }

        return null;
    }

    private static async Task<string?> TryPostCatboxAsync(
        byte[] bytes, string fileName, string contentType, CancellationToken cancellationToken)
    {
        try
        {
            using var form = new MultipartFormDataContent();
            form.Add(new StringContent("fileupload"), "reqtype");

            var file = new ByteArrayContent(bytes);
            file.Headers.ContentType = new MediaTypeHeaderValue(contentType);
            form.Add(file, "fileToUpload", fileName);

            using HttpResponseMessage response = await Http.PostAsync(CatboxEndpoint, form, cancellationToken);
            string body = (await response.Content.ReadAsStringAsync(cancellationToken)).Trim();

            return response.IsSuccessStatusCode && body.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
                ? body
                : null;
        }
        catch (HttpRequestException)
        {
            return null;
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return null;
        }
    }

    // ------------------------------------------------------------------ pomf.lain.la (fallback)

    private static async Task<string?> UploadToPomfAsync(
        byte[] bytes, string fileName, string contentType, CancellationToken cancellationToken)
    {
        try
        {
            using var form = new MultipartFormDataContent();
            var file = new ByteArrayContent(bytes);
            file.Headers.ContentType = new MediaTypeHeaderValue(contentType);
            form.Add(file, "files[]", fileName);

            using HttpResponseMessage response = await Http.PostAsync(PomfEndpoint, form, cancellationToken);
            string body = await response.Content.ReadAsStringAsync(cancellationToken);
            if (!response.IsSuccessStatusCode || body.Length == 0)
                return null;

            using JsonDocument doc = JsonDocument.Parse(body);
            if (!doc.RootElement.TryGetProperty("files", out JsonElement files) ||
                files.ValueKind != JsonValueKind.Array ||
                files.GetArrayLength() == 0 ||
                !files[0].TryGetProperty("url", out JsonElement urlElement))
            {
                return null;
            }

            string url = (urlElement.GetString() ?? "").Trim();
            if (!url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                return null;

            return await ServesSameFileAsync(url, bytes, cancellationToken) ? url : null;
        }
        catch (HttpRequestException)
        {
            return null;
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    // ------------------------------------------------------------------ verification

    /// <summary>Checks that the public link returns the exact bytes that were uploaded.</summary>
    private static async Task<bool> ServesSameFileAsync(
        string url, byte[] expected, CancellationToken cancellationToken)
    {
        try
        {
            using HttpResponseMessage response = await Http.GetAsync(
                url, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            if (!response.IsSuccessStatusCode)
                return false;

            byte[] served = await response.Content.ReadAsByteArrayAsync(cancellationToken);
            return served.AsSpan().SequenceEqual(expected);
        }
        catch (HttpRequestException)
        {
            return false;
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return false;
        }
    }

    /// <summary>PNG, JPEG and GIF readers ignore bytes after the end of the image.</summary>
    private static bool CanAddTrailingByte(string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".png" or ".jpg" or ".jpeg" or ".gif" => true,
        _ => false,
    };

    private static string ContentTypeFor(string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".png" => "image/png",
        ".gif" => "image/gif",
        ".webp" => "image/webp",
        _ => "image/jpeg",
    };
}
