using System.Net;
using RadeonClean.Core.Catalog;
using RadeonClean.Core.Models;

namespace RadeonClean.Core.Tests;

public class AmdDriverCatalogTests
{
    private static string Article(string heading, string? revision, string? size, string? date, string link, string? notes = null)
    {
        var revisionHtml = revision is null ? string.Empty : $"<strong>Revision Number</strong><p>{revision}</p>";
        var sizeHtml = size is null ? string.Empty : $"<strong>File Size</strong><p>{size}</p>";
        var dateHtml = date is null ? string.Empty : $"<strong>Release Date</strong><p>\n\t{date}\n</p>";
        var notesHtml = notes is null ? string.Empty : $"<a class=\"driver-notes\" href=\"{notes}\">Release Notes</a>";
        return $"""
        <article class="container-fluid driver-download-details" style="background-color: rgb(241, 241, 242);">
          <div class="row">
            <div class="col-12"><h4>{heading}</h4></div>
            <div class="col-6 col-lg">{revisionHtml}</div>
            <div class="col-6 col-lg">{sizeHtml}</div>
            <div class="col-6 col-lg">{dateHtml}</div>
            <div class="col-6 col-lg"><div class="button"><a href="{link}" aria-label="Download" role="button"><span>Download</span></a></div></div>
            <div class="col-12">{notesHtml}</div>
          </div>
        </article>
        """;
    }

    private static string BuildPage()
    {
        var autoDetect = Article(
            "Auto-Detect and Install", "Auto-Detect", "46 MB", "2026-12-16",
            "https://drivers.amd.com/drivers/installer/26.20/whql/amd-software-adrenalin-edition-26.12.1-minimalsetup-261214_web.exe");
        var win11Whql = Article(
            "AMD Software: Adrenalin Edition", "Adrenalin 26.12.1 WHQL (Recommended)", "983 MB", "2026-12-16",
            "https://drivers.amd.com/drivers/whql-amd-software-adrenalin-edition-26.12.1-win11-b.exe",
            "/en/resources/support-articles/release-notes/RN-RAD-WIN-25-12-1.html");
        var win11Optional = Article(
            "AMD Software: Adrenalin Edition", "Adrenalin 26.11.1 (Optional)", "640 MB", "2026-11-20",
            "https://drivers.amd.com/drivers/amd-software-adrenalin-edition-26.11.1-win11-b.exe");
        var win10 = Article(
            "AMD Software: Adrenalin Edition", "Adrenalin 26.12.1 WHQL (Recommended)", "983 MB", "2026-12-16",
            "https://drivers.amd.com/drivers/whql-amd-software-adrenalin-edition-26.12.1-win10-b.exe");
        var linux = Article(
            "Radeon™ Software for Linux® version 23.20 for RHEL 8.8", null, null, null,
            "https://drivers.amd.com/drivers/amdgpu-install_6.0.rpm");
        return $"""
        <html><body>
        <h2>Windows 11 - 64-Bit Edition</h2>
        {autoDetect}
        {win11Whql}
        {win11Optional}
        <h2>Windows 10 - 64-Bit Edition</h2>
        {win10}
        <h2>RHEL x86 64-Bit</h2>
        {linux}
        </body></html>
        """;
    }

    [Fact]
    public void ParsesWindows11ArticlesAndSkipsAutoDetectAndOtherPlatforms()
    {
        var releases = AmdDriverPageParser.Parse(BuildPage(), preferWindows11: true);

        Assert.Equal(2, releases.Count);

        var first = releases[0];
        Assert.Equal("26.12.1", first.Version);
        Assert.Equal(DriverChannel.Whql, first.Channel);
        Assert.True(first.Recommended);
        Assert.Equal(new DateOnly(2026, 12, 16), first.ReleaseDate);
        Assert.Equal(983L * 1024 * 1024, first.SizeBytes);
        Assert.Equal("https://drivers.amd.com/drivers/whql-amd-software-adrenalin-edition-26.12.1-win11-b.exe", first.DownloadUri!.ToString());
        Assert.Equal("https://www.amd.com/en/resources/support-articles/release-notes/RN-RAD-WIN-25-12-1.html", first.ReleaseNotesUri!.ToString());
        Assert.Equal("adrenalin-26.12.1-whql", first.Id);

        var second = releases[1];
        Assert.Equal("26.11.1", second.Version);
        Assert.Equal(DriverChannel.Optional, second.Channel);
        Assert.False(second.Recommended);
        Assert.Null(second.ReleaseNotesUri);
    }

    [Fact]
    public void ParsesWindows10SectionSeparately()
    {
        var releases = AmdDriverPageParser.Parse(BuildPage(), preferWindows11: false);

        var release = Assert.Single(releases);
        Assert.EndsWith("win10-b.exe", release.DownloadUri!.ToString(), StringComparison.Ordinal);
        Assert.Equal("adrenalin-26.12.1-whql", release.Id);
    }

    [Fact]
    public void HandlesMissingSizeDateAndUnknownMarkup()
    {
        var html = "<h2>Windows 11 - 64-Bit Edition</h2>" + Article(
            "AMD Software: Adrenalin Edition", "Adrenalin 26.5.2 (WHQL Recommended)", null, null,
            "https://drivers.amd.com/drivers/whql-amd-software-adrenalin-edition-26.5.2-win11-b.exe");
        var release = Assert.Single(AmdDriverPageParser.Parse(html, true));
        Assert.Null(release.SizeBytes);
        Assert.Null(release.ReleaseDate);
        Assert.True(release.Recommended);

        Assert.Empty(AmdDriverPageParser.Parse("<html><body>nothing</body></html>", true));
        Assert.Empty(AmdDriverPageParser.Parse(string.Empty, true));
    }

    [Fact]
    public void UrlVersionIsUsedWhenRevisionIsUnusual()
    {
        var html = "<h2>Windows 11 - 64-Bit Edition</h2>" + Article(
            "AMD Software: Adrenalin Edition", "Adrenalin 2020 Edition 20.11.2 Recommended (WHQL)", "466 MB", "2020-11-18",
            "https://drivers.amd.com/drivers/whql-amd-software-adrenalin-edition-20.11.2-win11-b.exe");
        var release = Assert.Single(AmdDriverPageParser.Parse(html, true));
        Assert.Equal("20.11.2", release.Version);
        Assert.Equal(DriverChannel.Whql, release.Channel);
        Assert.True(release.Recommended);
    }

    private sealed class PageHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        public List<HttpRequestMessage> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            return Task.FromResult(responder(request));
        }
    }

    private static HttpResponseMessage Html(string content) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(content, System.Text.Encoding.UTF8, "text/html"),
    };

    [Fact]
    public async Task CatalogCombinesPagesDedupesAndOrdersNewestFirst()
    {
        var latest = "<h2>Windows 11 - 64-Bit Edition</h2>"
            + Article("AMD Software: Adrenalin Edition", "Adrenalin 26.12.1 WHQL (Recommended)", "983 MB", "2026-12-16",
                "https://drivers.amd.com/drivers/whql-amd-software-adrenalin-edition-26.12.1-win11-b.exe");
        var previous = "<h2>Windows 11 - 64-Bit Edition</h2>"
            + Article("AMD Software: Adrenalin Edition", "Adrenalin 26.11.2 WHQL (Recommended)", "887 MB", "2026-11-18",
                "https://drivers.amd.com/drivers/whql-amd-software-adrenalin-edition-26.11.2-win11-b.exe")
            + Article("AMD Software: Adrenalin Edition", "Adrenalin 26.12.1 WHQL (Recommended)", "983 MB", "2026-12-16",
                "https://drivers.amd.com/drivers/whql-amd-software-adrenalin-edition-26.12.1-win11-b.exe")
            + Article("AMD Software: Adrenalin Edition", "Adrenalin 26.9.1 (WHQL Optional)", "870 MB", "2026-09-10",
                "https://drivers.amd.com/drivers/amd-software-adrenalin-edition-26.9.1-win11-b.exe");
        var handler = new PageHandler(request => Html(request.RequestUri!.AbsoluteUri.Contains("previous-drivers") ? previous : latest));
        var catalog = new AmdDriverCatalog(new HttpClient(handler));

        var releases = await catalog.GetReleasesAsync();

        Assert.Equal(["26.12.1", "26.11.2", "26.9.1"], releases.Select(r => r.Version));
        Assert.Equal(DriverChannel.Optional, releases[2].Channel);
        Assert.Equal(2, handler.Requests.Count);
        Assert.All(handler.Requests, r => Assert.Contains("en-US", r.Headers.AcceptLanguage.ToString(), StringComparison.Ordinal));
    }

    [Fact]
    public async Task CatalogStillReturnsLatestWhenPreviousPageFails()
    {
        var latest = "<h2>Windows 11 - 64-Bit Edition</h2>"
            + Article("AMD Software: Adrenalin Edition", "Adrenalin 26.12.1 WHQL (Recommended)", "983 MB", "2026-12-16",
                "https://drivers.amd.com/drivers/whql-amd-software-adrenalin-edition-26.12.1-win11-b.exe");
        var handler = new PageHandler(request => request.RequestUri!.AbsoluteUri.Contains("previous-drivers")
            ? new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
            : Html(latest));
        var catalog = new AmdDriverCatalog(new HttpClient(handler));

        var releases = await catalog.GetReleasesAsync();

        Assert.Equal("26.12.1", Assert.Single(releases).Version);
    }

    [Fact]
    public async Task CatalogRespectsMaxReleases()
    {
        var latest = "<h2>Windows 11 - 64-Bit Edition</h2>"
            + Article("AMD Software: Adrenalin Edition", "Adrenalin 26.12.1 WHQL (Recommended)", "983 MB", "2026-12-16",
                "https://drivers.amd.com/drivers/whql-amd-software-adrenalin-edition-26.12.1-win11-b.exe");
        var previous = "<h2>Windows 11 - 64-Bit Edition</h2>"
            + Article("AMD Software: Adrenalin Edition", "Adrenalin 26.11.1 (Optional)", "640 MB", "2026-11-20",
                "https://drivers.amd.com/drivers/amd-software-adrenalin-edition-26.11.1-win11-b.exe");
        var handler = new PageHandler(request => Html(request.RequestUri!.AbsoluteUri.Contains("previous-drivers") ? previous : latest));
        var catalog = new AmdDriverCatalog(new HttpClient(handler), new AmdCatalogOptions { MaxReleases = 1 });

        var releases = await catalog.GetReleasesAsync();

        Assert.Equal("26.12.1", Assert.Single(releases).Version);
    }

    [Fact]
    public async Task CatalogUsesSeparateProductPagesForRx5000AndRx6000()
    {
        var rx7600 = "<h2>Windows 11 - 64-Bit Edition</h2>"
            + Article("AMD Software: Adrenalin Edition", "Adrenalin 26.12.1 WHQL (Recommended)", "983 MB", "2026-12-16",
                "https://drivers.amd.com/drivers/whql-amd-software-adrenalin-edition-26.12.1-win11-b.exe");
        var rx6600 = "<h2>Windows 11 - 64-Bit Edition</h2>"
            + Article("AMD Software: Adrenalin Edition", "Adrenalin 26.12.1 WHQL (Recommended)", "956 MB", "2026-12-16",
                "https://drivers.amd.com/drivers/whql-amd-software-adrenalin-edition-26.12.1-win11-a.exe");
        var handler = new PageHandler(request =>
        {
            var uri = request.RequestUri!.AbsoluteUri;
            if (uri.Contains("rx-6600"))
            {
                return Html(uri.Contains("previous-drivers") ? string.Empty : rx6600);
            }

            return Html(uri.Contains("previous-drivers") ? string.Empty : rx7600);
        });
        var options = new AmdCatalogOptions
        {
            LatestPageUrl = new Uri("https://www.amd.com/test/graphics/radeon-rx-7000-series/amd-radeon-rx-7600.html"),
            PreviousPageUrl = new Uri("https://www.amd.com/test/previous-drivers.html/graphics/radeon-rx-7000-series/amd-radeon-rx-7600.html"),
            Rx5000Rx6000LatestPageUrl = new Uri("https://www.amd.com/test/graphics/radeon-rx-6000-series/amd-radeon-rx-6600.html"),
            Rx5000Rx6000PreviousPageUrl = new Uri("https://www.amd.com/test/previous-drivers.html/graphics/radeon-rx-6000-series/amd-radeon-rx-6600.html"),
        };
        var catalog = new AmdDriverCatalog(new HttpClient(handler), options);

        var modern = await catalog.GetReleasesAsync();
        var rx5000Rx6000 = await catalog.GetReleasesAsync(AmdDriverBranch.Rx5000Rx6000);

        var modernRelease = Assert.Single(modern);
        var legacyRelease = Assert.Single(rx5000Rx6000);
        Assert.EndsWith("-win11-b.exe", modernRelease.DownloadUri!.ToString(), StringComparison.OrdinalIgnoreCase);
        Assert.Equal(983L * 1024 * 1024, modernRelease.SizeBytes);
        Assert.EndsWith("-win11-a.exe", legacyRelease.DownloadUri!.ToString(), StringComparison.OrdinalIgnoreCase);
        Assert.Equal(956L * 1024 * 1024, legacyRelease.SizeBytes);
        Assert.Contains(handler.Requests, r => r.RequestUri!.AbsoluteUri.Contains("rx-7600"));
        Assert.Contains(handler.Requests, r => r.RequestUri!.AbsoluteUri.Contains("rx-6600"));
        Assert.All(handler.Requests, r => Assert.Contains("en-US", r.Headers.AcceptLanguage.ToString(), StringComparison.Ordinal));
    }

    /// <summary>
    /// Optional live-shape test: set RADEONCLEAN_AMD_PAGES_DIR to a folder containing
    /// amd-current.html and amd-previous.html (saved from amd.com) to parse the real pages.
    /// </summary>
    [Fact]
    public void ParsesSavedRealAmdPagesWhenProvided()
    {
        var pagesDir = Environment.GetEnvironmentVariable("RADEONCLEAN_AMD_PAGES_DIR");
        if (string.IsNullOrWhiteSpace(pagesDir) || !Directory.Exists(pagesDir))
        {
            return;
        }

        var current = File.ReadAllText(Path.Combine(pagesDir, "amd-current.html"));
        var previous = File.ReadAllText(Path.Combine(pagesDir, "amd-previous.html"));
        var currentReleases = AmdDriverPageParser.Parse(current, preferWindows11: true);
        var previousReleases = AmdDriverPageParser.Parse(previous, preferWindows11: true);

        Assert.NotEmpty(currentReleases);
        Assert.True(previousReleases.Count >= 10, $"Expected at least 10 previous releases, got {previousReleases.Count}.");
        Assert.All(currentReleases.Concat(previousReleases), r =>
        {
            Assert.Matches(@"^\d+\.\d+(\.\d+)?$", r.Version);
            Assert.Contains("-win11-", r.DownloadUri!.ToString(), StringComparison.OrdinalIgnoreCase);
        });
        Assert.Contains(currentReleases, r => r.Channel == DriverChannel.Whql && r.SizeBytes > 0 && r.ReleaseDate is not null);

        // Real catalog shape for the RX 7000 / RX 9000 branch (RX 7600 pages): the newest 30
        // releases span 25.3.1 through 26.12.1 and point at the "win11-b" package.
        var releases = currentReleases.Concat(previousReleases)
            .GroupBy(r => r.Id, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.First())
            .OrderByDescending(r => r.ReleaseDate ?? DateOnly.MinValue)
            .ThenByDescending(r => Version.TryParse(r.Version, out var parsed) ? parsed : new Version(0, 0))
            .Take(30)
            .ToArray();
        Assert.Equal(30, releases.Length);
        Assert.Equal("26.12.1", releases[0].Version);
        Assert.Equal("25.3.1", releases[^1].Version);
        Assert.EndsWith("-win11-b.exe", releases[0].DownloadUri!.ToString(), StringComparison.OrdinalIgnoreCase);
        Assert.Equal(983L * 1024 * 1024, releases[0].SizeBytes);

        // Optional RX 5000 / RX 6000 branch pages (saved from the RX 6600 page): same versions,
        // separate "win11-a" package (956 MB for 26.12.1).
        var rx6000CurrentPath = Path.Combine(pagesDir, "rx6600-current.html");
        var rx6000PreviousPath = Path.Combine(pagesDir, "rx6600-previous.html");
        if (File.Exists(rx6000CurrentPath) && File.Exists(rx6000PreviousPath))
        {
            var rx6000Current = AmdDriverPageParser.Parse(File.ReadAllText(rx6000CurrentPath), preferWindows11: true);
            var rx6000Previous = AmdDriverPageParser.Parse(File.ReadAllText(rx6000PreviousPath), preferWindows11: true);
            var rx6000Releases = rx6000Current.Concat(rx6000Previous)
                .GroupBy(r => r.Id, StringComparer.OrdinalIgnoreCase)
                .Select(g => g.First())
                .OrderByDescending(r => r.ReleaseDate ?? DateOnly.MinValue)
                .ThenByDescending(r => Version.TryParse(r.Version, out var parsed) ? parsed : new Version(0, 0))
                .Take(30)
                .ToArray();
            Assert.Equal(30, rx6000Releases.Length);
            Assert.Equal("26.12.1", rx6000Releases[0].Version);
            Assert.True(rx6000Releases[0].Recommended);
            Assert.EndsWith("-win11-a.exe", rx6000Releases[0].DownloadUri!.ToString(), StringComparison.OrdinalIgnoreCase);
            Assert.Equal(956L * 1024 * 1024, rx6000Releases[0].SizeBytes);
            Assert.Contains(rx6000Releases, r => r.Version == "26.11.2" && r.DownloadUri!.AbsoluteUri.EndsWith("-win11-a.exe", StringComparison.OrdinalIgnoreCase));
        }
    }
}
