namespace Lernkicker.Application.Ports;

/// <summary>
/// A free photo archive on the internet (Wikimedia Commons), for assistants that write quizzes and lessons:
/// search by words, fetch one picture at a given width with what is needed to credit it.
/// Lernkicker fetches the pictures itself, so an assistant whose own address is throttled still gets them.
/// </summary>
public interface IPhotoArchive
{
    /// <summary>Pictures that match the words, best first. Fails with <see cref="ErrorCodes.PhotoUnreachable"/> or <see cref="ErrorCodes.PhotoRateLimited"/>.</summary>
    Task<Result<IReadOnlyList<PhotoInfo>>> SearchAsync(string query, int limit, bool photosOnly, CancellationToken cancellationToken = default);

    /// <summary>
    /// The picture as PNG, JPEG, GIF or WebP, scaled to at most <paramref name="width"/> pixels (one of
    /// <see cref="PhotoWidths.Standard"/>); drawings (SVG) and other formats come rendered.
    /// Fails with <see cref="ErrorCodes.PhotoNotFound"/>, <see cref="ErrorCodes.PhotoUnreachable"/> or <see cref="ErrorCodes.PhotoRateLimited"/>.
    /// </summary>
    Task<Result<PhotoDownload>> GetAsync(string title, int width, CancellationToken cancellationToken = default);
}

/// <summary>
/// One picture of the archive. <c>Title</c> is its name there (<c>File:…</c>), <c>Author</c> and
/// <c>License</c> as plain text (e.g. "CC BY-SA 4.0"); <c>Width</c>, <c>Height</c> and <c>Bytes</c> describe the original.
/// </summary>
public sealed record PhotoInfo(
    string Title,
    string PageUrl,
    string? Description,
    string? Author,
    string License,
    string? LicenseUrl,
    bool AttributionRequired,
    string MimeType,
    int Width,
    int Height,
    long Bytes);

/// <summary>A fetched picture: its bytes in <c>ContentType</c> at <c>Width</c> × <c>Height</c>.</summary>
public sealed record PhotoDownload(PhotoInfo Info, byte[] Bytes, string ContentType, int Width, int Height);

/// <summary>
/// The widths Wikimedia renders and caches for everyone; other widths are slow or refused. A requested width is
/// rounded down to one of them.
/// </summary>
public static class PhotoWidths
{
    public static readonly int[] Standard = [120, 250, 330, 500, 960, 1280, 1920];

    public const int Default = 1280;

    public const int Preview = 250;

    public static int Snap(int width) => Standard.LastOrDefault(w => w <= width, Standard[0]);

    /// <summary>The next smaller standard width, or null below the smallest.</summary>
    public static int? Smaller(int width) => Standard.Where(w => w < width).Cast<int?>().LastOrDefault();
}
