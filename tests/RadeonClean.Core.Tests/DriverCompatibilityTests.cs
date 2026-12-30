using RadeonClean.Core.Catalog;
using RadeonClean.Core.Models;

namespace RadeonClean.Core.Tests;

public class DriverCompatibilityTests
{
    private static DriverRelease Release(string version, DriverChannel channel, bool recommended = false) => new()
    {
        Id = $"adrenalin-{version}-{channel.ToString().ToLowerInvariant()}",
        Version = version,
        DisplayName = $"Adrenalin {version} {(channel == DriverChannel.Optional ? "Optional" : "WHQL")}",
        Channel = channel,
        Recommended = recommended,
    };

    private static GpuDevice Gpu(string name) => new() { Name = name, VendorId = "1002" };

    // Newest first, mirroring the catalog order.
    private static readonly DriverRelease[] Releases =
    [
        Release("26.12.1", DriverChannel.Whql, recommended: true),
        Release("25.12.1", DriverChannel.Whql, recommended: true),
        Release("25.9.2", DriverChannel.Optional),
        Release("25.9.1", DriverChannel.Whql, recommended: true),
        Release("25.8.1", DriverChannel.Whql, recommended: true),
        Release("25.3.1", DriverChannel.Whql, recommended: true),
    ];

    [Theory]
    [InlineData("AMD Radeon RX 5700 XT", true)]
    [InlineData("AMD Radeon RX 5500M", true)]
    [InlineData("AMD Radeon RX 6600", true)]
    [InlineData("AMD Radeon RX 6800 XT", true)]
    [InlineData("AMD Radeon RX 7600", false)]
    [InlineData("AMD Radeon RX 7700 XT", false)]
    [InlineData("AMD Radeon RX 9070 XT", false)]
    [InlineData("AMD Radeon(TM) Graphics", false)]
    public void DetectsRx5000And6000SeriesNames(string name, bool expected)
    {
        Assert.Equal(expected, DriverCompatibility.IsRx5000Or6000(name));
    }

    [Fact]
    public void PicksNewestReleaseForModernGpus()
    {
        var best = DriverCompatibility.PickBestRelease(Releases, [Gpu("AMD Radeon RX 7700 XT")]);

        Assert.NotNull(best);
        Assert.Equal("26.12.1", best.Version);
    }

    [Fact]
    public void PicksNewestWhqlThatStillSupportsRx5000And6000()
    {
        var bestRx6600 = DriverCompatibility.PickBestRelease(Releases, [Gpu("AMD Radeon RX 6600")]);
        var bestRx5700 = DriverCompatibility.PickBestRelease(Releases, [Gpu("AMD Radeon RX 5700 XT")]);

        // 25.9.2 is an Optional release on AMD's page, so the newest WHQL channel release that
        // still includes RX 5000 / RX 6000 is 25.9.1.
        Assert.NotNull(bestRx6600);
        Assert.Equal("25.9.1", bestRx6600.Version);
        Assert.NotNull(bestRx5700);
        Assert.Equal("25.9.1", bestRx5700.Version);
    }

    [Fact]
    public void FallsBackToNewestWhenNoLegacyReleaseExists()
    {
        DriverRelease[] onlyNew = [Release("26.12.1", DriverChannel.Whql, recommended: true)];

        var best = DriverCompatibility.PickBestRelease(onlyNew, [Gpu("AMD Radeon RX 5700 XT")]);

        Assert.NotNull(best);
        Assert.Equal("26.12.1", best.Version);
    }

    [Theory]
    [InlineData("25.9.2", true)]
    [InlineData("25.8.1", true)]
    [InlineData("24.12.1", true)]
    [InlineData("25.10.2", false)]
    [InlineData("26.12.1", false)]
    [InlineData("", false)]
    public void VersionSupportBoundaryMatchesInfFindings(string version, bool expected)
    {
        Assert.Equal(expected, DriverCompatibility.SupportsRx5000And6000(version));
    }
}
