using System.Text.RegularExpressions;
using RadeonClean.Core.Models;
using RadeonClean.Core.Platform;

namespace RadeonClean.Core.Catalog;

/// <summary>
/// Checks whether an extracted AMD package contains a display driver for the detected Radeon.
/// AMD publishes two packages per Adrenalin version: "win11-a" for RX 5000 / RX 6000 and older
/// Ryzen integrated graphics, "win11-b" for RX 7000 / RX 9000 and newer Ryzen integrated
/// graphics. Installing the wrong branch makes AMD Setup stop with Error 182 (unsupported
/// hardware), so this check catches the mismatch before the installer is built or launched.
/// </summary>
public static partial class DriverPackageCompatibility
{
    /// <summary>
    /// Reads the PCI device IDs listed by the package's main display INF. Returns an empty set
    /// when the package has no display INF (for example a non-AMD layout).
    /// </summary>
    public static IReadOnlySet<string> ReadDisplayInfDeviceIds(string packageRoot)
    {
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(packageRoot))
        {
            return ids;
        }

        var displayDirectory = Path.Combine(packageRoot, "Packages", "Drivers", "Display");
        if (!Directory.Exists(displayDirectory))
        {
            return ids;
        }

        string text;
        try
        {
            // The main display INF (for example u0206915.inf) is by far the largest .inf under
            // Packages\Drivers\Display; the smaller ones are sub-component INFs (audio, OpenCL).
            var infFile = Directory.EnumerateFiles(displayDirectory, "*.inf", SearchOption.AllDirectories)
                .Select(path => new FileInfo(path))
                .OrderByDescending(info => info.Length)
                .FirstOrDefault();
            if (infFile is null)
            {
                return ids;
            }

            text = File.ReadAllText(infFile.FullName);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return ids;
        }

        foreach (var line in text.Split('\n'))
        {
            var trimmed = line.Trim();
            if (trimmed.StartsWith("ExcludeId", StringComparison.OrdinalIgnoreCase)
                || !trimmed.Contains("PCI\\VEN_1002", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var match = PciDeviceIdRegex().Match(trimmed);
            if (match.Success)
            {
                ids.Add(match.Groups[1].Value.ToUpperInvariant());
            }
        }

        return ids;
    }

    /// <summary>
    /// Returns a user-facing error message when the package does not support the detected
    /// Radeon, or null when it is compatible (or cannot be determined).
    /// </summary>
    public static string? ValidateForGpus(string packageRoot, IReadOnlyList<GpuDevice> gpus)
    {
        ArgumentNullException.ThrowIfNull(gpus);
        if (gpus.Count == 0)
        {
            return null;
        }

        var supported = ReadDisplayInfDeviceIds(packageRoot);
        if (supported.Count == 0)
        {
            return null;
        }

        // A discrete card decides the branch; an integrated GPU from the other branch must not
        // block a package that supports the discrete card (RX 7700 XT with a Raphael iGPU).
        var discrete = gpus
            .Where(gpu => DriverCompatibility.IsRx5000Or6000(gpu) || DriverCompatibility.IsRx7000Or9000(gpu))
            .ToList();
        if (discrete.Count > 0)
        {
            foreach (var gpu in discrete)
            {
                if (!IsSupportedDiscrete(gpu, supported))
                {
                    return BuildMismatchMessage(gpu, supported);
                }
            }

            return null;
        }

        foreach (var gpu in gpus)
        {
            var isBranchIntegrated = gpu.IsAmd
                && (AmdPciIds.IsRx5000Rx6000BranchIntegrated(gpu.DeviceId)
                    || AmdPciIds.IsRx7000Rx9000BranchIntegrated(gpu.DeviceId));
            if (isBranchIntegrated && !IsSupportedIntegrated(gpu, supported))
            {
                return BuildMismatchMessage(gpu, supported);
            }
        }

        return null;
    }

    private static bool IsSupportedDiscrete(GpuDevice gpu, IReadOnlySet<string> supported)
    {
        if (!string.IsNullOrWhiteSpace(gpu.DeviceId))
        {
            if (supported.Contains(gpu.DeviceId))
            {
                return true;
            }

            if (AmdPciIds.IsRx5000Or6000DeviceId(gpu.DeviceId) || AmdPciIds.IsRx7000Or9000DeviceId(gpu.DeviceId))
            {
                return false;
            }
        }

        // Name-only detection or an ID not yet in our tables: accept the package when it lists
        // any device from the same family.
        IReadOnlySet<string>? family = DriverCompatibility.IsRx5000Or6000(gpu)
            ? AmdPciIds.Rx5000Rx6000DeviceIds
            : DriverCompatibility.IsRx7000Or9000(gpu)
                ? AmdPciIds.Rx7000Rx9000DeviceIds
                : null;
        return family is null || family.Any(supported.Contains);
    }

    private static bool IsSupportedIntegrated(GpuDevice gpu, IReadOnlySet<string> supported)
    {
        if (!string.IsNullOrWhiteSpace(gpu.DeviceId) && supported.Contains(gpu.DeviceId))
        {
            return true;
        }

        IReadOnlySet<string>? family = AmdPciIds.IsRx5000Rx6000BranchIntegrated(gpu.DeviceId)
            ? AmdPciIds.Rx5000Rx6000BranchIntegratedIds
            : AmdPciIds.IsRx7000Rx9000BranchIntegrated(gpu.DeviceId)
                ? AmdPciIds.Rx7000Rx9000BranchIntegratedIds
                : null;
        return family is null || family.Any(supported.Contains);
    }

    private static string BuildMismatchMessage(GpuDevice gpu, IReadOnlySet<string> supported)
    {
        var pci = string.IsNullOrWhiteSpace(gpu.DeviceId)
            ? string.Empty
            : $" (PCI 1002:{gpu.DeviceId.ToUpperInvariant()})";
        var isRx5000Or6000Branch = DriverCompatibility.IsRx5000Or6000(gpu)
            || AmdPciIds.IsRx5000Rx6000BranchIntegrated(gpu.DeviceId);
        var wantedBranch = isRx5000Or6000Branch
            ? "RX 5000 / RX 6000 win11-a branch"
            : "RX 7000 / RX 9000 win11-b branch";
        var packageBranch = DescribePackageBranch(supported);
        var wrongPackage = packageBranch is null
            ? "This package"
            : $"This package ({packageBranch})";

        return $"This driver package does not include your detected {gpu.Name}{pci}: its display INF has no entry for that GPU, so AMD Setup would stop with Error 182 (unsupported hardware). {wrongPackage} is not the right branch for it. Go back to Driver and use 'Best driver for my hardware' (RadeonClean downloads the {wantedBranch} automatically), or, if you picked this file yourself, download the matching package from your card's page on amd.com.";
    }

    private static string? DescribePackageBranch(IReadOnlySet<string> supported)
    {
        var hasA = supported.Overlaps(AmdPciIds.Rx5000Rx6000DeviceIds)
            || supported.Overlaps(AmdPciIds.Rx5000Rx6000BranchIntegratedIds);
        var hasB = supported.Overlaps(AmdPciIds.Rx7000Rx9000DeviceIds)
            || supported.Overlaps(AmdPciIds.Rx7000Rx9000BranchIntegratedIds);
        if (hasA && !hasB)
        {
            return "the RX 5000 / RX 6000 win11-a branch";
        }

        if (hasB && !hasA)
        {
            return "the RX 7000 / RX 9000 win11-b branch";
        }

        return null;
    }

    [GeneratedRegex(@"PCI\\VEN_1002&DEV_([0-9A-Fa-f]{4})", RegexOptions.IgnoreCase)]
    private static partial Regex PciDeviceIdRegex();
}
