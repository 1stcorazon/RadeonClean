using System.Text.RegularExpressions;
using RadeonClean.Core.Models;
using RadeonClean.Core.Platform;

namespace RadeonClean.Core.Catalog;

/// <summary>
/// Maps detected GPUs to the AMD driver branch that supports them. AMD publishes two packages
/// with the same Adrenalin version: RX 5000 / RX 6000 cards (and Ryzen 6000 / 7000 era
/// integrated graphics) use the RX 6600 product page ("win11-a" package), while RX 7000 /
/// RX 9000 cards (and Ryzen 7040 / 8040 and newer integrated graphics) use the RX 7600 product
/// page ("win11-b" package).
/// </summary>
public static partial class DriverCompatibility
{
    public static bool IsRx5000Or6000(string? gpuName) =>
        !string.IsNullOrWhiteSpace(gpuName) && Rx5000Or6000Regex().IsMatch(gpuName);

    public static bool IsRx7000Or9000(string? gpuName) =>
        !string.IsNullOrWhiteSpace(gpuName) && Rx7000Or9000Regex().IsMatch(gpuName);

    /// <summary>Matches an RX 5000 / RX 6000 card by name or, when the name is generic, by PCI device ID.</summary>
    public static bool IsRx5000Or6000(GpuDevice gpu)
    {
        ArgumentNullException.ThrowIfNull(gpu);
        return IsRx5000Or6000(gpu.Name) || AmdPciIds.IsRx5000Or6000DeviceId(gpu.DeviceId);
    }

    /// <summary>Matches an RX 7000 / RX 9000 card by name or, when the name is generic, by PCI device ID.</summary>
    public static bool IsRx7000Or9000(GpuDevice gpu)
    {
        ArgumentNullException.ThrowIfNull(gpu);
        return IsRx7000Or9000(gpu.Name) || AmdPciIds.IsRx7000Or9000DeviceId(gpu.DeviceId);
    }

    public static AmdDriverBranch BranchForGpus(IEnumerable<GpuDevice> gpus)
    {
        ArgumentNullException.ThrowIfNull(gpus);
        var devices = gpus as IReadOnlyCollection<GpuDevice> ?? gpus.ToList();

        // Discrete cards win over integrated graphics when a laptop or desktop exposes both.
        if (devices.Any(IsRx5000Or6000))
        {
            return AmdDriverBranch.Rx5000Rx6000;
        }

        if (devices.Any(IsRx7000Or9000))
        {
            return AmdDriverBranch.Rx7000Rx9000;
        }

        // Integrated-only systems: AMD splits Ryzen iGPUs across the same two packages.
        if (devices.Any(gpu => gpu.IsAmd && AmdPciIds.IsRx5000Rx6000BranchIntegrated(gpu.DeviceId)))
        {
            return AmdDriverBranch.Rx5000Rx6000;
        }

        if (devices.Any(gpu => gpu.IsAmd && AmdPciIds.IsRx7000Rx9000BranchIntegrated(gpu.DeviceId)))
        {
            return AmdDriverBranch.Rx7000Rx9000;
        }

        return AmdDriverBranch.Rx7000Rx9000;
    }

    [GeneratedRegex(@"RX\s*[56]\d{3}", RegexOptions.IgnoreCase)]
    private static partial Regex Rx5000Or6000Regex();

    [GeneratedRegex(@"RX\s*[789]\d{3}", RegexOptions.IgnoreCase)]
    private static partial Regex Rx7000Or9000Regex();
}
