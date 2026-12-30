using RadeonClean.Core.Matching;

namespace RadeonClean.Core.Tests;

public class GlobPatternTests
{
    [Theory]
    [InlineData("Packages/Apps/AMD Link", "Packages/Apps/AMD Link/amdlink.exe", true)]
    [InlineData("Packages/Apps/AMD Link", "Packages/Apps/AMD Link", true)]
    [InlineData("Packages/Apps/AMD Link", "Packages/Apps/AMD Link/sub/data.bin", true)]
    [InlineData("Packages/Apps/AMD Link", "Packages/Apps/AMD Link2/amdlink.exe", false)]
    [InlineData("Packages/Apps/AMD Link", "packages/apps/amd link/AMDLINK.EXE", true)]
    [InlineData("Packages/Apps/AMD Link", "Packages/Apps/AMD Link/../../other.txt", false)]
    public void DirectoryRulesMatchThemselvesAndDescendants(string pattern, string path, bool expected)
    {
        Assert.Equal(expected, GlobPattern.Parse(pattern).Matches(path));
    }

    [Theory]
    [InlineData("Packages/Apps/*.dll", "Packages/Apps/foo.dll", true)]
    [InlineData("Packages/Apps/*.dll", "Packages/Apps/sub/foo.dll", false)]
    [InlineData("Packages/Apps/?", "Packages/Apps/a", true)]
    [InlineData("Packages/Apps/?.dll", "Packages/Apps/ab.dll", false)]
    [InlineData("Packages/Apps/**", "Packages/Apps/a/b/c.txt", true)]
    [InlineData("**/*.inf", "amd.inf", true)]
    [InlineData("**/*.inf", "Packages/Drivers/Display/amd.inf", true)]
    [InlineData("**/telemetry", "telemetry/t.exe", true)]
    [InlineData("**/telemetry", "Packages/telemetry/t.exe", true)]
    [InlineData("Packages/**/Report.exe", "Packages/Report.exe", true)]
    [InlineData("Packages/**/Report.exe", "Packages/A/B/Report.exe", true)]
    [InlineData("Packages/**/Report.exe", "Packages/A/B/Other.exe", false)]
    public void WildcardsAndRecursiveSegmentsMatch(string pattern, string path, bool expected)
    {
        Assert.Equal(expected, GlobPattern.Parse(pattern).Matches(path));
    }

    [Fact]
    public void BackslashesAndDuplicateSeparatorsAreNormalized()
    {
        var pattern = GlobPattern.Parse(@"Packages\Apps\AMD Link");
        Assert.True(pattern.Matches(@"Packages\\Apps\\AMD Link\\amdlink.exe"));
    }

    [Theory]
    [InlineData("a//b\\c", "a/b/c")]
    [InlineData("./a/b/", "a/b")]
    [InlineData("/a/b", "a/b")]
    public void NormalizeRelativePathCleansPaths(string input, string expected)
    {
        Assert.Equal(expected, GlobPattern.NormalizeRelativePath(input));
    }

    [Fact]
    public void SeparatorOnlyPatternIsRejected()
    {
        Assert.Throws<FormatException>(() => GlobPattern.Parse("/"));
    }
}
