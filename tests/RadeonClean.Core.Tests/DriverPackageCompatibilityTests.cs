using RadeonClean.Core.Catalog;
using RadeonClean.Core.Models;

namespace RadeonClean.Core.Tests;

public class DriverPackageCompatibilityTests
{
    private static GpuDevice Rx6750Xti() => new()
    {
        Name = "AMD Radeon RX 6750 XT",
        Vendor = "Advanced Micro Devices, Inc.",
        VendorId = "1002",
        DeviceId = "73df",
    };

    private static GpuDevice Rx7700Xti() => new()
    {
        Name = "AMD Radeon RX 7700 XT",
        Vendor = "Advanced Micro Devices, Inc.",
        VendorId = "1002",
        DeviceId = "747e",
    };

    private static GpuDevice RaphaelIgpu() => new()
    {
        Name = "AMD Radeon(TM) Graphics",
        Vendor = "Advanced Micro Devices, Inc.",
        VendorId = "1002",
        DeviceId = "164e",
    };

    private static GpuDevice PhoenixIgpu() => new()
    {
        Name = "AMD Radeon(TM) Graphics",
        Vendor = "Advanced Micro Devices, Inc.",
        VendorId = "1002",
        DeviceId = "15bf",
    };

    private static TempDir CreateSyntheticPackage(params string[] deviceIds)
    {
        var temp = new TempDir();
        var displayDir = Path.Combine(temp.Path, "Packages", "Drivers", "Display", "WT6A_INF");
        Directory.CreateDirectory(displayDir);
        var manufacturerLines = string.Join(
            Environment.NewLine,
            deviceIds.Select((id, index) =>
                $"\"%AMD{id}.{index + 1}%\" = ati2mtag_Navi, PCI\\VEN_1002&DEV_{id}&SUBSYS_00001002&REV_C1"));
        File.WriteAllText(
            Path.Combine(displayDir, "u0000001.inf"),
            "[Manufacturer]" + Environment.NewLine
            + "%AMD% = ATI.Mfg, NTamd64" + Environment.NewLine
            + Environment.NewLine
            + "[ATI.Mfg.NTamd64]" + Environment.NewLine
            + manufacturerLines + Environment.NewLine
            + "ExcludeId_Test = PCI\\VEN_1002&DEV_9999" + Environment.NewLine);
        return temp;
    }

    [Fact]
    public void ReadsDisplayInfDeviceIdsAndIgnoresExcludedIds()
    {
        using var package = CreateSyntheticPackage("73DF", "747E", "73DF");

        var ids = DriverPackageCompatibility.ReadDisplayInfDeviceIds(package.Path);

        Assert.Equal(2, ids.Count);
        Assert.Contains("73DF", ids);
        Assert.Contains("747E", ids);
        Assert.DoesNotContain("9999", ids);
    }

    [Fact]
    public void RejectsWin11bPackageForRx6750XtWithError182Explanation()
    {
        using var win11a = CreateSyntheticPackage("73DF", "164E");
        using var win11b = CreateSyntheticPackage("747E", "15BF");
        var rx6750 = Rx6750Xti();

        Assert.Null(DriverPackageCompatibility.ValidateForGpus(win11a.Path, [rx6750]));

        var error = DriverPackageCompatibility.ValidateForGpus(win11b.Path, [rx6750]);
        Assert.NotNull(error);
        Assert.Contains("RX 6750 XT", error);
        Assert.Contains("73DF", error);
        Assert.Contains("Error 182", error);
        Assert.Contains("RX 7000 / RX 9000 win11-b", error);
        Assert.Contains("RX 5000 / RX 6000 win11-a branch", error);
    }

    [Fact]
    public void DiscreteCardDecidesCompatibilityWhenAnIntegratedGpuIsAlsoPresent()
    {
        using var win11a = CreateSyntheticPackage("73DF", "164E");
        using var win11b = CreateSyntheticPackage("747E", "15BF");

        // RX 7700 XT (win11-b) plus Raphael iGPU (win11-a): the package for the discrete card wins.
        Assert.Null(DriverPackageCompatibility.ValidateForGpus(win11b.Path, [RaphaelIgpu(), Rx7700Xti()]));
        Assert.NotNull(DriverPackageCompatibility.ValidateForGpus(win11a.Path, [RaphaelIgpu(), Rx7700Xti()]));

        // RX 6750 XT (win11-a) plus Phoenix iGPU (win11-b).
        Assert.Null(DriverPackageCompatibility.ValidateForGpus(win11a.Path, [PhoenixIgpu(), Rx6750Xti()]));
        Assert.NotNull(DriverPackageCompatibility.ValidateForGpus(win11b.Path, [PhoenixIgpu(), Rx6750Xti()]));
    }

    [Fact]
    public void IntegratedOnlySystemsAreCheckedAgainstTheMatchingBranch()
    {
        using var win11a = CreateSyntheticPackage("73DF", "164E");
        using var win11b = CreateSyntheticPackage("747E", "15BF");

        Assert.Null(DriverPackageCompatibility.ValidateForGpus(win11a.Path, [RaphaelIgpu()]));
        Assert.NotNull(DriverPackageCompatibility.ValidateForGpus(win11b.Path, [RaphaelIgpu()]));
        Assert.Null(DriverPackageCompatibility.ValidateForGpus(win11b.Path, [PhoenixIgpu()]));
        Assert.NotNull(DriverPackageCompatibility.ValidateForGpus(win11a.Path, [PhoenixIgpu()]));
    }

    [Fact]
    public void AcceptsGenericBasicDisplayAdapterEntryWithRadeonDeviceId()
    {
        using var win11a = CreateSyntheticPackage("73DF");
        var generic = new GpuDevice
        {
            Name = "Microsoft Basic Display Adapter",
            Vendor = "Microsoft",
            VendorId = "1414",
            DeviceId = "73df",
        };

        Assert.Null(DriverPackageCompatibility.ValidateForGpus(win11a.Path, [generic]));
    }

    [Fact]
    public void RealWin11aAndWin11bPackagesSupportTheirOwnBranchesOnly()
    {
        var packageDirB = Environment.GetEnvironmentVariable("RADEONCLEAN_PACKAGE_DIR");
        var packageDirA = Environment.GetEnvironmentVariable("RADEONCLEAN_PACKAGE_DIR_RX6000");
        if (string.IsNullOrWhiteSpace(packageDirA) || !Directory.Exists(packageDirA)
            || string.IsNullOrWhiteSpace(packageDirB) || !Directory.Exists(packageDirB))
        {
            return;
        }

        var idsA = DriverPackageCompatibility.ReadDisplayInfDeviceIds(packageDirA);
        var idsB = DriverPackageCompatibility.ReadDisplayInfDeviceIds(packageDirB);

        // Real 26.12.1 win11-a: RX 6750 XT (73DF) and Raphael iGPU (164E), no RX 7000 / RX 9000.
        Assert.Contains("73DF", idsA);
        Assert.Contains("164E", idsA);
        Assert.DoesNotContain("747E", idsA);
        Assert.DoesNotContain("15BF", idsA);

        // Real 26.12.1 win11-b: RX 7700 XT (747E) and Phoenix iGPU (15BF), no RX 5000 / RX 6000.
        Assert.Contains("747E", idsB);
        Assert.Contains("15BF", idsB);
        Assert.DoesNotContain("73DF", idsB);
        Assert.DoesNotContain("164E", idsB);

        Assert.Null(DriverPackageCompatibility.ValidateForGpus(packageDirA, [Rx6750Xti()]));
        Assert.NotNull(DriverPackageCompatibility.ValidateForGpus(packageDirB, [Rx6750Xti()]));
        Assert.Null(DriverPackageCompatibility.ValidateForGpus(packageDirB, [RaphaelIgpu(), Rx7700Xti()]));
        Assert.NotNull(DriverPackageCompatibility.ValidateForGpus(packageDirA, [Rx7700Xti()]));
    }
}
