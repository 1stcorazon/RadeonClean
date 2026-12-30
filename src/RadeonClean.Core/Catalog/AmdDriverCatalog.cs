using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using RadeonClean.Core.Models;

namespace RadeonClean.Core.Catalog;

public sealed record AmdCatalogOptions
{
    /// <summary>AMD product page listing the current Adrenalin packages (RX 7000 / RX 9000 branch).</summary>
    public Uri LatestPageUrl { get; init; } = AmdDriverCatalog.DefaultLatestPageUrl;

    /// <summary>AMD product page listing previous Adrenalin packages (RX 7000 / RX 9000 branch).</summary>
    public Uri PreviousPageUrl { get; init; } = AmdDriverCatalog.DefaultPreviousPageUrl;

    /// <summary>AMD product page listing current packages for RX 5000 / RX 6000 cards.</summary>
    public Uri Rx5000Rx6000LatestPageUrl { get; init; } = AmdDriverCatalog.Rx5000Rx6000LatestPageUrl;

    /// <summary>AMD product page listing previous packages for RX 5000 / RX 6000 cards.</summary>
    public Uri Rx5000Rx6000PreviousPageUrl { get; init; } = AmdDriverCatalog.Rx5000Rx6000PreviousPageUrl;

    public bool IncludePreviousVersions { get; init; } = true;

    /// <summary>Maximum number of releases returned (newest first).</summary>
    public int MaxReleases { get; init; } = 30;
}

/// <summary>
/// Reads AMD's public product driver pages (current and previous versions) and returns the listed
/// Adrenalin packages. AMD publishes two packages with the same version: the RX 7600 pages list
/// the RX 7000 / RX 9000 package ("win11-b"), while the RX 6600 pages list the separate package
/// for RX 5000 / RX 6000 ("win11-a"). Callers pick the branch with <see cref="AmdDriverBranch"/>.
/// </summary>
public sealed class AmdDriverCatalog(HttpClient httpClient, AmdCatalogOptions? options = null) : IDriverCatalog
{
    public static readonly Uri DefaultLatestPageUrl = new(
        "https://www.amd.com/en/support/downloads/drivers.html/graphics/radeon-rx/radeon-rx-7000-series/amd-radeon-rx-7600.html");

    public static readonly Uri DefaultPreviousPageUrl = new(
        "https://www.amd.com/en/support/downloads/previous-drivers.html/graphics/radeon-rx/radeon-rx-7000-series/amd-radeon-rx-7600.html");

    public static readonly Uri Rx5000Rx6000LatestPageUrl = new(
        "https://www.amd.com/en/support/downloads/drivers.html/graphics/radeon-rx/radeon-rx-6000-series/amd-radeon-rx-6600.html");

    public static readonly Uri Rx5000Rx6000PreviousPageUrl = new(
        "https://www.amd.com/en/support/downloads/previous-drivers.html/graphics/radeon-rx/radeon-rx-6000-series/amd-radeon-rx-6600.html");

    private readonly HttpClient _http = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
    private readonly AmdCatalogOptions _options = options ?? new AmdCatalogOptions();

    public async Task<IReadOnlyList<DriverRelease>> GetReleasesAsync(
        AmdDriverBranch branch = AmdDriverBranch.Rx7000Rx9000,
        CancellationToken cancellationToken = default)
    {
        var preferWindows11 = !OperatingSystem.IsWindows() || Environment.OSVersion.Version.Build >= 22000;
        var latestPage = branch == AmdDriverBranch.Rx5000Rx6000 ? _options.Rx5000Rx6000LatestPageUrl : _options.LatestPageUrl;
        var previousPage = branch == AmdDriverBranch.Rx5000Rx6000 ? _options.Rx5000Rx6000PreviousPageUrl : _options.PreviousPageUrl;

        var latestHtml = await GetPageAsync(latestPage, cancellationToken).ConfigureAwait(false);
        var releases = new List<DriverRelease>(AmdDriverPageParser.Parse(latestHtml, preferWindows11));

        if (_options.IncludePreviousVersions)
        {
            try
            {
                var previousHtml = await GetPageAsync(previousPage, cancellationToken).ConfigureAwait(false);
                releases.AddRange(AmdDriverPageParser.Parse(previousHtml, preferWindows11));
            }
            catch (HttpRequestException)
            {
                // The current page is still useful when the previous-versions page is unavailable.
            }
            catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
            }
        }

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var unique = new List<DriverRelease>();
        foreach (var release in releases)
        {
            if (seen.Add(release.Id))
            {
                unique.Add(release);
            }
        }

        unique.Sort((left, right) =>
        {
            var byDate = (right.ReleaseDate ?? DateOnly.MinValue).CompareTo(left.ReleaseDate ?? DateOnly.MinValue);
            return byDate != 0 ? byDate : CompareVersionsDescending(left.Version, right.Version);
        });

        return unique.Take(Math.Max(1, _options.MaxReleases)).ToArray();
    }

    private async Task<string> GetPageAsync(Uri uri, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, uri);
        request.Headers.AcceptLanguage.ParseAdd("en-US,en;q=0.9");
        using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
    }

    private static int CompareVersionsDescending(string left, string right)
    {
        var leftParts = left.Split('.');
        var rightParts = right.Split('.');
        var count = Math.Max(leftParts.Length, rightParts.Length);
        for (var i = 0; i < count; i++)
        {
            var leftValue = i < leftParts.Length && int.TryParse(leftParts[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out var l) ? l : 0;
            var rightValue = i < rightParts.Length && int.TryParse(rightParts[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out var r) ? r : 0;
            if (leftValue != rightValue)
            {
                return rightValue.CompareTo(leftValue);
            }
        }

        return string.CompareOrdinal(right, left);
    }
}

/// <summary>Parses the driver cards out of an AMD product driver page.</summary>
public static partial class AmdDriverPageParser
{
    private static readonly string[] OtherOsMarkers =
    [
        "Windows 10 - 64-Bit Edition", "Windows 11 - 64-Bit Edition",
        "RHEL x86 64-Bit", "Ubuntu x86 64-Bit", "SLED/SLES", "Linux",
    ];

    public static IReadOnlyList<DriverRelease> Parse(string html, bool preferWindows11)
    {
        if (string.IsNullOrWhiteSpace(html))
        {
            return [];
        }

        var segment = ExtractOsSegment(html, preferWindows11);
        if (segment.Length == 0)
        {
            return [];
        }

        var releases = new List<DriverRelease>();
        foreach (Match article in ArticleRegex().Matches(segment))
        {
            var release = ParseArticle(article.Value, preferWindows11 ? "win11" : "win10");
            if (release is not null)
            {
                releases.Add(release);
            }
        }

        return releases;
    }

    private static string ExtractOsSegment(string html, bool preferWindows11)
    {
        var startMarker = preferWindows11 ? "Windows 11 - 64-Bit Edition" : "Windows 10 - 64-Bit Edition";
        var start = html.IndexOf(startMarker, StringComparison.OrdinalIgnoreCase);
        if (start < 0)
        {
            // Some pages only show the other Windows edition; fall back to it.
            startMarker = preferWindows11 ? "Windows 10 - 64-Bit Edition" : "Windows 11 - 64-Bit Edition";
            start = html.IndexOf(startMarker, StringComparison.OrdinalIgnoreCase);
            if (start < 0)
            {
                return string.Empty;
            }
        }

        var end = html.Length;
        foreach (var marker in OtherOsMarkers)
        {
            if (string.Equals(marker, startMarker, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var index = html.IndexOf(marker, start + startMarker.Length, StringComparison.OrdinalIgnoreCase);
            if (index >= 0 && index < end)
            {
                end = index;
            }
        }

        return html[start..end];
    }

    private static DriverRelease? ParseArticle(string article, string osToken)
    {
        var headingMatch = HeadingRegex().Match(article);
        if (!headingMatch.Success)
        {
            return null;
        }

        var heading = CleanText(headingMatch.Groups[1].Value);
        if (heading.Contains("Linux", StringComparison.OrdinalIgnoreCase) ||
            heading.Contains("Auto-Detect", StringComparison.OrdinalIgnoreCase) ||
            (!heading.Contains("Adrenalin", StringComparison.OrdinalIgnoreCase) &&
             !heading.Contains("Radeon Software", StringComparison.OrdinalIgnoreCase) &&
             !heading.Contains("AMD Software", StringComparison.OrdinalIgnoreCase)))
        {
            return null;
        }

        string? downloadUrl = null;
        foreach (Match link in LinkRegex().Matches(article))
        {
            var href = WebUtility.HtmlDecode(link.Groups[1].Value);
            if (href.StartsWith("https://drivers.amd.com/", StringComparison.OrdinalIgnoreCase) &&
                href.Contains("adrenalin", StringComparison.OrdinalIgnoreCase) &&
                href.Contains(osToken, StringComparison.OrdinalIgnoreCase) &&
                !href.Contains("minimalsetup", StringComparison.OrdinalIgnoreCase) &&
                href.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            {
                downloadUrl = href;
                break;
            }
        }

        if (downloadUrl is null)
        {
            return null;
        }

        var revision = CleanText(MatchGroup(article, RevisionRegex()));
        if (revision.Length == 0)
        {
            return null;
        }

        var versionMatch = VersionRegex().Match(revision);
        if (!versionMatch.Success)
        {
            versionMatch = UrlVersionRegex().Match(downloadUrl);
            if (!versionMatch.Success)
            {
                return null;
            }
        }

        var version = versionMatch.Groups[1].Value;
        var optional = revision.Contains("Optional", StringComparison.OrdinalIgnoreCase);
        var recommended = revision.Contains("Recommended", StringComparison.OrdinalIgnoreCase);
        var channel = optional ? DriverChannel.Optional : DriverChannel.Whql;

        DateOnly? releaseDate = null;
        var dateText = CleanText(MatchGroup(article, ReleaseDateRegex()));
        if (DateOnly.TryParseExact(dateText, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsedDate))
        {
            releaseDate = parsedDate;
        }
        else if (DateTime.TryParse(dateText, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsedDateTime))
        {
            releaseDate = DateOnly.FromDateTime(parsedDateTime);
        }

        var sizeBytes = ParseSize(MatchGroup(article, FileSizeRegex()));
        var releaseNotes = MatchGroup(article, ReleaseNotesRegex());
        Uri? releaseNotesUri = null;
        if (!string.IsNullOrWhiteSpace(releaseNotes))
        {
            releaseNotes = WebUtility.HtmlDecode(releaseNotes);
            if (releaseNotes.StartsWith('/'))
            {
                releaseNotes = "https://www.amd.com" + releaseNotes;
            }

            if (Uri.TryCreate(releaseNotes, UriKind.Absolute, out var notesUri))
            {
                releaseNotesUri = notesUri;
            }
        }

        var channelLabel = channel == DriverChannel.Optional ? "Optional" : "WHQL";
        return new DriverRelease
        {
            Id = $"adrenalin-{version}-{channel.ToString().ToLowerInvariant()}",
            Version = version,
            DisplayName = $"Adrenalin {version} {channelLabel}",
            Channel = channel,
            Recommended = recommended,
            ReleaseDate = releaseDate,
            SizeBytes = sizeBytes,
            DownloadUri = new Uri(downloadUrl),
            ReleaseNotesUri = releaseNotesUri,
        };
    }

    private static string MatchGroup(string input, Regex regex)
    {
        var match = regex.Match(input);
        return match.Success ? match.Groups[1].Value : string.Empty;
    }

    private static string CleanText(string html)
    {
        var text = TagRegex().Replace(html, " ");
        text = WebUtility.HtmlDecode(text);
        return WhitespaceRegex().Replace(text, " ").Trim();
    }

    private static long? ParseSize(string value)
    {
        var match = SizeRegex().Match(CleanText(value));
        if (!match.Success || !double.TryParse(match.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var amount))
        {
            return null;
        }

        var multiplier = match.Groups[2].Value.ToUpperInvariant() switch
        {
            "KB" => 1024d,
            "MB" => 1024d * 1024d,
            "GB" => 1024d * 1024d * 1024d,
            _ => 1d,
        };
        return (long)(amount * multiplier);
    }

    [GeneratedRegex(@"<article[^>]*driver-download-details[^>]*>(.*?)</article>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex ArticleRegex();

    [GeneratedRegex(@"<h4>(.*?)</h4>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex HeadingRegex();

    [GeneratedRegex(@"<a[^>]+href=""([^""]+)""", RegexOptions.IgnoreCase)]
    private static partial Regex LinkRegex();

    [GeneratedRegex(@"Revision\s+Number\s*</strong>\s*<p>(.*?)</p>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex RevisionRegex();

    [GeneratedRegex(@"Release\s+Date\s*</strong>\s*<p>(.*?)</p>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex ReleaseDateRegex();

    [GeneratedRegex(@"File\s+Size\s*</strong>\s*<p>(.*?)</p>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex FileSizeRegex();

    [GeneratedRegex(@"href=""([^""]*(?:RN-RAD-WIN|release-notes)[^""]*)""", RegexOptions.IgnoreCase)]
    private static partial Regex ReleaseNotesRegex();

    [GeneratedRegex(@"Adrenalin\s+(?:2020\s+Edition\s+)?(\d+(?:\.\d+)+)", RegexOptions.IgnoreCase)]
    private static partial Regex VersionRegex();

    [GeneratedRegex(@"adrenalin-edition-(\d+(?:\.\d+)+)-", RegexOptions.IgnoreCase)]
    private static partial Regex UrlVersionRegex();

    [GeneratedRegex(@"^\s*([0-9]+(?:\.[0-9]+)?)\s*(KB|MB|GB|B)\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex SizeRegex();

    [GeneratedRegex(@"<[^>]+>")]
    private static partial Regex TagRegex();

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespaceRegex();
}
