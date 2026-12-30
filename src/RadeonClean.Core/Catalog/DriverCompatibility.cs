using System.Text.RegularExpressions;
using RadeonClean.Core.Models;

namespace RadeonClean.Core.Catalog;

/// <summary>
/// Maps detected GPUs to the AMD driver branch that supports them. AMD publishes two packages
/// with the same Adrenalin version: RX 5000 / RX 6000 cards use the RX 6600 product page
/// ("win11-a" package), while RX 7000 / RX 9000 cards use the RX 7600 product page
/// ("win11-b" package).
/// </summary>
public static partial class DriverCompatibility
{
    public static bool IsRx5000Or6000(string? gpuName) =>
        !string.IsNullOrWhiteSpace(gpuName) && Rx5000Or6000Regex().IsMatch(gpuName);

    public static AmdDriverBranch BranchForGpus(IEnumerable<GpuDevice> gpus)
    {
        ArgumentNullException.ThrowIfNull(gpus);
        return gpus.Any(gpu => IsRx5000Or6000(gpu.Name))
            ? AmdDriverBranch.Rx5000Rx6000
            : AmdDriverBranch.Rx7000Rx9000;
    }

    [GeneratedRegex(@"RX\s*[56]\d{3}", RegexOptions.IgnoreCase)]
    private static partial Regex Rx5000Or6000Regex();
}
