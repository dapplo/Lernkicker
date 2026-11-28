using System.ComponentModel;
using System.Text.Json;
using Lernkicker.Application.Ports;
using Lernkicker.Application.UseCases;
using Lernkicker.Domain.Media;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Lernkicker.Web.Mcp;

/// <summary>A picture on Wikimedia Commons, as the search finds it: the original's size and how to credit it.</summary>
public sealed record CommonsPhoto(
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

/// <summary>A fetched picture (its bytes come as image content): a file name to use as <c>src</c> and the ready <c>credit</c>.</summary>
public sealed record CommonsPhotoFile(
    string Title,
    string FileName,
    string ContentType,
    int Width,
    int Height,
    int Bytes,
    string Credit,
    string? Author,
    string License,
    string? LicenseUrl,
    string PageUrl);

/// <summary>
/// Pictures from Wikimedia Commons for quizzes and lessons. Lernkicker asks Commons itself, from its own internet
/// connection, and keeps what it fetched, so an assistant whose own address is throttled still gets pictures quickly.
/// Read-only: nothing of the family changes.
/// </summary>
[McpServerToolType]
public sealed class PhotoTools(PhotoUseCases photos)
{
    private const int MaxPreviews = 12;

    [McpServerTool(Name = "search_commons_photos", Title = "Search pictures on Wikimedia Commons", ReadOnly = true, Idempotent = true, OpenWorld = true)]
    [Description("Searches Wikimedia Commons for free pictures: title, description, author, licence and size of each, best match first. "
        + "English search words usually work best (e.g. \"wheat ear close-up\"). With previews, each hit also comes as a small picture (250 px) to look at.")]
    public async Task<CallToolResult> SearchCommonsPhotos(
        [Description("What to look for.")] string query,
        [Description("How many hits (1 to 30).")] int limit = 10,
        [Description("Only photos and other raster pictures (no SVG drawings, PDFs or videos).")] bool photosOnly = true,
        [Description("Also return a small preview of each hit (at most 12) as image content.")] bool previews = false,
        CancellationToken cancellationToken = default)
    {
        var found = (await photos.SearchAsync(query, limit, photosOnly, cancellationToken)).Value();
        var content = new List<ContentBlock>
        {
            new TextContentBlock { Text = JsonSerializer.Serialize(found.Select(ToDto).ToList(), McpSetup.ToolJson) },
        };
        if (previews)
        {
            foreach (var (photo, index) in found.Take(MaxPreviews).Select((p, i) => (p, i)))
            {
                var preview = await photos.GetAsync(photo.Title, PhotoWidths.Preview, cancellationToken);
                content.Add(new TextContentBlock { Text = $"{index + 1}. {photo.Title}" + (preview.IsSuccess ? "" : $" (no preview: {preview.Error!.Code})") });
                if (preview.IsSuccess)
                {
                    content.Add(ImageContentBlock.FromBytes(preview.Value.Bytes, preview.Value.ContentType));
                }
            }
        }

        return new CallToolResult { Content = content };
    }

    [McpServerTool(Name = "get_commons_photo", Title = "Fetch a picture from Wikimedia Commons", ReadOnly = true, Idempotent = true, OpenWorld = true)]
    [Description("Fetches one picture from Wikimedia Commons, scaled to a standard width (120, 250, 330, 500, 960, 1280 or 1920 px; SVG drawings come as PNG), "
        + "small enough to upload (at most 2 MB). Returns its details with a ready credit line for the picture's \"credit\", then the picture itself as image content (base64). "
        + "To use it unchanged, upload_quiz and upload_lesson also take { \"name\": \"<src>\", \"commons\": \"<title>\" } instead of base64.")]
    public async Task<CallToolResult> GetCommonsPhoto(
        [Description("The file's name on Commons (\"File:Wheat close-up.JPG\", without \"File:\" works too) or the link to its page.")] string title,
        [Description("Largest width in pixels; rounded down to a standard width.")] int width = PhotoWidths.Default,
        [Description("Language of the credit line, the quiz's language (de: \"Foto: …\", otherwise \"Photo: …\").")] string language = "de",
        [Description("The credit line says the picture was changed (arrows, labels, crop): \"bearbeitet\" / \"edited\".")] bool edited = false,
        CancellationToken cancellationToken = default)
    {
        var photo = (await photos.GetAsync(title, width, cancellationToken)).Value();
        var file = new CommonsPhotoFile(
            photo.Info.Title,
            FileName(photo.Info.Title, photo.ContentType),
            photo.ContentType,
            photo.Width,
            photo.Height,
            photo.Bytes.Length,
            PhotoUseCases.Credit(photo.Info, language, edited),
            photo.Info.Author,
            photo.Info.License,
            photo.Info.LicenseUrl,
            photo.Info.PageUrl);
        return new CallToolResult
        {
            Content =
            [
                new TextContentBlock { Text = JsonSerializer.Serialize(file, McpSetup.ToolJson) },
                ImageContentBlock.FromBytes(photo.Bytes, photo.ContentType),
            ],
        };
    }

    private static CommonsPhoto ToDto(PhotoInfo p) =>
        new(p.Title, p.PageUrl, p.Description, p.Author, p.License, p.LicenseUrl, p.AttributionRequired, p.MimeType, p.Width, p.Height, p.Bytes);

    /// <summary>A short, safe file name for the <c>src</c>: "File:Wheat close-up.JPG" becomes "wheat-close-up.jpg".</summary>
    public static string FileName(string title, string contentType)
    {
        var name = Path.GetFileNameWithoutExtension(title.StartsWith("File:", StringComparison.Ordinal) ? title[5..] : title).ToLowerInvariant();
        var safe = new string(name.Select(c => char.IsAsciiLetterOrDigit(c) ? c : '-').ToArray());
        while (safe.Contains("--", StringComparison.Ordinal))
        {
            safe = safe.Replace("--", "-", StringComparison.Ordinal);
        }

        safe = safe.Trim('-');
        if (safe.Length > 60)
        {
            safe = safe[..60].TrimEnd('-');
        }

        return (safe.Length == 0 ? "photo" : safe) + ImageFormats.Extension(contentType);
    }
}
