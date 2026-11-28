using System.Net;
using System.Text;
using Lernkicker.Application;
using Lernkicker.Application.Ports;
using Lernkicker.Application.UseCases;

namespace Lernkicker.Commons.Tests;

/// <summary>The Wikimedia Commons adapter against a fake Commons: parsing, scaling, waiting when asked, and the cache.</summary>
public sealed class CommonsArchiveTests : IDisposable
{
    private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3, 4];
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 9, 9];

    private readonly string _folder = Path.Combine(Path.GetTempPath(), "lernkicker-commons-tests", Guid.NewGuid().ToString("N"));
    private readonly FakeCommons _commons = new();
    private readonly List<TimeSpan> _waits = [];

    [Fact]
    public async Task Search_returns_hits_in_order_with_plain_text_author_and_licence()
    {
        _commons.Api = _ => Answer(
            """
            {"query":{"pages":[
              {"index":2,"title":"File:Rye.jpg","imageinfo":[{"url":"https://upload.wikimedia.org/a/Rye.jpg","descriptionurl":"https://commons.wikimedia.org/wiki/File:Rye.jpg","width":800,"height":600,"size":1234,"mime":"image/jpeg",
                "extmetadata":{"LicenseShortName":{"value":"CC0"},"AttributionRequired":{"value":"false"}}}]},
              {"index":1,"title":"File:Wheat close-up.JPG","imageinfo":[{"url":"https://upload.wikimedia.org/b/Wheat.JPG","descriptionurl":"https://commons.wikimedia.org/wiki/File:Wheat_close-up.JPG","width":4000,"height":3000,"size":5000000,"mime":"image/jpeg",
                "extmetadata":{"Artist":{"value":"<a href=\"//commons.wikimedia.org/wiki/User:Hans\">Hans M&uuml;ller</a>"},"LicenseShortName":{"value":"CC BY-SA 4.0"},"LicenseUrl":{"value":"https://creativecommons.org/licenses/by-sa/4.0"},"ImageDescription":{"value":"<span>Ears of <b>wheat</b></span>"}}}]}
            ]}}
            """);
        using var archive = Archive();

        var hits = (await archive.SearchAsync("wheat", 10, photosOnly: true)).Value;

        Assert.Equal(["File:Wheat close-up.JPG", "File:Rye.jpg"], hits.Select(h => h.Title));
        var wheat = hits[0];
        Assert.Equal("Hans Müller", wheat.Author);
        Assert.Equal("CC BY-SA 4.0", wheat.License);
        Assert.Equal("Ears of wheat", wheat.Description);
        Assert.True(wheat.AttributionRequired);
        Assert.False(hits[1].AttributionRequired);
        Assert.Equal(4000, wheat.Width);

        var request = Assert.Single(_commons.Requests);
        Assert.Contains("gsrsearch=wheat%20filetype%3Abitmap", request.Query);
        Assert.Equal(CommonsArchive.UserAgent, _commons.UserAgent);

        // The same search again comes from memory
        await archive.SearchAsync("wheat", 10, photosOnly: true);
        Assert.Single(_commons.Requests);
    }

    [Fact]
    public async Task A_large_photo_comes_as_thumbnail_and_then_from_the_cache()
    {
        _commons.Api = _ => Answer(Page("File:Wheat.jpg", "image/jpeg", 4000, 3000, thumb: "https://upload.wikimedia.org/thumb/Wheat.jpg/1280px-Wheat.jpg"));
        _commons.Files["/thumb/Wheat.jpg/1280px-Wheat.jpg"] = Jpeg;
        using (var archive = Archive())
        {
            var photo = (await archive.GetAsync("File:Wheat.jpg", 1280)).Value;
            Assert.Equal(Jpeg, photo.Bytes);
            Assert.Equal("image/jpeg", photo.ContentType);
            Assert.Equal((1280, 960), (photo.Width, photo.Height));
            Assert.Contains("iiurlwidth=1280", _commons.Requests[0].Query);
        }

        // A new start still has it on disk: Commons is not asked again
        var before = _commons.Requests.Count;
        using (var archive = Archive())
        {
            var photo = (await archive.GetAsync("File:Wheat.jpg", 1280)).Value;
            Assert.Equal(Jpeg, photo.Bytes);
            Assert.Equal("CC BY-SA 4.0", photo.Info.License);
        }

        Assert.Equal(before, _commons.Requests.Count);
    }

    [Fact]
    public async Task A_small_photo_comes_as_it_is_and_a_drawing_as_rendered_png()
    {
        _commons.Api = query => query.Contains("Small")
            ? Answer(Page("File:Small.jpg", "image/jpeg", 300, 200, thumb: "https://upload.wikimedia.org/thumb/never.jpg"))
            : Answer(Page("File:Map.svg", "image/svg+xml", 512, 512, thumb: "https://upload.wikimedia.org/thumb/Map.svg/500px-Map.svg.png"));
        _commons.Files["/original/File:Small.jpg"] = Jpeg;
        _commons.Files["/thumb/Map.svg/500px-Map.svg.png"] = Png;
        using var archive = Archive();

        Assert.Equal(Jpeg, (await archive.GetAsync("File:Small.jpg", 1280)).Value.Bytes);
        var map = (await archive.GetAsync("File:Map.svg", 500)).Value;
        Assert.Equal("image/png", map.ContentType);
    }

    [Fact]
    public async Task Waits_as_asked_when_throttled_and_gives_up_after_a_few_tries()
    {
        var calls = 0;
        _commons.Api = _ => ++calls < 3
            ? new HttpResponseMessage(HttpStatusCode.TooManyRequests) { Headers = { RetryAfter = new(TimeSpan.FromSeconds(7)) } }
            : Answer("""{"query":{"pages":[]}}""");
        using var archive = Archive();

        Assert.Empty((await archive.SearchAsync("rye", 5, false)).Value);
        Assert.Equal([TimeSpan.FromSeconds(7), TimeSpan.FromSeconds(7)], _waits);

        _commons.Api = _ => new HttpResponseMessage(HttpStatusCode.TooManyRequests);
        Assert.Equal(ErrorCodes.PhotoRateLimited, (await archive.SearchAsync("oats", 5, false)).Error!.Code);
    }

    [Fact]
    public async Task Missing_files_and_foreign_addresses_fail()
    {
        _commons.Api = query => query.Contains("Nope")
            ? Answer("""{"query":{"pages":[{"title":"File:Nope.jpg","missing":true}]}}""")
            : Answer(Page("File:Evil.jpg", "image/jpeg", 4000, 3000, thumb: "https://evil.example.org/x.jpg"));
        using var archive = Archive();

        Assert.Equal(ErrorCodes.PhotoNotFound, (await archive.GetAsync("File:Nope.jpg", 500)).Error!.Code);
        Assert.Equal(ErrorCodes.PhotoUnreachable, (await archive.GetAsync("File:Evil.jpg", 500)).Error!.Code);
        Assert.DoesNotContain(_commons.Requests, r => r.Host == "evil.example.org");
    }

    [Fact]
    public async Task Use_case_shrinks_a_picture_that_is_too_large_for_an_upload()
    {
        var big = new byte[Domain.Media.ImageLimits.MaxBytes + 1];
        Jpeg.CopyTo(big, 0);
        _commons.Api = query => Answer(Page("File:Huge.jpg", "image/jpeg", 8000, 6000, thumb: $"https://upload.wikimedia.org/thumb/{Width(query)}.jpg"));
        _commons.Files["/thumb/1920.jpg"] = big;
        _commons.Files["/thumb/1280.jpg"] = Jpeg;
        using var archive = Archive();

        var photo = (await new PhotoUseCases(archive).GetAsync("Huge.jpg", 3000)).Value;

        Assert.Equal(Jpeg, photo.Bytes);
        Assert.Equal(["1920", "1280"], _commons.Requests.Where(r => r.Host == "commons.wikimedia.org").Select(r => Width(r.Query)));
    }

    [Theory]
    [InlineData("File:Wheat close-up.JPG", "File:Wheat close-up.JPG")]
    [InlineData("wheat_close-up.JPG", "File:Wheat close-up.JPG")]
    [InlineData("Datei:Roggen.jpg", "File:Roggen.jpg")]
    [InlineData("https://commons.wikimedia.org/wiki/File:Wheat_close-up.JPG", "File:Wheat close-up.JPG")]
    [InlineData("https://commons.wikimedia.org/wiki/File:K%C3%B6rner.jpg", "File:Körner.jpg")]
    [InlineData("", null)]
    [InlineData("a|b", null)]
    [InlineData("https://example.org/x.jpg", null)]
    public void Titles_are_normalised(string text, string? title) =>
        Assert.Equal(title, PhotoUseCases.Title(text));

    [Fact]
    public void Credit_line_follows_the_quiz_language()
    {
        var info = new PhotoInfo("File:X.jpg", "", null, "Hans Müller", "CC BY-SA 4.0", null, true, "image/jpeg", 1, 1, 1);
        Assert.Equal("Foto: Hans Müller, Wikimedia Commons, CC BY-SA 4.0", PhotoUseCases.Credit(info, "de"));
        Assert.Equal("Photo: Hans Müller, Wikimedia Commons, CC BY-SA 4.0, edited", PhotoUseCases.Credit(info, "en", edited: true));
        Assert.Equal("Foto: Wikimedia Commons, CC0, bearbeitet", PhotoUseCases.Credit(info with { Author = null, License = "CC0" }, "de", edited: true));
    }

    [Theory]
    [InlineData(5000, 1920)]
    [InlineData(1280, 1280)]
    [InlineData(1000, 960)]
    [InlineData(10, 120)]
    public void Widths_snap_to_the_standard_ones(int asked, int used) =>
        Assert.Equal(used, PhotoWidths.Snap(asked));

    public void Dispose()
    {
        try
        {
            Directory.Delete(_folder, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    private CommonsArchive Archive() =>
        new(new PhotoCache(_folder, 10 * 1024 * 1024, TimeProvider.System), TimeProvider.System, _commons, (wait, _) =>
        {
            _waits.Add(wait);
            return Task.CompletedTask;
        });

    private static string Width(string query) =>
        query.Split('&').First(p => p.StartsWith("iiurlwidth=", StringComparison.Ordinal))["iiurlwidth=".Length..];

    private static string Page(string title, string mime, int width, int height, string thumb)
    {
        var name = Uri.EscapeDataString(title);
        return """
            {"query":{"pages":[{"title":"TITLE","imageinfo":[{"url":"https://upload.wikimedia.org/original/NAME","descriptionurl":"https://commons.wikimedia.org/wiki/NAME",
              "width":WIDTH,"height":HEIGHT,"size":99,"mime":"MIME","thumburl":"THUMB","thumbwidth":1280,"thumbheight":960,
              "extmetadata":{"LicenseShortName":{"value":"CC BY-SA 4.0"}}}]}]}}
            """.Replace("TITLE", title).Replace("NAME", name).Replace("WIDTH", width.ToString()).Replace("HEIGHT", height.ToString()).Replace("MIME", mime).Replace("THUMB", thumb);
    }

    private static HttpResponseMessage Answer(string json) =>
        new(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    /// <summary>Commons' API (answers from <see cref="Api"/>) and its file server (from <see cref="Files"/>).</summary>
    private sealed class FakeCommons : HttpMessageHandler
    {
        public Func<string, HttpResponseMessage> Api { get; set; } = _ => new HttpResponseMessage(HttpStatusCode.NotFound);
        public Dictionary<string, byte[]> Files { get; } = [];
        public List<(string Host, string Query)> Requests { get; } = [];
        public string? UserAgent { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var url = request.RequestUri!;
            UserAgent = request.Headers.UserAgent.ToString();
            Requests.Add((url.Host, url.Query.TrimStart('?')));
            if (url.Host == "commons.wikimedia.org")
            {
                return Task.FromResult(Api(url.Query));
            }

            return Task.FromResult(Files.TryGetValue(Uri.UnescapeDataString(url.AbsolutePath), out var bytes)
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) }
                : new HttpResponseMessage(HttpStatusCode.NotFound));
        }
    }
}
