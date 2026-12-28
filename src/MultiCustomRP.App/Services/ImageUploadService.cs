using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;

namespace MultiCustomRP.App.Services;

/// <summary>
/// Uploads a local image file to catbox.moe and returns a public HTTPS link that
/// Discord can show as the large or small presence image.
/// </summary>
public static class ImageUploadService
{
    public const long MaxFileBytes = 10 * 1024 * 1024;
    public const string FileDialogFilter = "*.png;*.jpg;*.jpeg;*.gif;*.webp";

    private const string Endpoint = "https://catbox.moe/user/api.php";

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

        string url = await PostFileAsync(bytes, info.Name, contentType, cancellationToken);
        if (await ServesSameFileAsync(url, bytes, cancellationToken))
            return url;

        // catbox returns the link of an earlier upload when the file content is the same.
        // Some of those links serve an empty file, so retry with one harmless trailing byte.
        if (CanAddTrailingByte(filePath))
        {
            byte[] padded = new byte[bytes.Length + 1];
            bytes.CopyTo(padded, 0);
            string retryUrl = await PostFileAsync(padded, info.Name, contentType, cancellationToken);
            if (await ServesSameFileAsync(retryUrl, padded, cancellationToken))
                return retryUrl;
        }

        throw new InvalidOperationException("the image link is empty on the host");
    }

    private static async Task<string> PostFileAsync(
        byte[] bytes, string fileName, string contentType, CancellationToken cancellationToken)
    {
        using var form = new MultipartFormDataContent();
        form.Add(new StringContent("fileupload"), "reqtype");

        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        form.Add(file, "fileToUpload", fileName);

        using HttpResponseMessage response = await Http.PostAsync(Endpoint, form, cancellationToken);
        string body = (await response.Content.ReadAsStringAsync(cancellationToken)).Trim();

        if (!response.IsSuccessStatusCode || !body.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            string reason = body.Length is > 0 and <= 160
                ? body
                : $"HTTP {(int)response.StatusCode}";
            throw new InvalidOperationException(reason);
        }

        return body;
    }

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
