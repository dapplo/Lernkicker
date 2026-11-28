using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;
using Lernkicker.Application;
using Lernkicker.Application.Ports;
using Lernkicker.Domain.Media;

namespace Lernkicker.Commons;

/// <summary>
/// Searches and fetches pictures on Wikimedia Commons through its API (https://commons.wikimedia.org/w/api.php).
/// Follows Wikimedia's rules for programs: a User-Agent that names the program, one request at a time, waiting
/// when asked to (HTTP 429, Retry-After), and only the standard thumbnail widths. Fetched pictures are kept in a
/// <see cref="PhotoCache"/>, search results in memory for a few hours.
/// </summary>
public sealed partial class CommonsArchive : IPhotoArchive, IDisposable
{
    public const string ApiUrl = "https://commons.wikimedia.org/w/api.php";

    /// <summary>Wikimedia asks programs to say what they are and where to find out more; no personal data.</summary>
    public const string UserAgent = "Lernkicker/1.0 (+https://github.com/dapplo/Lernkicker; self-hosted learning app for children)";

    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(60);
    public static readonly TimeSpan SearchCacheTime = TimeSpan.FromHours(6);

    private const int MaxAttempts = 4;
    private const int MaxSearchesCached = 200;
    private const int MaxDescriptionLength = 300;
    private static readonly TimeSpan MaxWait = TimeSpan.FromSeconds(30);

    private const string MetadataFields = "Artist|LicenseShortName|LicenseUrl|ImageDescription|AttributionRequired";

    private readonly HttpClient _http;
    private readonly PhotoCache _cache;
    private readonly TimeProvider _time;
    private readonly Func<TimeSpan, CancellationToken, Task> _delay;

    // Wikimedia asks for one request at a time
    private readonly SemaphoreSlim _oneAtATime = new(1, 1);
    private readonly Dictionary<string, (DateTimeOffset At, IReadOnlyList<PhotoInfo> Photos)> _searches = [];

    /// <param name="handler">The HTTP handler (tests pass a fake one).</param>
    /// <param name="delay">How to wait before trying again; tests skip the waiting.</param>
    public CommonsArchive(PhotoCache cache, TimeProvider time, HttpMessageHandler? handler = null, Func<TimeSpan, CancellationToken, Task>? delay = null)
    {
        _cache = cache;
        _time = time;
        _delay = delay ?? ((wait, token) => Task.Delay(wait, time, token));
        _http = new HttpClient(handler ?? new SocketsHttpHandler
        {
            // Only Wikimedia's own addresses are asked; a redirect elsewhere is not followed
            AllowAutoRedirect = false,
            AutomaticDecompression = DecompressionMethods.All,
            PooledConnectionLifetime = TimeSpan.FromMinutes(10),
        })
        {
            Timeout = Timeout,
            MaxResponseContentBufferSize = 16 * 1024 * 1024,
        };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd(UserAgent);
        _http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("*/*"));
    }

    public async Task<Result<IReadOnlyList<PhotoInfo>>> SearchAsync(string query, int limit, bool photosOnly, CancellationToken cancellationToken = default)
    {
        var key = $"{photosOnly}|{limit}|{query}";
        lock (_searches)
        {
            if (_searches.TryGetValue(key, out var hit) && _time.GetUtcNow() - hit.At < SearchCacheTime)
            {
                return Result<IReadOnlyList<PhotoInfo>>.Ok(hit.Photos);
            }
        }

        var search = photosOnly ? $"{query} filetype:bitmap" : query;
        var answer = await ApiAsync(
            new Dictionary<string, string>
            {
                ["generator"] = "search",
                ["gsrsearch"] = search,
                ["gsrnamespace"] = "6",
                ["gsrlimit"] = limit.ToString(),
                ["prop"] = "imageinfo",
                ["iiprop"] = "url|size|mime|extmetadata",
                ["iiextmetadatafilter"] = MetadataFields,
                ["iiextmetadatalanguage"] = "en",
            },
            cancellationToken);
        if (!answer.IsSuccess)
        {
            return answer.Error!;
        }

        using var json = answer.Value;
        var photos = new List<(int Index, PhotoInfo Info)>();
        if (json.RootElement.TryGetProperty("query", out var queryResult) && queryResult.TryGetProperty("pages", out var pages))
        {
            foreach (var page in pages.EnumerateArray())
            {
                if (Info(page) is { } info)
                {
                    photos.Add((page.TryGetProperty("index", out var index) ? index.GetInt32() : int.MaxValue, info.Info));
                }
            }
        }

        IReadOnlyList<PhotoInfo> result = photos.OrderBy(p => p.Index).Select(p => p.Info).ToList();
        lock (_searches)
        {
            if (_searches.Count >= MaxSearchesCached)
            {
                _searches.Clear();
            }

            _searches[key] = (_time.GetUtcNow(), result);
        }

        return Result<IReadOnlyList<PhotoInfo>>.Ok(result);
    }

    public async Task<Result<PhotoDownload>> GetAsync(string title, int width, CancellationToken cancellationToken = default)
    {
        if (_cache.Find(title, width) is { } cached)
        {
            return cached;
        }

        var answer = await ApiAsync(
            new Dictionary<string, string>
            {
                ["titles"] = title,
                ["prop"] = "imageinfo",
                ["iiprop"] = "url|size|mime|extmetadata",
                ["iiextmetadatafilter"] = MetadataFields,
                ["iiextmetadatalanguage"] = "en",
                ["iiurlwidth"] = width.ToString(),
            },
            cancellationToken);
        if (!answer.IsSuccess)
        {
            return answer.Error!;
        }

        Found? found;
        using (var json = answer.Value)
        {
            found = json.RootElement.TryGetProperty("query", out var query) && query.TryGetProperty("pages", out var pages)
                ? pages.EnumerateArray().Select(Info).FirstOrDefault(f => f is not null)
                : null;
        }

        if (found is null)
        {
            return AppError.NotFound(ErrorCodes.PhotoNotFound);
        }

        // A raster picture no wider than asked comes as it is; everything else (bigger, SVG, TIFF, PDF) as thumbnail
        var original = IsRaster(found.Info.MimeType) && found.Info.Width <= width;
        var url = original ? found.Url : found.ThumbUrl;
        if (url is null || !IsWikimedia(url))
        {
            return AppError.Invalid(ErrorCodes.PhotoUnreachable);
        }

        var download = await DownloadAsync(url, cancellationToken);
        if (!download.IsSuccess)
        {
            return download.Error!;
        }

        var bytes = download.Value;
        if (ImageFormats.Detect(bytes) is not { } contentType)
        {
            return AppError.Invalid(ErrorCodes.PhotoUnreachable);
        }

        var photo = original
            ? new PhotoDownload(found.Info, bytes, contentType, found.Info.Width, found.Info.Height)
            : new PhotoDownload(found.Info, bytes, contentType, found.ThumbWidth ?? width, found.ThumbHeight ?? 0);
        _cache.Store(title, width, photo);
        return photo;
    }

    public void Dispose()
    {
        _http.Dispose();
        _oneAtATime.Dispose();
    }

    private sealed record Found(PhotoInfo Info, Uri? Url, Uri? ThumbUrl, int? ThumbWidth, int? ThumbHeight);

    private static Found? Info(JsonElement page)
    {
        if (page.TryGetProperty("missing", out _) || !page.TryGetProperty("imageinfo", out var infos) || infos.GetArrayLength() == 0)
        {
            return null;
        }

        var info = infos[0];
        var meta = info.TryGetProperty("extmetadata", out var m) ? m : default;
        var license = Meta(meta, "LicenseShortName") ?? "see the file page";
        var photo = new PhotoInfo(
            page.GetProperty("title").GetString()!,
            String(info, "descriptionurl") ?? "",
            Shorten(Meta(meta, "ImageDescription")),
            Meta(meta, "Artist"),
            license,
            Meta(meta, "LicenseUrl"),
            !string.Equals(Meta(meta, "AttributionRequired"), "false", StringComparison.OrdinalIgnoreCase),
            String(info, "mime") ?? "",
            Int(info, "width") ?? 0,
            Int(info, "height") ?? 0,
            info.TryGetProperty("size", out var size) ? size.GetInt64() : 0);
        return new Found(photo, Url(String(info, "url")), Url(String(info, "thumburl")), Int(info, "thumbwidth"), Int(info, "thumbheight"));
    }

    private static string? String(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static int? Int(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number ? value.GetInt32() : null;

    private static Uri? Url(string? text) =>
        text is null ? null : Uri.TryCreate(text.StartsWith("//") ? "https:" + text : text, UriKind.Absolute, out var url) ? url : null;

    /// <summary>A metadata value as plain text: Commons gives HTML (links, spans) with entities.</summary>
    private static string? Meta(JsonElement meta, string name)
    {
        if (meta.ValueKind != JsonValueKind.Object || !meta.TryGetProperty(name, out var field) || !field.TryGetProperty("value", out var value))
        {
            return null;
        }

        var text = value.ValueKind == JsonValueKind.String ? value.GetString()! : value.ToString();
        text = WebUtility.HtmlDecode(Tags().Replace(text, " "));
        text = Spaces().Replace(text, " ").Trim();
        return text.Length == 0 ? null : text;
    }

    private static string? Shorten(string? text) =>
        text is null || text.Length <= MaxDescriptionLength ? text : text[..(MaxDescriptionLength - 1)] + "…";

    private static bool IsRaster(string mime) => mime is ImageFormats.Jpeg or ImageFormats.Png or ImageFormats.Gif or ImageFormats.WebP;

    private static bool IsWikimedia(Uri url) =>
        url.Scheme == Uri.UriSchemeHttps && (url.Host == "upload.wikimedia.org" || url.Host.EndsWith(".wikimedia.org", StringComparison.Ordinal));

    private async Task<Result<JsonDocument>> ApiAsync(Dictionary<string, string> parameters, CancellationToken cancellationToken)
    {
        parameters["action"] = "query";
        parameters["format"] = "json";
        parameters["formatversion"] = "2";
        // Wikimedia's way to let a busy server refuse a program first
        parameters["maxlag"] = "5";
        var url = new Uri(ApiUrl + "?" + string.Join("&", parameters.Select(p => $"{p.Key}={Uri.EscapeDataString(p.Value)}")));
        var bytes = await DownloadAsync(url, cancellationToken);
        if (!bytes.IsSuccess)
        {
            return bytes.Error!;
        }

        try
        {
            var json = JsonDocument.Parse(bytes.Value);
            if (json.RootElement.TryGetProperty("error", out _))
            {
                json.Dispose();
                return AppError.Invalid(ErrorCodes.PhotoUnreachable);
            }

            return json;
        }
        catch (JsonException)
        {
            return AppError.Invalid(ErrorCodes.PhotoUnreachable);
        }
    }

    private async Task<Result<byte[]>> DownloadAsync(Uri url, CancellationToken cancellationToken)
    {
        await _oneAtATime.WaitAsync(cancellationToken);
        try
        {
            for (var attempt = 1; ; attempt++)
            {
                HttpResponseMessage response;
                try
                {
                    response = await _http.GetAsync(url, HttpCompletionOption.ResponseContentRead, cancellationToken);
                }
                catch (Exception e) when (e is HttpRequestException or TaskCanceledException or IOException && !cancellationToken.IsCancellationRequested)
                {
                    if (attempt >= MaxAttempts)
                    {
                        return AppError.Invalid(ErrorCodes.PhotoUnreachable);
                    }

                    await _delay(TimeSpan.FromSeconds(2 * attempt), cancellationToken);
                    continue;
                }

                using (response)
                {
                    if (response.IsSuccessStatusCode && !response.Headers.Contains("Retry-After"))
                    {
                        return await response.Content.ReadAsByteArrayAsync(cancellationToken);
                    }

                    // 429 (too many requests), 503 with maxlag, or a short hiccup: wait as asked and try again
                    var busy = response.StatusCode is HttpStatusCode.TooManyRequests or HttpStatusCode.ServiceUnavailable or HttpStatusCode.BadGateway or HttpStatusCode.GatewayTimeout
                        || response.IsSuccessStatusCode;
                    if (!busy)
                    {
                        return response.StatusCode == HttpStatusCode.NotFound
                            ? AppError.NotFound(ErrorCodes.PhotoNotFound)
                            : AppError.Invalid(ErrorCodes.PhotoUnreachable);
                    }

                    if (attempt >= MaxAttempts)
                    {
                        return AppError.Invalid(response.StatusCode == HttpStatusCode.TooManyRequests ? ErrorCodes.PhotoRateLimited : ErrorCodes.PhotoUnreachable);
                    }

                    await _delay(Wait(response, attempt), cancellationToken);
                }
            }
        }
        finally
        {
            _oneAtATime.Release();
        }
    }

    private TimeSpan Wait(HttpResponseMessage response, int attempt)
    {
        var asked = response.Headers.RetryAfter switch
        {
            { Delta: { } delta } => delta,
            { Date: { } date } => date - _time.GetUtcNow(),
            _ => TimeSpan.FromSeconds(5 * attempt),
        };
        return asked < TimeSpan.FromSeconds(1) ? TimeSpan.FromSeconds(1) : asked > MaxWait ? MaxWait : asked;
    }

    [GeneratedRegex("<[^>]*>")]
    private static partial Regex Tags();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();
}
