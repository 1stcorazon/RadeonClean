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

    [Fact]
    public void MatchesRx5000Rx6000ByPciDeviceIdWhenNameIsGeneric()
    {
        // After DDU, Windows shows "Microsoft Basic Display Adapter"; the PCI hardware ID still
        // identifies the card (73DF is RX 6750 XT / 6700 XT, 747E is RX 7700 XT / 7800 XT).
        var rx6750 = new GpuDevice { Name = "Microsoft Basic Display Adapter", Vendor = "Microsoft", VendorId = "1414", DeviceId = "73DF" };
        var rx7700 = new GpuDevice { Name = "Microsoft Basic Display Adapter", Vendor = "Microsoft", VendorId = "1414", DeviceId = "747E" };

        Assert.True(DriverCompatibility.IsRx5000Or6000(rx6750));
        Assert.Equal(AmdDriverBranch.Rx5000Rx6000, DriverCompatibility.BranchForGpus([rx6750]));
        Assert.False(DriverCompatibility.IsRx5000Or6000(rx7700));
        Assert.Equal(AmdDriverBranch.Rx7000Rx9000, DriverCompatibility.BranchForGpus([rx7700]));
    }

    [Theory]
    [InlineData("731F", true)] // RX 5700 XT
    [InlineData("73BF", true)] // RX 6800 XT
    [InlineData("73DF", true)] // RX 6750 XT / 6700 XT
    [InlineData("73FF", true)] // RX 6600 / 6600 XT
    [InlineData("743F", true)] // RX 6500 XT
    [InlineData("744C", false)] // RX 7900 XTX
    [InlineData("747E", false)] // RX 7700 XT / 7800 XT
    [InlineData("7550", false)] // RX 9000 series
    public void ClassifiesRx5000Rx6000PciDeviceIds(string deviceId, bool expected)
    {
        Assert.Equal(expected, RadeonClean.Core.Platform.AmdPciIds.IsRx5000Or6000DeviceId(deviceId));
    }

    [Theory]
    [InlineData("AMD Radeon RX 7600", true)]
    [InlineData("AMD Radeon RX 7700 XT", true)]
    [InlineData("AMD Radeon RX 7900 XTX", true)]
    [InlineData("AMD Radeon RX 9070 XT", true)]
    [InlineData("AMD Radeon RX 6750 XT", false)]
    [InlineData("AMD Radeon RX 5700 XT", false)]
    [InlineData("AMD Radeon(TM) Graphics", false)]
    public void DetectsRx7000And9000SeriesNames(string name, bool expected)
    {
        Assert.Equal(expected, DriverCompatibility.IsRx7000Or9000(name));
    }

    [Theory]
    [InlineData("164E", AmdDriverBranch.Rx5000Rx6000)] // Raphael / DragonRange iGPU
    [InlineData("1681", AmdDriverBranch.Rx5000Rx6000)] // Rembrandt iGPU
    [InlineData("13C0", AmdDriverBranch.Rx5000Rx6000)] // Granite Ridge iGPU
    [InlineData("1506", AmdDriverBranch.Rx5000Rx6000)] // Mendocino iGPU
    [InlineData("15BF", AmdDriverBranch.Rx7000Rx9000)] // Phoenix iGPU
    [InlineData("150E", AmdDriverBranch.Rx7000Rx9000)] // Strix iGPU
    [InlineData("1114", AmdDriverBranch.Rx7000Rx9000)] // Krackan iGPU
    public void PicksBranchForIntegratedOnlySystems(string deviceId, AmdDriverBranch expected)
    {
        var gpu = new GpuDevice { Name = "AMD Radeon(TM) Graphics", VendorId = "1002", DeviceId = deviceId };

        Assert.Equal(expected, DriverCompatibility.BranchForGpus([gpu]));
    }

    [Fact]
    public void DiscreteCardWinsOverIntegratedGraphicsFromTheOtherBranch()
    {
        // RX 7700 XT (Navi 32, win11-b) next to a Raphael iGPU (win11-a).
        var rx7700 = new GpuDevice { Name = "AMD Radeon RX 7700 XT", VendorId = "1002", DeviceId = "747E" };
        var raphael = new GpuDevice { Name = "AMD Radeon(TM) Graphics", VendorId = "1002", DeviceId = "164E" };
        Assert.Equal(AmdDriverBranch.Rx7000Rx9000, DriverCompatibility.BranchForGpus([raphael, rx7700]));

        // RX 6750 XT (Navi 22, win11-a) next to a Phoenix iGPU (win11-b).
        var rx6750 = new GpuDevice { Name = "AMD Radeon RX 6750 XT", VendorId = "1002", DeviceId = "73DF" };
        var phoenix = new GpuDevice { Name = "AMD Radeon(TM) Graphics", VendorId = "1002", DeviceId = "15BF" };
        Assert.Equal(AmdDriverBranch.Rx5000Rx6000, DriverCompatibility.BranchForGpus([phoenix, rx6750]));
    }
}
