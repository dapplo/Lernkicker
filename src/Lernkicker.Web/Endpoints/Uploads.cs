using System.IO.Compression;
using System.Text;
using System.Text.Json;
using Lernkicker.Application;
using Lernkicker.Application.UseCases;
using Lernkicker.Contracts;
using Lernkicker.Domain.Media;

namespace Lernkicker.Web.Endpoints;

/// <summary>A quiz or lesson upload: the JSON file and the pictures it names.</summary>
public sealed record Upload(string Json, IReadOnlyList<UploadedFile> Files);

/// <summary>
/// Reads a quiz or lesson upload in any of the three forms the API takes: the raw JSON as the body, a zip (as the
/// body or as the only file of a form), or a multipart form with the JSON file and its pictures.
/// </summary>
public static class Uploads
{
    private const string ZipType = "application/zip";

    /// <summary>The upload, or the error code to answer with.</summary>
    public static async Task<(Upload? Upload, int Status, string? Code)> ReadAsync(HttpRequest request, int maxJsonBytes, string tooLargeCode)
    {
        if (request.ContentLength > ApiLimits.UploadMaxBytes)
        {
            return (null, StatusCodes.Status413PayloadTooLarge, ErrorCodes.UploadTooLarge);
        }

        if (request.HasFormContentType)
        {
            var form = await request.ReadFormAsync();
            if (form.Files is [var only] && IsZip(only.FileName, only.ContentType))
            {
                await using var stream = only.OpenReadStream();
                return await FromZipAsync(stream, maxJsonBytes, tooLargeCode);
            }

            return await FromFilesAsync(form.Files, maxJsonBytes, tooLargeCode);
        }

        if (request.ContentType is { } type && IsZip("", type))
        {
            using var buffer = new MemoryStream();
            if (!await CopyAsync(request.Body, buffer, ApiLimits.UploadMaxBytes))
            {
                return (null, StatusCodes.Status413PayloadTooLarge, ErrorCodes.UploadTooLarge);
            }

            buffer.Position = 0;
            return await FromZipAsync(buffer, maxJsonBytes, tooLargeCode);
        }

        var json = await RequestBody.ReadAsync(request, maxJsonBytes);
        return json is null ? (null, StatusCodes.Status413PayloadTooLarge, tooLargeCode) : (new Upload(json, []), 0, null);
    }

    private static async Task<(Upload?, int, string?)> FromFilesAsync(IFormFileCollection files, int maxJsonBytes, string tooLargeCode)
    {
        if (files.Count > ImageLimits.MaxFiles)
        {
            return (null, StatusCodes.Status400BadRequest, ErrorCodes.UploadTooManyFiles);
        }

        var all = new List<UploadedFile>();
        foreach (var file in files)
        {
            await using var stream = file.OpenReadStream();
            all.Add(new UploadedFile(file.FileName, await ReadAllAsync(stream)));
        }

        if (Document(all) is not { } document)
        {
            return (null, StatusCodes.Status400BadRequest, DocumentError(all));
        }

        if (document.Bytes.Length > maxJsonBytes)
        {
            return (null, StatusCodes.Status413PayloadTooLarge, tooLargeCode);
        }

        return (new Upload(Encoding.UTF8.GetString(document.Bytes), all.Where(f => f != document).ToList()), 0, null);
    }

    /// <summary>The zip holds one quiz or lesson JSON file; picture names are taken relative to its folder.</summary>
    private static async Task<(Upload?, int, string?)> FromZipAsync(Stream stream, int maxJsonBytes, string tooLargeCode)
    {
        try
        {
            await using var zip = new ZipArchive(stream, ZipArchiveMode.Read);
            var entries = zip.Entries.Where(e => !e.FullName.EndsWith('/') && !IsClutter(e.FullName)).ToList();
            if (entries.Count > ImageLimits.MaxFiles)
            {
                return (null, StatusCodes.Status400BadRequest, ErrorCodes.UploadTooManyFiles);
            }

            if (entries.Any(e => !IsSafePath(e.FullName)))
            {
                return (null, StatusCodes.Status400BadRequest, ErrorCodes.UploadInvalidZip);
            }

            // The declared sizes can lie; the copy stops at the limit whatever they say
            long total = 0;
            var all = new List<UploadedFile>();
            foreach (var entry in entries)
            {
                await using var content = await entry.OpenAsync();
                using var buffer = new MemoryStream();
                if (!await CopyAsync(content, buffer, ApiLimits.UploadMaxBytes - total))
                {
                    return (null, StatusCodes.Status413PayloadTooLarge, ErrorCodes.UploadTooLarge);
                }

                total += buffer.Length;
                all.Add(new UploadedFile(entry.FullName, buffer.ToArray()));
            }

            if (Document(all) is not { } document)
            {
                return (null, StatusCodes.Status400BadRequest, DocumentError(all));
            }

            if (document.Bytes.Length > maxJsonBytes)
            {
                return (null, StatusCodes.Status413PayloadTooLarge, tooLargeCode);
            }

            var folder = document.Name[..(document.Name.LastIndexOf('/') + 1)];
            var pictures = all.Where(f => f != document)
                .Select(f => f with { Name = f.Name.StartsWith(folder, StringComparison.Ordinal) ? f.Name[folder.Length..] : f.Name })
                .ToList();
            var json = Encoding.UTF8.GetString(document.Bytes);
            return (new Upload(json, pictures), 0, null);
        }
        catch (InvalidDataException)
        {
            return (null, StatusCodes.Status400BadRequest, ErrorCodes.UploadInvalidZip);
        }
    }

    private static bool IsZip(string fileName, string? contentType) =>
        fileName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)
        || contentType is ZipType or "application/x-zip-compressed" or "application/x-zip";

    private static bool IsJson(string name) => name.EndsWith(".json", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The quiz or lesson file among the uploaded ones: the only JSON file, or, when Lottie animations (also JSON)
    /// come along, the only JSON file with a "format" (quiz/v1, lesson/v1), which an animation never has.
    /// </summary>
    private static UploadedFile? Document(IReadOnlyList<UploadedFile> files)
    {
        var json = files.Where(f => IsJson(f.Name)).ToList();
        if (json.Count <= 1)
        {
            return json.SingleOrDefault();
        }

        var documents = json.Where(f => HasFormat(f.Bytes)).ToList();
        return documents.Count == 1 ? documents[0] : null;
    }

    /// <summary>Why <see cref="Document"/> found none: no JSON file with a "format", or several.</summary>
    private static string DocumentError(IReadOnlyList<UploadedFile> files) =>
        files.Count(f => IsJson(f.Name) && HasFormat(f.Bytes)) > 1 ? ErrorCodes.UploadSeveralDocuments : ErrorCodes.UploadNoDocument;

    private static bool HasFormat(byte[] bytes)
    {
        try
        {
            var reader = new Utf8JsonReader(bytes, new JsonReaderOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            if (!reader.Read() || reader.TokenType != JsonTokenType.StartObject)
            {
                return false;
            }

            // Only the top level counts: a "format" deeper down belongs to something else
            while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
            {
                if (reader.ValueTextEquals("format"))
                {
                    return true;
                }

                reader.Read();
                reader.Skip();
            }
        }
        catch (JsonException)
        {
            // A broken file is not the document
        }

        return false;
    }

    /// <summary>Files a Mac or Windows adds to zips on its own.</summary>
    private static bool IsClutter(string path) =>
        path.StartsWith("__MACOSX/", StringComparison.Ordinal) || path.Split('/')[^1] is ".DS_Store" or "Thumbs.db" or "desktop.ini";

    private static bool IsSafePath(string path) =>
        !path.StartsWith('/') && !path.Contains('\\') && !path.Contains(':') && path.Split('/').All(part => part is not ("" or "." or ".."));

    private static async Task<byte[]> ReadAllAsync(Stream stream)
    {
        using var buffer = new MemoryStream();
        await stream.CopyToAsync(buffer);
        return buffer.ToArray();
    }

    /// <summary>Copies at most <paramref name="maxBytes"/>; false when there was more.</summary>
    private static async Task<bool> CopyAsync(Stream from, Stream to, long maxBytes)
    {
        var block = new byte[81920];
        long copied = 0;
        int read;
        while ((read = await from.ReadAsync(block)) > 0)
        {
            copied += read;
            if (copied > maxBytes)
            {
                return false;
            }

            await to.WriteAsync(block.AsMemory(0, read));
        }

        return true;
    }

    /// <summary>The quiz or lesson file with its pictures as a zip, in the layout an upload takes.</summary>
    public static IResult Zip(DocumentPackage package)
    {
        using var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            Add(zip, $"{package.Id}.json", Encoding.UTF8.GetBytes(package.Json));
            foreach (var file in package.Files)
            {
                Add(zip, file.Name, file.Bytes);
            }
        }

        return Results.File(buffer.ToArray(), ZipType, $"{package.Id}.zip");
    }

    private static void Add(ZipArchive zip, string name, byte[] bytes)
    {
        using var entry = zip.CreateEntry(name, CompressionLevel.Optimal).Open();
        entry.Write(bytes);
    }
}
