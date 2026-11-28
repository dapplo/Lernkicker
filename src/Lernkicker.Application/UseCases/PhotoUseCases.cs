using Lernkicker.Application.Ports;
using Lernkicker.Domain.Media;

namespace Lernkicker.Application.UseCases;

/// <summary>
/// Finding pictures for quizzes and lessons in a free photo archive (Wikimedia Commons): search, and fetch one
/// picture small enough to upload, with a ready credit line in the quiz's language.
/// </summary>
public sealed class PhotoUseCases(IPhotoArchive archive)
{
    public const int MaxQueryLength = 200;
    public const int MaxResults = 30;

    public async Task<Result<IReadOnlyList<PhotoInfo>>> SearchAsync(string query, int limit, bool photosOnly, CancellationToken cancellationToken = default)
    {
        query = query.Trim();
        if (query.Length is 0 or > MaxQueryLength)
        {
            return AppError.Invalid(ErrorCodes.PhotoQueryInvalid);
        }

        return await archive.SearchAsync(query, Math.Clamp(limit, 1, MaxResults), photosOnly, cancellationToken);
    }

    /// <summary>
    /// The picture at the standard width at or below <paramref name="width"/>; a picture larger than the upload
    /// limit is fetched again one width smaller.
    /// </summary>
    public async Task<Result<PhotoDownload>> GetAsync(string title, int width, CancellationToken cancellationToken = default)
    {
        if (Title(title) is not { } file)
        {
            return AppError.Invalid(ErrorCodes.PhotoQueryInvalid);
        }

        int? next = PhotoWidths.Snap(width);
        while (next is { } current)
        {
            var result = await archive.GetAsync(file, current, cancellationToken);
            if (!result.IsSuccess || result.Value.Bytes.Length <= ImageLimits.MaxBytes)
            {
                return result;
            }

            next = PhotoWidths.Smaller(current);
        }

        return new AppError(ErrorKind.TooLarge, ErrorCodes.PhotoTooLarge);
    }

    /// <summary>
    /// The archive's name of a file, from a name with or without <c>File:</c> or a link to its page:
    /// "File:Wheat close-up.JPG", "Wheat close-up.JPG" or "https://commons.wikimedia.org/wiki/File:Wheat_close-up.JPG".
    /// </summary>
    public static string? Title(string text)
    {
        text = text.Trim();
        if (Uri.TryCreate(text, UriKind.Absolute, out var url) && url.Scheme is "https" or "http")
        {
            var marker = url.AbsolutePath.IndexOf("/wiki/", StringComparison.Ordinal);
            if (marker < 0)
            {
                return null;
            }

            text = Uri.UnescapeDataString(url.AbsolutePath[(marker + "/wiki/".Length)..]);
        }

        foreach (var prefix in new[] { "File:", "Datei:", "Image:" })
        {
            if (text.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                text = text[prefix.Length..];
                break;
            }
        }

        text = text.Replace('_', ' ').Trim();
        return text.Length is 0 or > MaxQueryLength || text.IndexOfAny(['|', '#', '<', '>', '[', ']', '{', '}', '\n', '\r']) >= 0
            ? null
            : "File:" + char.ToUpperInvariant(text[0]) + text[1..];
    }

    /// <summary>
    /// The <c>credit</c> of a picture in a quiz or lesson, e.g. "Foto: Hans Muster, Wikimedia Commons, CC BY-SA 4.0"
    /// (German) or "Photo: …" (any other language); <paramref name="edited"/> adds that arrows, labels or a crop were added.
    /// </summary>
    public static string Credit(PhotoInfo info, string language, bool edited = false)
    {
        var german = language.StartsWith("de", StringComparison.OrdinalIgnoreCase);
        var parts = new List<string>();
        if (!string.IsNullOrWhiteSpace(info.Author))
        {
            parts.Add(info.Author);
        }

        parts.Add("Wikimedia Commons");
        parts.Add(info.License);
        var credit = (german ? "Foto: " : "Photo: ") + string.Join(", ", parts) + (edited ? german ? ", bearbeitet" : ", edited" : "");
        return credit.Length <= MaxCreditLength ? credit : credit[..(MaxCreditLength - 1)] + "…";
    }

    // The formats allow 200 characters
    private const int MaxCreditLength = 200;
}
