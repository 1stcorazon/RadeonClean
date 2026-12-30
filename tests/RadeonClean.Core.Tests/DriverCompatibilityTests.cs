using RadeonClean.Core.Catalog;
using RadeonClean.Core.Models;

namespace RadeonClean.Core.Tests;

public class DriverCompatibilityTests
{
    private static GpuDevice Gpu(string name) => new() { Name = name, VendorId = "1002" };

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
    public void PicksRx5000Rx6000BranchWhenSuchAGpuIsDetected()
    {
        var branch = DriverCompatibility.BranchForGpus([Gpu("AMD Radeon RX 6600"), Gpu("AMD Radeon(TM) Graphics")]);

        Assert.Equal(AmdDriverBranch.Rx5000Rx6000, branch);
    }

    [Theory]
    [InlineData("AMD Radeon RX 7700 XT")]
    [InlineData("AMD Radeon RX 9070 XT")]
    [InlineData("AMD Radeon(TM) Graphics")]
    public void UsesRx7000Rx9000BranchForOtherGpus(string gpuName)
    {
        var branch = DriverCompatibility.BranchForGpus([Gpu(gpuName)]);

        Assert.Equal(AmdDriverBranch.Rx7000Rx9000, branch);
    }

    [Fact]
    public void DefaultsToRx7000Rx9000BranchWhenNoGpuIsDetected()
    {
        Assert.Equal(AmdDriverBranch.Rx7000Rx9000, DriverCompatibility.BranchForGpus([]));
    }
}
