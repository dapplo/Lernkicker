using System.Text.Json;
using Lernkicker.Application;
using Lernkicker.Application.Ports;
using Lernkicker.Application.UseCases;
using Lernkicker.Contracts;
using ModelContextProtocol;

namespace Lernkicker.Web.Mcp;

/// <summary>
/// A picture that belongs to a quiz or lesson file: <c>Name</c> is the <c>src</c> the file uses, <c>Base64</c> its bytes.
/// In uploads, <c>Commons</c> (a Wikimedia Commons file name) with an optional <c>Width</c> can stand in for the bytes:
/// Lernkicker fetches the picture itself (see get_commons_photo).
/// </summary>
public sealed record PictureFile(string Name, string? Base64 = null, string? Commons = null, int? Width = null);

/// <summary>A quiz or lesson file with its pictures.</summary>
public sealed record DocumentFile(string Id, string Json, IReadOnlyList<PictureFile> Pictures);

/// <summary>Result of a check without storing: <c>Id</c> is the id the file would be stored under.</summary>
public sealed record ValidationResult(bool Valid, string Id);

/// <summary>
/// Turns use case results into tool results. A failure becomes a tool error carrying the stable error code and
/// the issues as JSON, like the HTTP API's error body, so the assistant can fix the file and try again.
/// </summary>
internal static class McpResults
{
    public const string PicturesDescription =
        "Pictures the file uses: name = the src in the file, base64 = the file's bytes (PNG, JPEG, GIF, WebP or SVG). " +
        "Instead of base64, commons = a Wikimedia Commons file name (\"File:…\") and optionally width (default 1280): Lernkicker fetches the picture itself.";

    public static T Value<T>(this Result<T> result) => result.IsSuccess ? result.Value : throw Failure(result.Error!);

    public static void Check(this Result result)
    {
        if (!result.IsSuccess)
        {
            throw Failure(result.Error!);
        }
    }

    public static McpException Failure(AppError error) =>
        new(JsonSerializer.Serialize(new ApiError(error.Code, error.Issues?.Select(i => new ApiIssue(i.Code, i.Path, i.Args)).ToList()), ApiJson.Options));

    public static McpException Failure(string code) => Failure(AppError.Invalid(code));

    /// <summary>The pictures of an upload; a name or content the server can't read, or a Commons picture it can't fetch, fails the call.</summary>
    public static async Task<IReadOnlyList<UploadedFile>> FilesAsync(IReadOnlyList<PictureFile>? pictures, PhotoUseCases photos, CancellationToken cancellationToken = default)
    {
        if (pictures is null)
        {
            return [];
        }

        if (pictures.Count > Domain.Media.ImageLimits.MaxFiles)
        {
            throw Failure(ErrorCodes.UploadTooManyFiles);
        }

        var files = new List<UploadedFile>();
        long total = 0;
        foreach (var picture in pictures)
        {
            byte[] bytes;
            if (picture.Base64 is null && picture.Commons is { } commons)
            {
                bytes = (await photos.GetAsync(commons, picture.Width ?? PhotoWidths.Default, cancellationToken)).Value().Bytes;
            }
            else
            {
                try
                {
                    bytes = Convert.FromBase64String(picture.Base64 ?? throw new FormatException());
                }
                catch (FormatException)
                {
                    throw Failure(ErrorCodes.UploadInvalidPicture);
                }
            }

            total += bytes.Length;
            if (total > ApiLimits.UploadMaxBytes)
            {
                throw Failure(new AppError(ErrorKind.TooLarge, ErrorCodes.UploadTooLarge));
            }

            files.Add(new UploadedFile(picture.Name, bytes));
        }

        return files;
    }

    public static DocumentFile ToFile(this DocumentPackage package, bool withPictures) =>
        new(package.Id, package.Json, withPictures ? package.Files.Select(f => new PictureFile(f.Name, Convert.ToBase64String(f.Bytes))).ToList() : []);
}
