namespace RadeonClean.Core.Platform;

/// <summary>
/// PCI device IDs for AMD display cores, parsed from AMD's Adrenalin 26.12.1 display INFs.
/// AMD splits its driver into two branches: the "win11-a" package covers the RX 5000 / RX 6000
/// series and Ryzen 6000 / 7000 era integrated graphics, while the "win11-b" package covers the
/// RX 7000 / RX 9000 series and Ryzen 7040 / 8040 and newer integrated graphics. The IDs let
/// RadeonClean pick the right branch even when Windows is running the Microsoft Basic Display
/// Adapter after DDU and the adapter name is generic.
/// </summary>
public static class AmdPciIds
{
    /// <summary>Discrete Radeon RX 5000 / RX 6000 (Navi 10, 14, 21, 22, 23, 24): win11-a branch.</summary>
    public static readonly IReadOnlySet<string> Rx5000Rx6000DeviceIds = NewSet(
    [
        "7312", "731F",
        "7340", "7341", "7347",
        "73A3", "73A5", "73AF", "73BF",
        "73DF", "73FF",
        "73E0", "73E1", "73E3", "73EF",
        "7421", "7422", "7423", "7424", "743F",
    ]);

    /// <summary>
    /// Integrated graphics shipped in the win11-a branch: Rembrandt (1681), Raphael and
    /// DragonRange (164E), Granite Ridge (13C0) and Mendocino (1506).
    /// </summary>
    public static readonly IReadOnlySet<string> Rx5000Rx6000BranchIntegratedIds = NewSet(
    [
        "13C0", "1506", "164E", "1681",
    ]);

    /// <summary>Discrete Radeon RX 7000 / RX 9000 (Navi 31, 32, 33, 48): win11-b branch.</summary>
    public static readonly IReadOnlySet<string> Rx7000Rx9000DeviceIds = NewSet(
    [
        "7448", "7449", "744A", "744B", "744C", "745E",
        "7470", "747E",
        "7480", "7481", "7483", "7489", "748B", "7499",
        "7550", "7551", "7590",
    ]);

    /// <summary>
    /// Integrated graphics shipped in the win11-b branch: Phoenix (15BF, 15C8, 1900, 1901),
    /// Strix (150E), Strix Halo and Gorgon Halo (1586) and Krackan (1114, 1902).
    /// </summary>
    public static readonly IReadOnlySet<string> Rx7000Rx9000BranchIntegratedIds = NewSet(
    [
        "1114", "150E", "1586", "15BF", "15C8", "1900", "1901", "1902",
    ]);

    public static bool IsRx5000Or6000DeviceId(string? deviceId) =>
        Normalize(deviceId) is { } id && Rx5000Rx6000DeviceIds.Contains(id);

    public static bool IsRx7000Or9000DeviceId(string? deviceId) =>
        Normalize(deviceId) is { } id && Rx7000Rx9000DeviceIds.Contains(id);

    public static bool IsRx5000Rx6000BranchIntegrated(string? deviceId) =>
        Normalize(deviceId) is { } id && Rx5000Rx6000BranchIntegratedIds.Contains(id);

    public static bool IsRx7000Rx9000BranchIntegrated(string? deviceId) =>
        Normalize(deviceId) is { } id && Rx7000Rx9000BranchIntegratedIds.Contains(id);

    /// <summary>True for any device ID that is known to belong to one of the two AMD branches.</summary>
    public static bool IsKnownDeviceId(string? deviceId)
    {
        if (Normalize(deviceId) is not { } id)
        {
            return false;
        }

        return Rx5000Rx6000DeviceIds.Contains(id)
            || Rx5000Rx6000BranchIntegratedIds.Contains(id)
            || Rx7000Rx9000DeviceIds.Contains(id)
            || Rx7000Rx9000BranchIntegratedIds.Contains(id);
    }

    /// <summary>Friendly placeholder name for a Radeon found only through its PCI hardware ID.</summary>
    public static string DescribeDevice(string? deviceId)
    {
        var id = Normalize(deviceId) ?? "????";
        if (Rx5000Rx6000DeviceIds.Contains(id))
        {
            return $"AMD Radeon RX 5000 / RX 6000 series (PCI 1002:{id})";
        }

        if (Rx7000Rx9000DeviceIds.Contains(id))
        {
            return $"AMD Radeon RX 7000 / RX 9000 series (PCI 1002:{id})";
        }

        if (Rx5000Rx6000BranchIntegratedIds.Contains(id) || Rx7000Rx9000BranchIntegratedIds.Contains(id))
        {
            return $"AMD Radeon integrated graphics (PCI 1002:{id})";
        }

        return $"AMD Radeon (PCI 1002:{id})";
    }

    private static string? Normalize(string? deviceId)
    {
        if (string.IsNullOrWhiteSpace(deviceId))
        {
            return null;
        }

        var normalized = deviceId.Trim();
        if (normalized.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            normalized = normalized[2..];
        }

        if (normalized.StartsWith("DEV_", StringComparison.OrdinalIgnoreCase))
        {
            normalized = normalized[4..];
        }

        return normalized.ToUpperInvariant();
    }

    private static HashSet<string> NewSet(string[] ids) => new(ids, StringComparer.OrdinalIgnoreCase);
}
