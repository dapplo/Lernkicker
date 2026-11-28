using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Lernkicker.Application.Ports;

namespace Lernkicker.Commons;

/// <summary>
/// Fetched pictures on disk (in the data folder, not in backups), so asking for the same picture again costs
/// Wikimedia nothing. Each entry is the picture's bytes and a JSON file with what is known about it (licence,
/// author, size). Entries older than <see cref="MaxAge"/> are fetched again; when the folder grows beyond its size
/// limit, the entries used longest ago go first.
/// </summary>
public sealed class PhotoCache
{
    public static readonly TimeSpan MaxAge = TimeSpan.FromDays(30);

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly string _folder;
    private readonly long _maxBytes;
    private readonly TimeProvider _time;
    private readonly Lock _lock = new();

    public PhotoCache(string folder, long maxBytes, TimeProvider time)
    {
        _folder = folder;
        _maxBytes = maxBytes;
        _time = time;
        Directory.CreateDirectory(folder);
    }

    public PhotoDownload? Find(string title, int width)
    {
        var (data, meta) = Paths(title, width);
        lock (_lock)
        {
            try
            {
                if (!File.Exists(data) || !File.Exists(meta))
                {
                    return null;
                }

                var entry = JsonSerializer.Deserialize<Entry>(File.ReadAllText(meta), Json);
                if (entry is null || _time.GetUtcNow() - entry.FetchedAt > MaxAge)
                {
                    return null;
                }

                var bytes = File.ReadAllBytes(data);
                // Marks the entry as used, for clearing out the oldest
                File.SetLastWriteTimeUtc(meta, _time.GetUtcNow().UtcDateTime);
                return new PhotoDownload(entry.Info, bytes, entry.ContentType, entry.Width, entry.Height);
            }
            catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
            {
                return null;
            }
        }
    }

    public void Store(string title, int width, PhotoDownload photo)
    {
        var (data, meta) = Paths(title, width);
        lock (_lock)
        {
            try
            {
                File.WriteAllBytes(data, photo.Bytes);
                var now = _time.GetUtcNow();
                File.WriteAllText(meta, JsonSerializer.Serialize(new Entry(photo.Info, photo.ContentType, photo.Width, photo.Height, now), Json));
                File.SetLastWriteTimeUtc(meta, now.UtcDateTime);
                Trim();
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // A cache that can't be written only makes the next request slower
            }
        }
    }

    /// <summary>Removes the entries used longest ago until the folder fits its limit.</summary>
    private void Trim()
    {
        var entries = new DirectoryInfo(_folder).EnumerateFiles("*.json")
            .Select(meta => (Meta: meta, Data: new FileInfo(Path.ChangeExtension(meta.FullName, ".bin"))))
            .ToList();
        var total = entries.Sum(e => e.Meta.Length + (e.Data.Exists ? e.Data.Length : 0));
        foreach (var (meta, data) in entries.OrderBy(e => e.Meta.LastWriteTimeUtc))
        {
            if (total <= _maxBytes)
            {
                break;
            }

            total -= meta.Length + (data.Exists ? data.Length : 0);
            meta.Delete();
            if (data.Exists)
            {
                data.Delete();
            }
        }
    }

    private (string Data, string Meta) Paths(string title, int width)
    {
        var name = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"{width}|{title}")));
        return (Path.Combine(_folder, name + ".bin"), Path.Combine(_folder, name + ".json"));
    }

    private sealed record Entry(PhotoInfo Info, string ContentType, int Width, int Height, DateTimeOffset FetchedAt);
}
